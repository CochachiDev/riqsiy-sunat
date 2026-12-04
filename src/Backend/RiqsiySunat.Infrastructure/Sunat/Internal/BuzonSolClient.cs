using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;
using RiqsiySunat.Application.Buzon;
using RiqsiySunat.Application.Common.Interfaces;

namespace RiqsiySunat.Infrastructure.Sunat.Internal;

/// <summary>
/// Conector real del Buzón Electrónico SOL de SUNAT (ol-ti-itvisornoti).
/// Abre el botón oficial #aOpcionBuzon desde MenuInternet.htm, espera el iframe ol-ti-itvisornoti
/// y consulta los dos buzones oficiales de SUNAT:
///   - tipoMsj=2: Buzón Notificaciones (Resoluciones, Órdenes de Pago, Valores, Coactivas, Fiscalización)
///   - tipoMsj=1: Buzón Mensajes (SEE-SOL, SIRE, Constancias, Comunicados)
/// Además consulta obtenerDetalleNotiMen y descarga los adjuntos PDF oficiales (/visor/bajarArchivo/...).
/// </summary>
public class BuzonSolClient : IBuzonSolClient
{
    private const string VisorBasePath = "https://ww1.sunat.gob.pe/ol-ti-itvisornoti/visor";
    private readonly PlaywrightBrowserPool _pool;
    private readonly PlaywrightSunatEngine _engine;
    private readonly ILogger<BuzonSolClient> _logger;

    public BuzonSolClient(
        PlaywrightBrowserPool pool,
        ISunatAutomationEngine engine,
        ILogger<BuzonSolClient> logger)
    {
        _pool = pool;
        _engine = engine as PlaywrightSunatEngine
            ?? throw new InvalidOperationException("BuzonSolClient requiere PlaywrightSunatEngine.");
        _logger = logger;
    }

    public async Task<BuzonSyncResult> SincronizarMensajesAsync(
        Guid tenantId,
        string rucEmpresa,
        string usuarioSol,
        string claveSol,
        int maxMensajes = 40,
        Func<int, string, Task>? onProgress = null,
        CancellationToken ct = default)
    {
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                return await SincronizarMensajesCoreAsync(rucEmpresa, usuarioSol, claveSol, maxMensajes, onProgress, ct);
            }
            catch (InvalidOperationException ex) when (
                attempt == 1 &&
                !ex.Message.Contains("rechazó las credenciales", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("Reintentando sincronización de Buzón SOL para RUC={Ruc} tras error transitorio: {Msg}", rucEmpresa, ex.Message);
                await Task.Delay(1500, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Error sincronizando Buzón SOL para RUC={Ruc}", rucEmpresa);
                var msg = ex is InvalidOperationException
                    ? ex.Message
                    : "No fue posible acceder al Buzón Electrónico SOL de SUNAT en este momento.";
                return new BuzonSyncResult(false, [], msg);
            }
        }

        return new BuzonSyncResult(false, [], "No fue posible acceder al Buzón Electrónico SOL de SUNAT en este momento.");
    }

