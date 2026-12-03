using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Polly;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Contracts.Descargas;

namespace RiqsiySunat.Infrastructure.Sunat.Internal;

/// <summary>
/// Motor multi-tenant para descarga de XML, CDR, PDF y Metadata desde la API interna de SUNAT (api-cpe.sunat.gob.pe).
/// - Reutiliza un HttpClient + CookieContainer por sesión (TenantId, RUC, BearerToken) para conservar cookies F5 WAF actualizadas.
/// - Timeout acotado (20s) sin bucle de reintentos sobre timeouts (evita bloqueos de 15 min).
/// - Renovación automática única de sesión en Redis ante 401 o tarpit/timeout del WAF F5.
/// </summary>
public sealed class ApiCpeDownloader : IApiCpeDownloader, IDisposable
{
    private const string BaseApiUrl = "https://api-cpe.sunat.gob.pe/v1/contribuyente/consultacpe/comprobantes";
    private const string ParametrosUrl = "https://api-cpe.sunat.gob.pe/v1/contribuyente/consultacpe/parametros";
    private const string OriginHeader = "https://e-factura.sunat.gob.pe";
    private const string RefererHeader = "https://e-factura.sunat.gob.pe/";
    private const string UserAgentHeader = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36";

    private sealed class CachedSessionClient(string bearerToken, HttpClient client)
    {
        public string BearerToken { get; } = bearerToken;
        public HttpClient Client { get; } = client;
        public volatile bool WarmedUp;
    }

    private readonly ISunatTokenBroker _tokenBroker;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ApiCpeDownloader> _logger;
    private readonly ResiliencePipeline<HttpResponseMessage> _retryPipeline;
    private readonly ConcurrentDictionary<string, CachedSessionClient> _clients = new();

    public ApiCpeDownloader(
        ISunatTokenBroker tokenBroker,
        IConfiguration configuration,
        ILogger<ApiCpeDownloader> logger)
    {
        _tokenBroker = tokenBroker;
        _configuration = configuration;
        _logger = logger;

        // Reintentar ÚNICAMENTE 1 vez errores transitorios HTTP 5xx/429 (NUNCA reintentar TaskCanceledException/Timeout)
        _retryPipeline = new ResiliencePipelineBuilder<HttpResponseMessage>()
            .AddRetry(new Polly.Retry.RetryStrategyOptions<HttpResponseMessage>
            {
                MaxRetryAttempts = 1,
                Delay = TimeSpan.FromMilliseconds(800),
                BackoffType = DelayBackoffType.Constant,
                ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                    .Handle<HttpRequestException>()
                    .HandleResult(r => r.StatusCode is HttpStatusCode.TooManyRequests
                        or HttpStatusCode.InternalServerError
                        or HttpStatusCode.BadGateway
                        or HttpStatusCode.ServiceUnavailable
                        or HttpStatusCode.GatewayTimeout)
            })
            .Build();
    }

    public static string BuildCpeKey(string rucEmisor, string tipoCpe, string serie, string numero, string rol)
    {
        var numNorm = numero.Trim().TrimStart('0');
        if (string.IsNullOrEmpty(numNorm)) numNorm = "0";
        var tipoNorm = tipoCpe.Trim().PadLeft(2, '0');
        var rolNorm = string.IsNullOrWhiteSpace(rol) ? "2" : rol.Trim();
        return $"{rucEmisor.Trim()}-{tipoNorm}-{serie.Trim().ToUpperInvariant()}-{numNorm}-{rolNorm}";
    }

