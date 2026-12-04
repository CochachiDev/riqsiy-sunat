using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Contracts.Spot;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Infrastructure.Sunat.Internal;

/// <summary>
/// Conector real de consultas SPOT SUNAT (Detracciones, Percepciones y Retenciones) por ventana mensual.
/// Reutiliza PlaywrightBrowserPool con Sticky Proxy por RUC y el login SOL verificado en MenuInternet.htm,
/// intercepta respuestas JSON/CSV/TXT de los módulos SPOT y extrae tablas reales del iframe de resultados.
/// </summary>
public class SpotClient : ISpotClient
{
    private readonly PlaywrightBrowserPool _pool;
    private readonly PlaywrightSunatEngine _engine;
    private readonly ILogger<SpotClient> _logger;

    public SpotClient(
        PlaywrightBrowserPool pool,
        ISunatAutomationEngine engine,
        ILogger<SpotClient> logger)
    {
        _pool = pool;
        _engine = engine as PlaywrightSunatEngine
            ?? throw new InvalidOperationException("SpotClient requiere PlaywrightSunatEngine.");
        _logger = logger;
    }

    public async Task<SpotWindowResult> ConsultarVentanaAsync(
        Guid tenantId,
        string rucEmpresa,
        string usuarioSol,
        string claveSol,
        TipoSpot tipoSpot,
        string rolContribuyente,
        DateOnly inicio,
        DateOnly fin,
        CancellationToken ct = default)
    {
        try
        {
            return await _pool.ExecuteWithContextAsync(async context =>
            {
                var page = await context.NewPageAsync();
                var capturedBodies = new List<string>();
                var captureLock = new object();

                async void OnResponse(object? _, IResponse response)
                {
                    try
                    {
                        var url = response.Url ?? string.Empty;
                        if (!url.Contains("sunat.gob.pe", StringComparison.OrdinalIgnoreCase)) return;
                        if (!url.Contains("detracc", StringComparison.OrdinalIgnoreCase) &&
                            !url.Contains("percepc", StringComparison.OrdinalIgnoreCase) &&
                            !url.Contains("retenc", StringComparison.OrdinalIgnoreCase) &&
                            !url.Contains("spot", StringComparison.OrdinalIgnoreCase) &&
                            !url.Contains("constancia", StringComparison.OrdinalIgnoreCase))
                            return;

                        var contentType = response.Headers.TryGetValue("content-type", out var ctVal) ? ctVal : string.Empty;
                        if (!contentType.Contains("json", StringComparison.OrdinalIgnoreCase) &&
                            !contentType.Contains("csv", StringComparison.OrdinalIgnoreCase) &&
                            !contentType.Contains("text/plain", StringComparison.OrdinalIgnoreCase))
                            return;

                        var body = await response.TextAsync();
                        if (!string.IsNullOrWhiteSpace(body) && body.Length >= 4)
                        {
                            lock (captureLock) capturedBodies.Add(body);
                        }
                    }
                    catch { /* ignore detached responses */ }
                }

                page.Response += OnResponse;
                try
                {
                    await _engine.LoginToMenuInternetAsync(page, rucEmpresa, usuarioSol, claveSol, null, ct);

                    var opened = await OpenSpotModuleAsync(page, tipoSpot);
                    if (!opened)
                    {
                        return new SpotWindowResult(
                            false, inicio, fin, [],
                            $"No se encontró el módulo de {tipoSpot} habilitado en el menú SOL de esta empresa.");
                    }

                    await page.WaitForTimeoutAsync(2500);
                    await FillAndSubmitSpotFormAsync(page, tipoSpot, rolContribuyente, inicio, fin);

                    var deadline = DateTime.UtcNow.AddSeconds(15);
                    List<SpotRegistroDto> parsed = [];

                    while (DateTime.UtcNow < deadline)
                    {
                        ct.ThrowIfCancellationRequested();
                        List<string> snapshot;
                        lock (captureLock) snapshot = [.. capturedBodies];

                        foreach (var body in snapshot)
                        {
                            var fromBody = body.TrimStart().StartsWith('{') || body.TrimStart().StartsWith('[')
                                ? ParseSpotJson(body, tipoSpot)
                                : ParseSpotDelimitedText(body, tipoSpot);

                            if (fromBody.Count > 0)
                            {
                                parsed = fromBody;
                                break;
                            }
                        }

                        if (parsed.Count > 0) break;
                        await page.WaitForTimeoutAsync(1000);
                    }

                    if (parsed.Count == 0)
                    {
                        parsed = await ExtractSpotTableFromFramesAsync(page, tipoSpot);
                    }

                    _logger.LogInformation(
                        "Consulta SPOT {Tipo} RUC={Ruc} [{Ini:yyyy-MM-dd}..{Fin:yyyy-MM-dd}]: {Count} registros.",
                        tipoSpot, rucEmpresa, inicio, fin, parsed.Count);

                    return new SpotWindowResult(true, inicio, fin, parsed, null);
                }
                finally
                {
                    page.Response -= OnResponse;
                }
            }, rucEmpresa, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Error en ventana SPOT {Tipo} RUC={Ruc} [{Ini}..{Fin}]", tipoSpot, rucEmpresa, inicio, fin);
            var msg = ex is InvalidOperationException
                ? ex.Message
                : $"No fue posible consultar {tipoSpot} en SUNAT para el periodo {inicio:yyyy-MM}.";
            return new SpotWindowResult(false, inicio, fin, [], msg);
        }
    }

    private static async Task<bool> OpenSpotModuleAsync(IPage page, TipoSpot tipoSpot)
    {
        var searchKeywords = tipoSpot switch
        {
            TipoSpot.Detracciones => new[] { "Consulta de Pago de Detracciones", "Consulta de Detracciones", "Detracciones" },
            TipoSpot.Percepciones => new[] { "Consultar Percepciones", "Comprobante de Percepción", "Percepciones" },
            TipoSpot.Retenciones => new[] { "Consultar Retenciones", "Comprobante de Retención", "Retenciones" },
            _ => new[] { "Detracciones" }
        };

        // Activar pestaña Empresas
        try
        {
            await page.EvaluateAsync(@"() => {
                const tab = document.querySelector('#divOpcionServicio2, a[onclick*=""Empresas""]');
                if (tab) tab.click();
            }");
            await page.WaitForTimeoutAsync(800);
        }
        catch { /* ignore */ }

        foreach (var kw in searchKeywords)
        {
            try
            {
                var clicked = await page.EvaluateAsync<bool>(@"(term) => {
                    const lower = term.toLowerCase();
                    const spans = Array.from(document.querySelectorAll('li span.spanNivelDescripcion, li a'));
                    const match = spans.find(s => (s.textContent || '').toLowerCase().includes(lower));
                    if (!match) return false;
                    match.click();
                    if (window.jQuery || window.$) {
                        const $ = window.jQuery || window.$;
                        $(match).trigger('click');
                    }
                    return true;
                }", kw);

                if (clicked) return true;
            }
            catch { /* try next keyword */ }
        }

        return false;
    }

    private static async Task FillAndSubmitSpotFormAsync(
        IPage page,
        TipoSpot tipoSpot,
        string rolContribuyente,
        DateOnly inicio,
        DateOnly fin)
    {
        var fechaIniStr = inicio.ToString("dd/MM/yyyy");
        var fechaFinStr = fin.ToString("dd/MM/yyyy");
        var isAgente = string.Equals(rolContribuyente, "Agente", StringComparison.OrdinalIgnoreCase);

        foreach (var frame in page.Frames)
        {
            if (frame == page.MainFrame) continue;
            try
            {
                var submitted = await frame.EvaluateAsync<bool>(@"(args) => {
                    const inputs = Array.from(document.querySelectorAll('input[type=""text""], input[type=""date""], input:not([type])'));
                    const ini = inputs.find(i => /ini|desde|fecIni|fechaInicio/i.test((i.id || '') + ' ' + (i.name || '')));
                    const fin = inputs.find(i => /fin|hasta|fecFin|fechaFin/i.test((i.id || '') + ' ' + (i.name || '')));
                    if (!ini && !fin) return false;

                    if (ini) { ini.value = args.ini; ini.dispatchEvent(new Event('change', { bubbles: true })); }
                    if (fin) { fin.value = args.fin; fin.dispatchEvent(new Event('change', { bubbles: true })); }

                    // Seleccionar rol (Proveedor/Sujeto vs Adquirente/Agente) si existe select o radio
                    const selects = Array.from(document.querySelectorAll('select'));
                    for (const sel of selects) {
                        const meta = ((sel.id || '') + ' ' + (sel.name || '')).toLowerCase();
                        if (meta.includes('tipo') || meta.includes('rol') || meta.includes('consulta')) {
                            const opts = Array.from(sel.options);
                            const target = opts.find(o => args.isAgente
                                ? /adquirente|agente|emisor|comprador/i.test(o.text)
                                : /proveedor|sujeto|receptor|vendedor/i.test(o.text));
                            if (target) {
                                sel.value = target.value;
                                sel.dispatchEvent(new Event('change', { bubbles: true }));
                            }
                        }
                    }

                    const btn = document.querySelector('button[type=""submit""], input[type=""submit""], #btnConsultar, #btnBuscar')
                        || Array.from(document.querySelectorAll('button, input[type=""button""]'))
                            .find(b => /consultar|buscar/i.test((b.textContent || b.value || '')));
                    if (btn) btn.click();
                    return true;
                }", new { ini = fechaIniStr, fin = fechaFinStr, isAgente, tipo = tipoSpot.ToString() });

                if (submitted) return;
            }
            catch { /* cross-origin frame */ }
        }
    }

    private static async Task<List<SpotRegistroDto>> ExtractSpotTableFromFramesAsync(IPage page, TipoSpot tipoSpot)
    {
        var results = new List<SpotRegistroDto>();
        foreach (var frame in page.Frames)
        {
            if (frame == page.MainFrame) continue;
            try
            {
                var rawRowsJson = await frame.EvaluateAsync<string>(@"() => {
                    const out = [];
                    const tables = Array.from(document.querySelectorAll('table'));
                    for (const tbl of tables) {
                        const rows = Array.from(tbl.querySelectorAll('tbody tr'));
                        if (rows.length === 0) continue;
                        for (const tr of rows) {
                            const cells = Array.from(tr.querySelectorAll('td')).map(td => (td.innerText || '').trim());
                            if (cells.length >= 5) out.push(cells);
                        }
                        if (out.length > 0) break;
                    }
                    return JSON.stringify(out);
                }");

                if (string.IsNullOrWhiteSpace(rawRowsJson)) continue;

                using var doc = JsonDocument.Parse(rawRowsJson);
                if (doc.RootElement.ValueKind != JsonValueKind.Array) continue;

                foreach (var row in doc.RootElement.EnumerateArray())
                {
                    var cells = row.EnumerateArray().Select(c => c.GetString() ?? string.Empty).ToList();
                    if (cells.Count < 5) continue;

                    var constancia = cells[0];
                    if (string.IsNullOrWhiteSpace(constancia) || constancia.Contains("No se encontraron", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var fecha = cells.FirstOrDefault(c => c.Length >= 8 && (c.Contains('/') || c.Contains('-'))) ?? string.Empty;
                    var ruc = cells.FirstOrDefault(c => c.Length == 11 && c.All(char.IsDigit)) ?? string.Empty;
                    var decimals = cells.Select(TryParseDecimal).Where(d => d.HasValue).Select(d => d!.Value).ToList();
                    var montoSpot = decimals.Count > 0 ? decimals[^1] : 0m;
                    var montoBase = decimals.Count > 1 ? decimals[^2] : montoSpot;

                    results.Add(new SpotRegistroDto(
                        $"{tipoSpot}|{constancia}|{fecha}",
                        tipoSpot.ToString(),
                        constancia,
                        fecha,
                        ruc,
                        cells.ElementAtOrDefault(2) ?? string.Empty,
                        null,
                        cells.FirstOrDefault(c => c.Contains('-') && c.Length <= 20),
                        null,
                        "PEN",
                        montoBase,
                        montoSpot,
                        null,
                        "Registrado"));
                }

                if (results.Count > 0) break;
            }
            catch { /* ignore frame */ }
        }

        return results;
    }

    /// <summary>
    /// Parser puro y testeable de respuestas JSON de módulos SPOT SUNAT (Detracciones / Percepciones / Retenciones).
    /// </summary>
    public static List<SpotRegistroDto> ParseSpotJson(string json, TipoSpot tipoSpot)
    {
        var results = new List<SpotRegistroDto>();
        if (string.IsNullOrWhiteSpace(json)) return results;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            JsonElement? arrayNode = root.ValueKind == JsonValueKind.Array ? root : null;

            if (arrayNode is null && root.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in new[] { "rows", "data", "registros", "lista", "detracciones", "percepciones", "retenciones", "items" })
                {
                    if (root.TryGetProperty(prop, out var node) && node.ValueKind == JsonValueKind.Array)
                    {
                        arrayNode = node;
                        break;
                    }
                }
            }

            if (arrayNode is null) return results;

            foreach (var item in arrayNode.Value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;

                var constancia = ReadString(item, "numConstancia", "numeroConstancia", "nroConstancia", "numComprobante", "numero") ?? string.Empty;
                var fecha = ReadString(item, "fecPago", "fechaPago", "fecEmision", "fechaOperacion", "fecha") ?? string.Empty;
                var ruc = ReadString(item, "numRucProveedor", "numRucAdquirente", "rucContraparte", "numRuc", "ruc") ?? string.Empty;
                var razon = ReadString(item, "desRazonSocial", "razonSocial", "nombreProveedor", "nombreAdquirente") ?? string.Empty;
                var tipoCpe = ReadString(item, "codTipoComp", "tipoComprobante", "codCpe");
                var serie = ReadString(item, "numSerie", "serie");
                var num = ReadString(item, "numDoc", "numeroComprobante");
                var serieNum = !string.IsNullOrWhiteSpace(serie) && !string.IsNullOrWhiteSpace(num)
                    ? $"{serie}-{num}"
                    : ReadString(item, "serieNumero", "comprobante");
                var codBien = ReadString(item, "codBienServicio", "codBien", "bienServicio");
                var moneda = ReadString(item, "codMoneda", "moneda") ?? "PEN";
                var montoBase = ReadDecimal(item, "mtoOperacion", "montoBase", "importeBase", "mtoTotal");
                var montoSpot = ReadDecimal(item, "mtoDeposito", "montoDetraccion", "montoPercepcion", "montoRetencion", "montoSpot", "mtoSpot");
                var periodo = ReadString(item, "perTributario", "periodo", "periodoTributario");
                var estado = ReadString(item, "desEstado", "estado") ?? "Registrado";

                if (string.IsNullOrWhiteSpace(constancia) && string.IsNullOrWhiteSpace(ruc) && montoSpot == 0m)
                    continue;

                results.Add(new SpotRegistroDto(
                    $"{tipoSpot}|{constancia}|{serieNum}|{fecha}",
                    tipoSpot.ToString(),
                    constancia,
                    fecha,
                    ruc,
                    razon,
                    tipoCpe,
                    serieNum,
                    codBien,
                    moneda,
                    montoBase,
                    montoSpot,
                    periodo,
                    estado));
            }
        }
        catch { /* ignore non-matching JSON */ }

        return results;
    }

    /// <summary>
    /// Parser puro y testeable de exportaciones CSV / TXT delimitadas por coma o pipe de SUNAT Detracciones.
    /// </summary>
    public static List<SpotRegistroDto> ParseSpotDelimitedText(string content, TipoSpot tipoSpot)
    {
        var results = new List<SpotRegistroDto>();
        if (string.IsNullOrWhiteSpace(content)) return results;

        var lines = content.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 2) return results;

        var delimiter = lines[0].Contains('|') ? '|' : (lines[0].Contains(';') ? ';' : ',');
        var headers = lines[0].Split(delimiter).Select(h => h.Trim().ToLowerInvariant()).ToList();

        int FindCol(params string[] keywords)
        {
            for (var i = 0; i < headers.Count; i++)
            {
                if (keywords.Any(k => headers[i].Contains(k, StringComparison.Ordinal)))
                    return i;
            }
            return -1;
        }

        var colConstancia = FindCol("constancia", "nro", "numero");
        var colFecha = FindCol("fecha");
        var colRuc = FindCol("ruc");
        var colRazon = FindCol("razon", "nombre", "proveedor", "adquirente");
        var colSerie = FindCol("serie");
        var colComp = FindCol("comprobante", "numero doc");
        var colBien = FindCol("bien", "servicio");
        var colMonto = FindCol("deposito", "detraccion", "percepcion", "retencion", "monto");
        var colPeriodo = FindCol("periodo");

        if (colConstancia < 0 && colMonto < 0) return results;

        for (var r = 1; r < lines.Length; r++)
        {
            var cols = lines[r].Split(delimiter).Select(c => c.Trim().Trim('"')).ToList();
            if (cols.Count < 4) continue;

            string At(int idx) => idx >= 0 && idx < cols.Count ? cols[idx] : string.Empty;

            var constancia = At(colConstancia);
            var fecha = At(colFecha);
            var ruc = At(colRuc);
            var razon = At(colRazon);
            var serie = At(colSerie);
            var comp = At(colComp);
            var serieNum = !string.IsNullOrWhiteSpace(serie) && !string.IsNullOrWhiteSpace(comp)
                ? $"{serie}-{comp}"
                : (!string.IsNullOrWhiteSpace(comp) ? comp : serie);
            var monto = TryParseDecimal(At(colMonto)) ?? 0m;

            if (string.IsNullOrWhiteSpace(constancia) && monto == 0m) continue;

            results.Add(new SpotRegistroDto(
                $"{tipoSpot}|{constancia}|{serieNum}|{fecha}",
                tipoSpot.ToString(),
                constancia,
                fecha,
                ruc,
                razon,
                null,
                string.IsNullOrWhiteSpace(serieNum) ? null : serieNum,
                string.IsNullOrWhiteSpace(At(colBien)) ? null : At(colBien),
                "PEN",
                monto,
                monto,
                string.IsNullOrWhiteSpace(At(colPeriodo)) ? null : At(colPeriodo),
                "Registrado"));
        }

        return results;
    }