    private Task<BuzonSyncResult> SincronizarMensajesCoreAsync(
        string rucEmpresa,
        string usuarioSol,
        string claveSol,
        int maxMensajes,
        Func<int, string, Task>? onProgress,
        CancellationToken ct)
    {
        return _pool.ExecuteWithContextAsync(async context =>
        {
                var page = await context.NewPageAsync();
                var rucClean = rucEmpresa.Trim();

                if (onProgress is not null)
                    await onProgress(15, "Iniciando sesión segura en SUNAT SOL...");

                await _engine.LoginToMenuInternetAsync(page, rucClean, usuarioSol, claveSol, null, ct);

                if (onProgress is not null)
                    await onProgress(35, "Abriendo Buzón Electrónico SOL...");

                var visorFrame = await OpenBuzonAndGetVisorFrameAsync(page, ct);
                if (visorFrame is null)
                {
                    return new BuzonSyncResult(
                        false, [],
                        "No se pudo abrir el visor del Buzón Electrónico SOL en SUNAT. Verifica los permisos del usuario SOL.");
                }

                var limit = Math.Clamp(maxMensajes, 5, 100);
                var halfLimit = Math.Max(15, limit / 2);

                if (onProgress is not null)
                    await onProgress(50, "Consultando Buzón de Notificaciones oficiales...");

                var notiMessages = await FetchBuzonTabAsync(visorFrame, tipoMsj: 2, halfLimit, ct);

                if (onProgress is not null)
                    await onProgress(65, "Consultando Buzón de Mensajes SOL...");

                var remaining = Math.Max(15, limit - notiMessages.Count);
                var menMessages = await FetchBuzonTabAsync(visorFrame, tipoMsj: 1, remaining, ct);

                var combined = notiMessages
                    .Concat(menMessages)
                    .GroupBy(m => m.SunatMsgId, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.First())
                    .OrderByDescending(m => m.FechaNotificacionUtc)
                    .Take(limit)
                    .ToList();

                if (onProgress is not null)
                    await onProgress(80, $"Leyendo detalle y adjuntos de {combined.Count} notificaciones...");

                // Enriquecer mensajes más recientes / con adjuntos con detalle real y descarga de PDF oficial
                var enriched = new List<BuzonMensajeRaw>(combined.Count);
                var detailLimit = Math.Min(combined.Count, 20);
                for (var i = 0; i < combined.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    var msg = combined[i];
                    var shouldFetchDetail = i < detailLimit || msg.Adjuntos.Count > 0;
                    if (shouldFetchDetail)
                    {
                        msg = await EnrichWithDetailAndAttachmentsAsync(visorFrame, context, rucClean, msg, ct);
                    }
                    enriched.Add(msg);
                }

                _logger.LogInformation(
                    "Buzón SOL sincronizado para RUC={Ruc}: {Noti} notificaciones + {Men} mensajes = {Total} guardados.",
                    rucClean, notiMessages.Count, menMessages.Count, enriched.Count);

                return new BuzonSyncResult(true, enriched, null);
        }, rucEmpresa, ct);
    }

    public async Task<(byte[]? Bytes, string? FileName, string? Error)> DescargarAdjuntoAsync(
        Guid tenantId,
        string rucEmpresa,
        string usuarioSol,
        string claveSol,
        string sunatMsgId,
        string codigoArchivo,
        string? urlDescarga,
        CancellationToken ct = default)
    {
        var rucClean = rucEmpresa.Trim();
        var targetUrl = !string.IsNullOrWhiteSpace(urlDescarga)
            ? urlDescarga
            : (!string.IsNullOrWhiteSpace(codigoArchivo) && codigoArchivo.All(char.IsDigit)
                ? $"{VisorBasePath}/bajarArchivo/{codigoArchivo}/0/0/{rucClean}"
                : null);

        if (string.IsNullOrWhiteSpace(targetUrl))
            return (null, null, "Este mensaje no tiene un archivo PDF descargable en SUNAT.");

        try
        {
            return await _pool.ExecuteWithContextAsync<(byte[]? Bytes, string? FileName, string? Error)>(async context =>
            {
                var page = await context.NewPageAsync();
                await _engine.LoginToMenuInternetAsync(page, rucClean, usuarioSol, claveSol, null, ct);
                var visorFrame = await OpenBuzonAndGetVisorFrameAsync(page, ct);
                if (visorFrame is null)
                    return (null, null, "No se pudo abrir la sesión del Buzón Electrónico SOL.");

                var apiResp = await context.APIRequest.GetAsync(targetUrl, new APIRequestContextOptions
                {
                    Headers = new Dictionary<string, string>
                    {
                        ["Referer"] = visorFrame.Url
                    },
                    Timeout = 25000
                });

                if (!apiResp.Ok)
                    return (null, null, "SUNAT no permitió descargar el adjunto en este momento.");

                var bytes = await apiResp.BodyAsync();
                if (bytes is null || bytes.Length == 0)
                    return (null, null, "El archivo adjunto devuelto por SUNAT está vacío.");

                var fileName = ExtractFileNameFromHeaders(apiResp.Headers)
                    ?? $"Notificacion-{sunatMsgId}-{codigoArchivo}.pdf";

                return (bytes, fileName, null);
            }, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Error descargando adjunto de Buzón SOL MsgId={MsgId}", sunatMsgId);
            return (null, null, "No fue posible descargar el archivo adjunto desde SUNAT.");
        }
    }

    private static async Task<IFrame?> OpenBuzonAndGetVisorFrameAsync(IPage page, CancellationToken ct)
    {
        await page.WaitForTimeoutAsync(800);

        string[] buzonSelectors =
        [
            "#aOpcionBuzon",
            "a[id*='Buzon' i]",
            "a:has-text('Buzón Electrónico')"
        ];

        var clicked = false;
        foreach (var sel in buzonSelectors)
        {
            try
            {
                var el = await page.QuerySelectorAsync(sel);
                if (el is not null && await el.IsVisibleAsync())
                {
                    await el.ClickAsync();
                    clicked = true;
                    break;
                }
            }
            catch { /* try next */ }
        }

        if (!clicked)
        {
            await page.EvaluateAsync(@"() => {
                const a = document.querySelector('#aOpcionBuzon')
                    || Array.from(document.querySelectorAll('a')).find(el => (el.textContent || '').toLowerCase().includes('buzón electrónico'));
                if (a) a.click();
            }");
        }

        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            var visor = page.Frames.FirstOrDefault(f =>
                !string.IsNullOrWhiteSpace(f.Url) &&
                f.Url.Contains("ol-ti-itvisornoti", StringComparison.OrdinalIgnoreCase));

            if (visor is not null)
            {
                await page.WaitForTimeoutAsync(2000);
                return visor;
            }
            await page.WaitForTimeoutAsync(400);
        }

        return null;
    }