    public async Task<CpeDownloadArtifact> DescargarComprobanteAsync(
        Guid tenantId,
        string rucEmpresa,
        string usuarioSol,
        string claveSol,
        DescargaCpeItemInput item,
        bool incluirXml,
        bool incluirCdr,
        bool incluirPdf,
        CancellationToken ct = default)
    {
        var cpeKey = BuildCpeKey(item.RucEmisor, item.TipoCpe, item.Serie, item.Numero, item.Rol);
        var sw = Stopwatch.StartNew();

        var session = await _tokenBroker.GetOrAcquireSessionAsync(
            tenantId, rucEmpresa, usuarioSol, claveSol, forceRefresh: false, ct: ct);

        var (artifact, needsSessionRefresh) = await TryDownloadWithSessionAsync(
            tenantId, rucEmpresa, session, cpeKey, incluirXml, incluirCdr, incluirPdf, ct);

        // Si SUNAT responde 401 o WAF F5 hace tarpit/timeout por cookies incompletas, renovar sesión en Redis 1 vez
        if (needsSessionRefresh)
        {
            _logger.LogWarning(
                "Sesión api-cpe expirada o bloqueada por WAF para {CpeKey} (RUC={Ruc}). Renovando sesión SOL fresca en Redis...",
                cpeKey, rucEmpresa);

            EvictClient(tenantId, rucEmpresa);
            await _tokenBroker.InvalidateSessionAsync(tenantId, rucEmpresa, ct);
            session = await _tokenBroker.GetOrAcquireSessionAsync(
                tenantId, rucEmpresa, usuarioSol, claveSol, forceRefresh: true, ct: ct);

            (artifact, _) = await TryDownloadWithSessionAsync(
                tenantId, rucEmpresa, session, cpeKey, incluirXml, incluirCdr, incluirPdf, ct);
        }

        _logger.LogInformation(
            "Descarga CPE {CpeKey} finalizada en {Ms}ms -> Exito={Exito}, XML={Xml}, CDR={Cdr}, PDF={Pdf}, Err={Err}",
            cpeKey, sw.ElapsedMilliseconds, artifact.Exito,
            artifact.XmlBytes is { Length: > 0 },
            artifact.CdrBytes is { Length: > 0 },
            artifact.PdfBytes is { Length: > 0 },
            artifact.MensajeError ?? "ninguno");

        return artifact;
    }