    private static string? ReadString(JsonElement obj, params string[] names)
    {
        foreach (var name in names)
        {
            if (obj.TryGetProperty(name, out var prop))
            {
                if (prop.ValueKind == JsonValueKind.String)
                {
                    var s = prop.GetString();
                    if (!string.IsNullOrWhiteSpace(s)) return s.Trim();
                }
                else if (prop.ValueKind is JsonValueKind.Number)
                {
                    return prop.ToString();
                }
            }
        }
        return null;
    }

    private static decimal ReadDecimal(JsonElement obj, params string[] names)
    {
        foreach (var name in names)
        {
            if (obj.TryGetProperty(name, out var prop))
            {
                if (prop.ValueKind == JsonValueKind.Number && prop.TryGetDecimal(out var d))
                    return d;
                if (prop.ValueKind == JsonValueKind.String && TryParseDecimal(prop.GetString()) is { } parsed)
                    return parsed;
            }
        }
        return 0m;
    }

    private static decimal? TryParseDecimal(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var clean = raw.Replace("S/", "", StringComparison.OrdinalIgnoreCase).Replace(" ", "").Replace(",", "").Trim();
        return decimal.TryParse(clean, NumberStyles.Any, CultureInfo.InvariantCulture, out var val) ? val : null;
    }
}