    private static async Task<List<BuzonMensajeRaw>> FetchBuzonTabAsync(
        IFrame visorFrame,
        int tipoMsj,
        int maxCount,
        CancellationToken ct)
    {
        var collected = new List<BuzonMensajeRaw>();
        var pageNum = 1;
        const int maxPages = 5;

        while (collected.Count < maxCount && pageNum <= maxPages)
        {
            ct.ThrowIfCancellationRequested();
            var url = $"/ol-ti-itvisornoti/visor/listNotiMenPag?tipoMsj={tipoMsj}&codCarpeta=00&codEtiqueta=&page={pageNum}&des_asunto=&codMensaje=&tipoOrden=NADA&_={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
            string rawJson;
            try
            {
                rawJson = await visorFrame.EvaluateAsync<string>(@"async (u) => {
                    const r = await fetch(u, { credentials: 'include' });
                    if (!r.ok) return '';
                    return await r.text();
                }", url);
            }
            catch
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(rawJson)) break;

            var pageItems = ParseSunatBuzonJson(rawJson, defaultTipoMsj: tipoMsj);
            if (pageItems.Count == 0) break;

            collected.AddRange(pageItems);

            // Verificar si hay más páginas en el paginador SUNAT
            var totalPages = ExtractTotalPages(rawJson);
            if (pageNum >= totalPages) break;

            pageNum++;
        }