    private async Task<(CpeDownloadArtifact Artifact, bool NeedsSessionRefresh)> TryDownloadWithSessionAsync(
        Guid tenantId,
        string rucEmpresa,
        SunatSessionPayload session,
        string cpeKey,
        bool incluirXml,
        bool incluirCdr,
        bool incluirPdf,
        CancellationToken ct)
    {
        var cachedClient = GetOrCreateClient(tenantId, rucEmpresa, session);
        var client = cachedClient.Client;

        // Warmup 1 vez por sesión: valida el Bearer contra /parametros (~500ms) e inyecta cookies F5 específicas de api-cpe (TS012c881c / TS6302848e027)
        if (!cachedClient.WarmedUp)
        {
            var warmupOk = await CheckSessionHealthAsync(client, ct);
            if (warmupOk == false)
                return (new CpeDownloadArtifact(cpeKey, false, null, null, null, null, "Sesión SUNAT expirada"), true);
            if (warmupOk == true)
                cachedClient.WarmedUp = true;
        }

        string? metadataJson = null;
        string? mensajeError = null;
        byte[]? xmlBytes = null;
        byte[]? cdrBytes = null;
        byte[]? pdfBytes = null;

        // 1) Metadata JSON del comprobante (también valida sesión/WAF, detecta 502/503 y Error 113 al instante)
        var metaUrl = $"{BaseApiUrl}/{cpeKey}";
        try
        {
            using var metaRes = await SendWithRetryAsync(client, metaUrl, ct);

            if (metaRes.StatusCode == HttpStatusCode.Unauthorized)
                return (new CpeDownloadArtifact(cpeKey, false, null, null, null, null, "Sesión SUNAT expirada"), true);

            if ((int)metaRes.StatusCode >= 500)
            {
                _logger.LogWarning("SUNAT /comprobantes devolvió HTTP {Status} para {CpeKey}.", (int)metaRes.StatusCode, cpeKey);
                // Corte rápido: si el microservicio /comprobantes de SUNAT responde 502/503/504, activar flag de indisponibilidad sin perder tiempo en /02 /03 /01
                return (new CpeDownloadArtifact(
                    cpeKey, false, null, null, null, null,
                    "El servicio de comprobantes de SUNAT no está disponible en este momento.",
                    ServicioSunatNoDisponible: true), false);
            }

            var metaBody = await metaRes.Content.ReadAsStringAsync(ct);
            if (metaRes.IsSuccessStatusCode)
            {
                metadataJson = metaBody;
            }
            else if (metaBody.Contains("113", StringComparison.OrdinalIgnoreCase) ||
                     metaBody.Contains("No hay resultados", StringComparison.OrdinalIgnoreCase))
            {
                // Corte rápido: si SUNAT indica Error 113 (no existe en Consulta CPE), no perder tiempo en /02 /03 /01
                return (new CpeDownloadArtifact(
                    cpeKey, false, null, null, null, null,
                    "SUNAT no tiene archivos disponibles para este comprobante."), false);
            }
            else
            {
                _logger.LogWarning("SUNAT /comprobantes devolvió HTTP {Status} para {CpeKey}.", (int)metaRes.StatusCode, cpeKey);
                mensajeError = "SUNAT no permitió consultar este comprobante en este momento.";
            }
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            // Verificar en ~500ms si la sesión sigue viva contra /parametros antes de forzar un nuevo login SOL
            var sessionStillValid = await CheckSessionHealthAsync(client, ct);
            if (sessionStillValid == false)
            {
                return (new CpeDownloadArtifact(
                    cpeKey, false, null, null, null, null,
                    "Sesión SUNAT expirada."), true);
            }

            _logger.LogWarning("Timeout (15s) consultando metadata CPE {CpeKey} en SUNAT (sessionValid={Valid}).", cpeKey, sessionStillValid);
            return (new CpeDownloadArtifact(
                cpeKey, false, null, null, null, null,
                "El servicio de comprobantes de SUNAT no está respondiendo en este momento.",
                ServicioSunatNoDisponible: true), false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error consultando metadata CPE {CpeKey}", cpeKey);
            return (new CpeDownloadArtifact(
                cpeKey, false, null, null, null, null,
                "No fue posible conectar con el servicio de comprobantes de SUNAT.",
                ServicioSunatNoDisponible: true), false);
        }

        await Task.Delay(350, ct);

        // 2) XML UBL 2.1 (.../02)
        if (incluirXml)
        {
            var (bytes, unauth) = await DownloadAndExtractFileAsync(client, $"{BaseApiUrl}/{cpeKey}/02", ".xml", ct);
            if (unauth)
                return (new CpeDownloadArtifact(cpeKey, false, null, null, null, null, "Sesión SUNAT expirada"), true);
            xmlBytes = bytes;
            await Task.Delay(350, ct);
        }

        // 3) CDR (.../03)
        if (incluirCdr)
        {
            var (bytes, unauth) = await DownloadAndExtractFileAsync(client, $"{BaseApiUrl}/{cpeKey}/03", ".xml", ct);
            if (unauth)
                return (new CpeDownloadArtifact(cpeKey, false, null, null, null, null, "Sesión SUNAT expirada"), true);
            cdrBytes = bytes;
            await Task.Delay(350, ct);
        }

        // 4) PDF (.../01)
        if (incluirPdf)
        {
            var (bytes, unauth) = await DownloadAndExtractFileAsync(client, $"{BaseApiUrl}/{cpeKey}/01", ".pdf", ct);
            if (unauth)
                return (new CpeDownloadArtifact(cpeKey, false, null, null, null, null, "Sesión SUNAT expirada"), true);
            pdfBytes = bytes;
        }

        var exito = xmlBytes is { Length: > 0 } || cdrBytes is { Length: > 0 } || pdfBytes is { Length: > 0 };
        if (!exito && string.IsNullOrWhiteSpace(mensajeError))
        {
            mensajeError = "No fue posible descargar XML, CDR ni PDF desde SUNAT para este comprobante.";
        }

        return (new CpeDownloadArtifact(cpeKey, exito, xmlBytes, cdrBytes, pdfBytes, metadataJson, exito ? null : mensajeError), false);
    }

    private async Task<(byte[]? FileBytes, bool Unauthorized)> DownloadAndExtractFileAsync(
        HttpClient client,
        string url,
        string expectedExtension,
        CancellationToken ct)
    {
        try
        {
            using var res = await SendWithRetryAsync(client, url, ct);
            if (res.StatusCode == HttpStatusCode.Unauthorized)
                return (null, true);

            if (!res.IsSuccessStatusCode)
                return (null, false);

            var rawBytes = await res.Content.ReadAsByteArrayAsync(ct);
            if (rawBytes.Length == 0)
                return (null, false);

            var payloadBytes = UnwrapSunatPayload(rawBytes, res.Content.Headers.ContentType?.MediaType);
            if (payloadBytes is null || payloadBytes.Length == 0)
                return (null, false);

            if (payloadBytes.Length >= 4 && payloadBytes[0] == 0x50 && payloadBytes[1] == 0x4B)
            {
                using var ms = new MemoryStream(payloadBytes);
                using var archive = new ZipArchive(ms, ZipArchiveMode.Read);
                var entry = archive.Entries.FirstOrDefault(e =>
                    e.Name.EndsWith(expectedExtension, StringComparison.OrdinalIgnoreCase) && e.Length > 0)
                    ?? archive.Entries.FirstOrDefault(e => e.Length > 0);

                if (entry is null)
                    return (null, false);

                using var entryStream = entry.Open();
                using var outMs = new MemoryStream();
                await entryStream.CopyToAsync(outMs, ct);
                return (outMs.ToArray(), false);
            }

            return (payloadBytes, false);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning("Timeout (20s) descargando archivo CPE desde {Url}", url);
            return (null, false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Error descargando archivo CPE desde {Url}", url);
            return (null, false);
        }
    }

    public static byte[]? UnwrapSunatPayload(byte[] rawBytes, string? mediaType)
    {
        if (rawBytes.Length == 0) return null;

        var looksJson = (mediaType?.Contains("json", StringComparison.OrdinalIgnoreCase) ?? false) || IsJsonBytes(rawBytes);
        if (!looksJson)
            return rawBytes;

        try
        {
            var jsonStr = Encoding.UTF8.GetString(rawBytes);
            using var doc = JsonDocument.Parse(jsonStr);
            var b64 = ExtractBase64FromJson(doc.RootElement);
            return string.IsNullOrWhiteSpace(b64) ? null : Convert.FromBase64String(b64.Trim());
        }
        catch
        {
            return null;
        }
    }

    private static string? ExtractBase64FromJson(JsonElement root)
    {
        string[] base64Props = ["valArchivo", "archivo", "data", "file", "contenido", "arcCpe", "arcCdr"];

        foreach (var prop in base64Props)
        {
            if (root.TryGetProperty(prop, out var val) && val.ValueKind == JsonValueKind.String)
                return val.GetString();
        }

        if ((root.TryGetProperty("data", out var nested) || root.TryGetProperty("response", out nested)) &&
            nested.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in base64Props)
            {
                if (nested.TryGetProperty(prop, out var val) && val.ValueKind == JsonValueKind.String)
                    return val.GetString();
            }
        }

        return null;
    }

    private static bool IsJsonBytes(byte[] bytes)
    {
        var i = 0;
        while (i < bytes.Length && char.IsWhiteSpace((char)bytes[i])) i++;
        return i < bytes.Length && (bytes[i] == (byte)'{' || bytes[i] == (byte)'[');
    }

    private Task<HttpResponseMessage> SendWithRetryAsync(HttpClient client, string url, CancellationToken ct)
    {
        return _retryPipeline.ExecuteAsync(async innerCt =>
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url)
            {
                Version = HttpVersion.Version11,
                VersionPolicy = HttpVersionPolicy.RequestVersionExact
            };
            return await client.SendAsync(req, innerCt);
        }, ct).AsTask();
    }

    /// <summary>
    /// Verifica en ~500ms si la sesión Bearer sigue activa contra /parametros (y captura cookies F5 TS* específicas de api-cpe).
    /// Devuelve: true = sesión viva (200 OK), false = sesión expirada (401), null = error de red inconcluso.
    /// </summary>
    private async Task<bool?> CheckSessionHealthAsync(HttpClient client, CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(8));
            using var req = new HttpRequestMessage(HttpMethod.Get, ParametrosUrl)
            {
                Version = HttpVersion.Version11,
                VersionPolicy = HttpVersionPolicy.RequestVersionExact
            };
            using var res = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            if (res.IsSuccessStatusCode) return true;
            if (res.StatusCode == HttpStatusCode.Unauthorized) return false;
            return null;
        }
        catch
        {
            return null;
        }
    }

    private CachedSessionClient GetOrCreateClient(Guid tenantId, string rucEmpresa, SunatSessionPayload session)
    {
        var key = $"{tenantId:N}:{rucEmpresa.Trim()}";
        if (_clients.TryGetValue(key, out var existing) &&
            string.Equals(existing.BearerToken, session.BearerToken, StringComparison.Ordinal))
        {
            return existing;
        }

        var fresh = new CachedSessionClient(session.BearerToken, CreateSunatHttpClient(session));
        _clients.AddOrUpdate(key, fresh, (_, old) =>
        {
            try { old.Client.Dispose(); } catch { /* ignore */ }
            return fresh;
        });
        return fresh;
    }

    private void EvictClient(Guid tenantId, string rucEmpresa)
    {
        var key = $"{tenantId:N}:{rucEmpresa.Trim()}";
        if (_clients.TryRemove(key, out var old))
        {
            try { old.Client.Dispose(); } catch { /* ignore */ }
        }
    }

    private HttpClient CreateSunatHttpClient(SunatSessionPayload session)
    {
        var cookieContainer = new CookieContainer();
        foreach (var c in session.Cookies)
        {
            try
            {
                var cleanDomain = (c.Domain ?? string.Empty).TrimStart('.');
                if (string.IsNullOrWhiteSpace(cleanDomain)) cleanDomain = "sunat.gob.pe";
                var path = string.IsNullOrWhiteSpace(c.Path) ? "/" : c.Path;
                cookieContainer.Add(new Cookie(c.Name, c.Value, path, cleanDomain));

                if (cleanDomain.Contains("sunat.gob.pe", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        cookieContainer.Add(new Uri("https://api-cpe.sunat.gob.pe/"), new Cookie(c.Name, c.Value, "/", "api-cpe.sunat.gob.pe"));
                    }
                    catch { /* ignore */ }
                }
            }
            catch { /* ignore */ }
        }

        var handler = new SocketsHttpHandler
        {
            CookieContainer = cookieContainer,
            UseCookies = true,
            AutomaticDecompression = DecompressionMethods.All,
            SslOptions = new System.Net.Security.SslClientAuthenticationOptions
            {
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
            },
            ConnectTimeout = TimeSpan.FromSeconds(15),
            PooledConnectionLifetime = TimeSpan.FromMinutes(10)
        };

        var proxyServer = _configuration["Sunat:ProxyServer"];
        if (!string.IsNullOrWhiteSpace(proxyServer))
        {
            var webProxy = new WebProxy(proxyServer);
            var proxyUser = _configuration["Sunat:ProxyUsername"];
            var proxyPass = _configuration["Sunat:ProxyPassword"];
            if (!string.IsNullOrWhiteSpace(proxyUser))
                webProxy.Credentials = new NetworkCredential(proxyUser, proxyPass);
            handler.Proxy = webProxy;
            handler.UseProxy = true;
        }

        var client = new HttpClient(handler, disposeHandler: true)
        {
            Timeout = TimeSpan.FromSeconds(15)
        };

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.BearerToken);
        client.DefaultRequestHeaders.Add("Accept", "application/json, text/plain, */*");
        client.DefaultRequestHeaders.Add("Accept-Language", "es-ES,es;q=0.9");
        client.DefaultRequestHeaders.Add("Origin", OriginHeader);
        client.DefaultRequestHeaders.Add("Referer", RefererHeader);
        client.DefaultRequestHeaders.Add("User-Agent", UserAgentHeader);
        client.DefaultRequestHeaders.Add("Sec-Ch-Ua", "\"Chromium\";v=\"130\", \"Google Chrome\";v=\"130\", \"Not?A_Brand\";v=\"99\"");
        client.DefaultRequestHeaders.Add("Sec-Ch-Ua-Mobile", "?0");
        client.DefaultRequestHeaders.Add("Sec-Ch-Ua-Platform", "\"Windows\"");
        client.DefaultRequestHeaders.Add("Sec-Fetch-Dest", "empty");
        client.DefaultRequestHeaders.Add("Sec-Fetch-Mode", "cors");
        client.DefaultRequestHeaders.Add("Sec-Fetch-Site", "same-site");

        return client;
    }

    public void Dispose()
    {
        foreach (var kv in _clients)
        {
            try { kv.Value.Client.Dispose(); } catch { /* ignore */ }
        }
        _clients.Clear();
    }
}