        return collected.Take(maxCount).ToList();
    }

    private static async Task<BuzonMensajeRaw> EnrichWithDetailAndAttachmentsAsync(
        IFrame visorFrame,
        IBrowserContext context,
        string rucEmpresa,
        BuzonMensajeRaw msg,
        CancellationToken ct)
    {
        try
        {
            var tipoMsj = ExtractTipoMsjFromRaw(msg.RawJson);
            var detailUrl = $"/ol-ti-itvisornoti/visor/obtenerDetalleNotiMen?codigoMensaje={Uri.EscapeDataString(msg.SunatMsgId)}&tipoMsj={tipoMsj}&_={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";

            var detailJson = await visorFrame.EvaluateAsync<string>(@"async (u) => {
                const r = await fetch(u, { credentials: 'include' });
                if (!r.ok) return '';
                return await r.text();
            }", detailUrl);

            if (string.IsNullOrWhiteSpace(detailJson)) return msg;

            using var doc = JsonDocument.Parse(detailJson);
            var root = doc.RootElement;

            var resumen = ExtractReadableSummaryFromDetail(root) ?? msg.ResumenContenido;
            var adjuntos = new List<BuzonAdjuntoRaw>();
            var tieneAnexos = root.TryGetProperty("tieneDocumentosAnexos", out var ta) && ta.ValueKind == JsonValueKind.True;
            var anexoFlag = tieneAnexos ? 1 : 0;

            if (root.TryGetProperty("listAttach", out var listAttach) && listAttach.ValueKind == JsonValueKind.Array)
            {
                foreach (var att in listAttach.EnumerateArray())
                {
                    if (att.ValueKind != JsonValueKind.Object) continue;
                    var codArch = ReadStringProp(att, "codArchivo");
                    if (string.IsNullOrWhiteSpace(codArch)) continue;

                    var nomArch = ReadStringProp(att, "nomArchivo", "nomAdjunto") ?? $"Notificacion-{msg.SunatMsgId}-{codArch}.pdf";
                    if (!nomArch.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                        nomArch += ".pdf";

                    var downloadUrl = $"{VisorBasePath}/bajarArchivo/{codArch}/{anexoFlag}/0/{rucEmpresa}";
                    byte[]? pdfBytes = null;

                    // Descargar PDF inmediatamente mientras tenemos la sesión abierta en el visor (para caché local instantáneo)
                    try
                    {
                        var resp = await context.APIRequest.GetAsync(downloadUrl, new APIRequestContextOptions
                        {
                            Headers = new Dictionary<string, string> { ["Referer"] = visorFrame.Url },
                            Timeout = 15000
                        });
                        if (resp.Ok)
                        {
                            var body = await resp.BodyAsync();
                            if (body is { Length: > 100 })
                                pdfBytes = body;
                        }
                    }
                    catch { /* se puede reintentar bajo demanda */ }

                    adjuntos.Add(new BuzonAdjuntoRaw(codArch, nomArch, downloadUrl, pdfBytes));
                }
            }

            return msg with
            {
                ResumenContenido = resumen,
                Adjuntos = adjuntos.Count > 0 ? adjuntos : msg.Adjuntos
            };
        }
        catch
        {
            return msg;
        }
    }

    private static string? ExtractReadableSummaryFromDetail(JsonElement root)
    {
        var msj = ReadStringProp(root, "msjMensaje");
        if (string.IsNullOrWhiteSpace(msj)) return null;

        var trimmed = msj.Trim();
        if (trimmed.StartsWith('{'))
        {
            try
            {
                using var inner = JsonDocument.Parse(trimmed);
                var ir = inner.RootElement;
                var lines = new List<string>();

                var numero = DecodeSunatEntities(ReadStringProp(ir, "numero"));
                var fechaDep = ReadStringProp(ir, "fecha_deposito");
                var periodo = ReadStringProp(ir, "periodo");
                var nombre = ReadStringProp(ir, "nombre", "razonSocial");

                if (!string.IsNullOrWhiteSpace(numero)) lines.Add($"Documento: {numero}");
                if (!string.IsNullOrWhiteSpace(periodo)) lines.Add($"Periodo tributario: {periodo}");
                if (!string.IsNullOrWhiteSpace(fechaDep)) lines.Add($"Fecha de depósito SUNAT: {fechaDep}");
                if (!string.IsNullOrWhiteSpace(nombre)) lines.Add($"Contribuyente: {nombre}");

                // Si incluye resumen de tablas (ej. Propuesta SIRE), extraer texto limpio
                var comprasHtml = ReadStringProp(ir, "tbodyCompras");
                var ventasHtml = ReadStringProp(ir, "tbodyVentas");
                if (!string.IsNullOrWhiteSpace(comprasHtml))
                    lines.Add($"Compras: {StripHtml(comprasHtml)}");
                if (!string.IsNullOrWhiteSpace(ventasHtml))
                    lines.Add($"Ventas: {StripHtml(ventasHtml)}");

                if (lines.Count > 0)
                    return string.Join("\n", lines);
            }
            catch { /* fall through */ }
        }

        var plain = StripHtml(DecodeSunatEntities(trimmed) ?? trimmed);
        return string.IsNullOrWhiteSpace(plain) ? null : plain;
    }

    /// <summary>
    /// Parser puro y testeable de respuestas JSON reales del Buzón Electrónico SOL (ol-ti-itvisornoti/visor/listNotiMenPag).
    /// </summary>
    public static List<BuzonMensajeRaw> ParseSunatBuzonJson(string json, int defaultTipoMsj = 2)
    {
        var results = new List<BuzonMensajeRaw>();
        if (string.IsNullOrWhiteSpace(json)) return results;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            JsonElement? arrayNode = null;
            if (root.ValueKind == JsonValueKind.Array)
            {
                arrayNode = root;
            }
            else if (root.ValueKind == JsonValueKind.Object)
            {
                foreach (var propName in new[] { "rows", "listaMensajes", "mensajes", "notificaciones", "data", "items", "records" })
                {
                    if (root.TryGetProperty(propName, out var candidate))
                    {
                        if (candidate.ValueKind == JsonValueKind.Array)
                        {
                            arrayNode = candidate;
                            break;
                        }
                        if (candidate.ValueKind == JsonValueKind.Object &&
                            candidate.TryGetProperty("rows", out var nestedRows) &&
                            nestedRows.ValueKind == JsonValueKind.Array)
                        {
                            arrayNode = nestedRows;
                            break;
                        }
                    }
                }
            }

            if (arrayNode is null) return results;

            foreach (var item in arrayNode.Value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;

                var msgId = ReadStringProp(item, "codMensaje", "idMensaje", "cod_mensaje", "id", "codigoMensaje", "numMensaje");
                var asuntoRaw = ReadStringProp(item, "desAsunto", "asunto", "des_asunto", "titulo", "subject", "desMensaje");

                if (string.IsNullOrWhiteSpace(msgId) && string.IsNullOrWhiteSpace(asuntoRaw))
                    continue;

                var asunto = CleanSunatAsunto(asuntoRaw ?? "Notificación electrónica SUNAT");
                var fechaRaw = ReadStringProp(item, "fecPublica", "fecEnvio", "fec_publica", "fecNotificacion", "fecha", "fechaEnvio", "fecRegistro");
                var codigoDoc = ReadStringProp(item, "numDocumento", "codDocumento", "num_doc", "nroDocumento", "documento");

                var tipoMsjStr = ReadStringProp(item, "indTipmsj");
                var tipoMsj = int.TryParse(tipoMsjStr, out var tm) ? tm : defaultTipoMsj;
                var bandejaLabel = tipoMsj == 2 ? "SUNAT · Notificaciones" : "SUNAT · Mensajes";
                var remitente = ReadStringProp(item, "desRemitente", "remitente") ?? bandejaLabel;

                var resumen = ReadStringProp(item, "desContenido", "contenido", "resumen", "cuerpo", "mensaje");

                // En SUNAT ol-ti-itvisornoti: indEstado = 1 (leído), 0 (no leído). También soportamos indLeido.
                var leidoStr = ReadStringProp(item, "indLeido", "indEstado", "leido", "ind_leido", "estadoLeido");
                var leido = string.Equals(leidoStr, "1", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(leidoStr, "true", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(leidoStr, "S", StringComparison.OrdinalIgnoreCase);

                var adjuntos = ExtractAdjuntosFromJson(item);
                var fechaUtc = BuzonMensajeClassifier.ParseSunatDateToUtc(fechaRaw);
                var stableId = !string.IsNullOrWhiteSpace(msgId)
                    ? msgId.Trim()
                    : $"SUNAT-{fechaUtc:yyyyMMdd}-{Math.Abs(asunto.GetHashCode(StringComparison.Ordinal))}";

                results.Add(new BuzonMensajeRaw(
                    stableId,
                    codigoDoc,
                    asunto,
                    remitente.Trim(),
                    fechaUtc,
                    leido,
                    resumen,
                    adjuntos,
                    item.GetRawText()));
            }
        }
        catch
        {
            // JSON no corresponde a una bandeja de mensajes
        }

        return results;
    }

    private static List<BuzonAdjuntoRaw> ExtractAdjuntosFromJson(JsonElement item)
    {
        var list = new List<BuzonAdjuntoRaw>();

        foreach (var arrProp in new[] { "adjuntos", "archivos", "listaArchivos", "listAttach", "documentos" })
        {
            if (item.TryGetProperty(arrProp, out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                var idx = 0;
                foreach (var a in arr.EnumerateArray())
                {
                    if (a.ValueKind != JsonValueKind.Object) continue;
                    var code = ReadStringProp(a, "codArchivo", "idArchivo", "codigo", "id");
                    if (string.IsNullOrWhiteSpace(code)) continue;
                    var name = ReadStringProp(a, "nomArchivo", "nombreArchivo", "nombre", "filename") ?? $"Adjunto-{idx + 1}.pdf";
                    var url = ReadStringProp(a, "urlDescarga", "url", "href");
                    list.Add(new BuzonAdjuntoRaw(code, name, url));
                    idx++;
                }
            }
        }

        if (list.Count == 0)
        {
            // En ol-ti-itvisornoti el campo real es "cantidadArchAdj"
            var indAdj = ReadStringProp(item, "cantidadArchAdj", "indAdjunto", "tieneAdjunto", "ind_adjunto", "cntAdjuntos");
            if (string.Equals(indAdj, "S", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(indAdj, "true", StringComparison.OrdinalIgnoreCase) ||
                (int.TryParse(indAdj, out var cnt) && cnt > 0))
            {
                var nomArch = ReadStringProp(item, "nomArchivo", "nombreArchivo") ?? "Constancia-SUNAT.pdf";
                var url = ReadStringProp(item, "urlAdjunto", "urlDescarga");
                list.Add(new BuzonAdjuntoRaw("01", nomArch, url));
            }
        }

        return list;
    }

    private static int ExtractTotalPages(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("total", out var totalProp) && totalProp.TryGetInt32(out var t) && t > 0)
                return t;
        }
        catch { /* ignore */ }
        return 1;
    }

    private static int ExtractTipoMsjFromRaw(string rawJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var s = ReadStringProp(doc.RootElement, "indTipmsj");
            if (int.TryParse(s, out var v) && v is 1 or 2) return v;
        }
        catch { /* ignore */ }
        return 2;
    }

    private static string CleanSunatAsunto(string raw)
    {
        var decoded = DecodeSunatEntities(raw) ?? raw;
        // Corregir mojibake UTF-8 mixto común en SUNAT (ej. "Notificación de ResoluciÃ³n" -> "Notificación de Resolución")
        if (decoded.Contains('Ã') || decoded.Contains('Â'))
        {
            decoded = decoded
                .Replace("Ã¡", "á").Replace("Ã©", "é").Replace("Ã\u00AD", "í").Replace("Ã³", "ó").Replace("Ãº", "ú")
                .Replace("Ã±", "ñ").Replace("Ã¼", "ü")
                .Replace("Ã\u0081", "Á").Replace("Ã\u0089", "É").Replace("Ã\u008D", "Í").Replace("Ã\u0093", "Ó").Replace("Ã\u009A", "Ú")
                .Replace("Ã\u0091", "Ñ")
                .Replace("Â°", "°").Replace("Âº", "º");
        }

        decoded = Regex.Replace(decoded, @"^ASUNTO\s*:\s*", "", RegexOptions.IgnoreCase).Trim();
        return string.IsNullOrWhiteSpace(decoded) ? "Notificación electrónica SUNAT" : decoded;
    }

    private static string? DecodeSunatEntities(string? val)
    {
        if (string.IsNullOrWhiteSpace(val)) return val;
        var s = Uri.UnescapeDataString(val);
        s = WebUtility.HtmlDecode(s);
        return s.Trim();
    }

    private static string StripHtml(string html)
    {
        var noTags = Regex.Replace(html, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        noTags = Regex.Replace(noTags, @"</tr>", " | ", RegexOptions.IgnoreCase);
        noTags = Regex.Replace(noTags, @"</td>", " ", RegexOptions.IgnoreCase);
        noTags = Regex.Replace(noTags, @"<[^>]+>", " ");
        noTags = WebUtility.HtmlDecode(noTags);
        return Regex.Replace(noTags, @"[ \t]{2,}", " ").Trim();
    }

    private static string? ExtractFileNameFromHeaders(Dictionary<string, string> headers)
    {
        foreach (var kv in headers)
        {
            if (kv.Key.Equals("content-disposition", StringComparison.OrdinalIgnoreCase))
            {
                var m = Regex.Match(kv.Value, @"filename\*?=(?:UTF-8'')?""?([^"";]+)""?", RegexOptions.IgnoreCase);
                if (m.Success) return Uri.UnescapeDataString(m.Groups[1].Value.Trim());
            }
        }
        return null;
    }

    private static string? ReadStringProp(JsonElement obj, params string[] names)
    {
        foreach (var name in names)
        {
            if (obj.TryGetProperty(name, out var prop))
            {
                if (prop.ValueKind == JsonValueKind.String)
                {
                    var s = prop.GetString();
                    if (!string.IsNullOrWhiteSpace(s)) return s;
                }
                else if (prop.ValueKind is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False)
                {
                    return prop.ToString();
                }
            }
        }
        return null;
    }
}
