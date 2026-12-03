using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Polly;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Infrastructure.Sunat.Official;

/// <summary>
/// Conector oficial de la API SIRE de SUNAT (RCE Compras y RVIE Ventas):
/// 1) Solicita exportación de propuesta (obtiene numTicket)
/// 2) Hace polling al estado del ticket hasta codEstadoProceso == "06"
/// 3) Descarga el archivo .zip del reporte y parsea el .txt delimitado por pipe (|)
/// </summary>
public class SireApiClient : ISireApiClient
{
    private const string BaseSireUrl = "https://api-sire.sunat.gob.pe/v1/contribuyente/migeigv/libros";
    private readonly IHttpClientFactory _httpFactory;
    private readonly ISunatOAuthClient _oauth;
    private readonly ILogger<SireApiClient> _logger;
    private readonly ResiliencePipeline<HttpResponseMessage> _retryPipeline;

    public SireApiClient(
        IHttpClientFactory httpFactory,
        ISunatOAuthClient oauth,
        ILogger<SireApiClient> logger)
    {
        _httpFactory = httpFactory;
        _oauth = oauth;
        _logger = logger;

        _retryPipeline = new ResiliencePipelineBuilder<HttpResponseMessage>()
            .AddRetry(new Polly.Retry.RetryStrategyOptions<HttpResponseMessage>
            {
                MaxRetryAttempts = 3,
                Delay = TimeSpan.FromSeconds(1),
                BackoffType = DelayBackoffType.Exponential,
                ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                    .Handle<HttpRequestException>()
                    .Handle<TaskCanceledException>()
                    .HandleResult(r => r.StatusCode is HttpStatusCode.TooManyRequests
                        or HttpStatusCode.BadGateway
                        or HttpStatusCode.ServiceUnavailable
                        or HttpStatusCode.GatewayTimeout)
            })
            .Build();
    }

    public async Task<SirePropuestaDownloadResult> ConsultarPropuestaAsync(
        Guid tenantId,
        string ruc,
        string usuarioSol,
        string claveSol,
        string sireClientId,
        string sireClientSecret,
        TipoRegistroSire tipoRegistro,
        string periodo,
        Func<int, string, Task>? onProgress = null,
        CancellationToken ct = default)
    {
        if (onProgress is not null)
            await onProgress(10, "Autenticando con el servicio oficial SIRE de SUNAT...");

        var token = await _oauth.GetSireAccessTokenAsync(
            tenantId, ruc, usuarioSol, claveSol, sireClientId, sireClientSecret, forceRefresh: false, ct);

        if (onProgress is not null)
            await onProgress(25, $"Solicitando propuesta {(tipoRegistro == TipoRegistroSire.RceCompras ? "RCE Compras" : "RVIE Ventas")} del periodo {periodo}...");

        var (ticket, emptyPeriod) = await RequestExportTicketAsync(
            tenantId, ruc, usuarioSol, claveSol, sireClientId, sireClientSecret, token, tipoRegistro, periodo, ct);

        if (emptyPeriod || string.IsNullOrWhiteSpace(ticket))
        {
            if (onProgress is not null)
                await onProgress(95, "SUNAT no reporta comprobantes para el periodo seleccionado.");
            return new SirePropuestaDownloadResult(ticket, null, []);
        }

        var codLibro = tipoRegistro == TipoRegistroSire.RceCompras ? "080000" : "140000";

        if (onProgress is not null)
            await onProgress(45, $"Ticket {ticket} generado. Esperando procesamiento de SUNAT...");

        // Polling del estado del ticket según Manual SUNAT v28 (5.31):
        //   00..05 = En proceso / Pendiente (seguir esperando)
        //   06     = Terminado (listo para descargar en 5.32)
        string? nomArchivoReporte = null;
        string? codTipoArchivoReporte = null;
        string? codProceso = null;

        var deadline = DateTime.UtcNow.AddSeconds(120);
        var pollAttempt = 0;

        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            pollAttempt++;

            var status = await QueryTicketStatusAsync(token, periodo, ticket, codLibro, ct);
            if (status is not null)
            {
                codProceso ??= status.CodProceso;
                var stateKind = ClassifyTicketStatus(status.CodEstadoProceso, status.DesEstadoProceso);

                if (stateKind == TicketStateKind.Completed)
                {
                    nomArchivoReporte = status.NomArchivoReporte;
                    codTipoArchivoReporte = status.CodTipoArchivoReporte;
                    break;
                }

                if (stateKind == TicketStateKind.Empty)
                {
                    return new SirePropuestaDownloadResult(ticket, null, []);
                }

                if (stateKind == TicketStateKind.Failed)
                {
                    throw new InvalidOperationException(
                        $"SUNAT reportó un error al generar la propuesta SIRE ({status.DesEstadoProceso ?? status.CodEstadoProceso}).");
                }
            }

            var pct = Math.Min(78, 45 + pollAttempt * 2);
            if (onProgress is not null)
                await onProgress(pct, $"SUNAT está procesando tu propuesta SIRE (ticket {ticket})...");

            await Task.Delay(TimeSpan.FromSeconds(2.5), ct);
        }

        if (string.IsNullOrWhiteSpace(nomArchivoReporte))
        {
            _logger.LogInformation("Ticket SIRE {Ticket} sin archivo descargable para RUC={Ruc} Periodo={Periodo}.", ticket, ruc, periodo);
            return new SirePropuestaDownloadResult(ticket, null, []);
        }

        if (onProgress is not null)
            await onProgress(82, "Descargando y procesando archivo ZIP de comprobantes SIRE...");

        var zipBytes = await DownloadReportZipAsync(
            token, nomArchivoReporte, codTipoArchivoReporte, periodo, codProceso ?? "10", ticket, codLibro, ct);

        var rows = SireTxtParser.ParseZip(zipBytes, tipoRegistro);

        _logger.LogInformation(
            "Propuesta SIRE ({Tipo}) descargada para RUC={Ruc} Periodo={Periodo}: {Count} comprobantes.",
            tipoRegistro, ruc, periodo, rows.Count);

        return new SirePropuestaDownloadResult(ticket, nomArchivoReporte, rows);
    }

    public enum TicketStateKind
    {
        Processing,
        Completed,
        Empty,
        Failed
    }

    public static TicketStateKind ClassifyTicketStatus(string? codEstadoProceso, string? desEstadoProceso)
    {
        var code = (codEstadoProceso ?? string.Empty).Trim();
        var desc = (desEstadoProceso ?? string.Empty).Trim().ToLowerInvariant();

        if (desc.Contains("sin registro") || desc.Contains("no existe") || desc.Contains("sin movimiento"))
            return TicketStateKind.Empty;

        if (desc.Contains("en proceso") || desc.Contains("pendiente") || desc.Contains("cargado") || desc.Contains("enviado") || desc.Contains("validando"))
            return TicketStateKind.Processing;

        if (desc.Contains("error") || desc.Contains("rechaz") || desc.Contains("fallid") || code == "99")
            return TicketStateKind.Failed;

        if (code == "06" || desc == "terminado" || desc.StartsWith("terminado"))
            return TicketStateKind.Completed;

        // Códigos 00..05 en SIRE indican estados intermedios / en proceso
        return TicketStateKind.Processing;
    }

    private async Task<(string? Ticket, bool EmptyPeriod)> RequestExportTicketAsync(
        Guid tenantId,
        string ruc,
        string usuarioSol,
        string claveSol,
        string sireClientId,
        string sireClientSecret,
        string token,
        TipoRegistroSire tipoRegistro,
        string periodo,
        CancellationToken ct)
    {
        var urls = tipoRegistro == TipoRegistroSire.RceCompras
            ? new[]
            {
                // Servicio 5.34 oficial Manual RCE v28
                $"{BaseSireUrl}/rce/propuesta/web/propuesta/{periodo}/exportacioncomprobantepropuesta?codTipoArchivo=0&codOrigenEnvio=2",
                $"{BaseSireUrl}/rce/propuesta/web/propuesta/{periodo}/exportapropuesta?codTipoArchivo=0&codOrigenEnvio=2",
                $"{BaseSireUrl}/rce/propuesta/web/propuesta/{periodo}/exportapropuesta?codTipoArchivo=0"
            }
            : new[]
            {
                $"{BaseSireUrl}/rvie/propuesta/web/propuesta/{periodo}/exportapropuesta?codTipoArchivo=0&codOrigenEnvio=2",
                $"{BaseSireUrl}/rvie/propuesta/web/propuesta/{periodo}/exportapropuesta?codTipoArchivo=0"
            };

        var currentToken = token;
        string? lastError = null;

        for (var i = 0; i < urls.Length; i++)
        {
            var url = urls[i];
            using var res = await SendAuthorizedGetAsync(url, currentToken, ct);

            // Si el token expiró (401), invalidar caché en Redis y renovar 1 vez
            if (res.StatusCode == HttpStatusCode.Unauthorized && i == 0)
            {
                await _oauth.InvalidateOAuthTokenAsync(tenantId, SunatOAuthClient.SireScopeKey, ruc, ct);
                currentToken = await _oauth.GetSireAccessTokenAsync(
                    tenantId, ruc, usuarioSol, claveSol, sireClientId, sireClientSecret, forceRefresh: true, ct);

                using var retryRes = await SendAuthorizedGetAsync(url, currentToken, ct);
                var retryParsed = await ParseTicketResponseAsync(retryRes, ct);
                if (retryParsed.Handled)
                    return (retryParsed.Ticket, retryParsed.Empty);
                lastError = retryParsed.Error;
                continue;
            }

            var parsed = await ParseTicketResponseAsync(res, ct);
            if (parsed.Handled)
                return (parsed.Ticket, parsed.Empty);

            lastError = parsed.Error;
        }

        throw new InvalidOperationException(lastError ?? "SUNAT no permitió generar el ticket de propuesta SIRE para este periodo.");
    }

    private static async Task<(bool Handled, string? Ticket, bool Empty, string? Error)> ParseTicketResponseAsync(
        HttpResponseMessage res, CancellationToken ct)
    {
        if (res.StatusCode == HttpStatusCode.NoContent)
            return (true, null, true, null);

        var body = await res.Content.ReadAsStringAsync(ct);

        if (res.IsSuccessStatusCode)
        {
            if (string.IsNullOrWhiteSpace(body))
                return (true, null, true, null);

            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("numTicket", out var tProp) && !string.IsNullOrWhiteSpace(tProp.GetString()))
                return (true, tProp.GetString(), false, null);

            return (true, null, true, null);
        }

        // Códigos oficiales 422 de SUNAT v28 cuando no existen comprobantes en el periodo: 1518 y 1070
        var lower = body.ToLowerInvariant();
        if (lower.Contains("\"1518\"") || lower.Contains("\"1070\"") ||
            lower.Contains("no existe") || lower.Contains("sin registro") ||
            lower.Contains("no se encontr") || lower.Contains("no se ha encontrado"))
            return (true, null, true, null);

        var msg = ExtractSunatApiMessage(body) ?? $"SUNAT devolvió HTTP {(int)res.StatusCode} al consultar la propuesta SIRE.";
        return (false, null, false, msg);
    }

    private sealed record TicketStatusInfo(
        string? CodEstadoProceso,
        string? DesEstadoProceso,
        string? CodProceso,
        string? NomArchivoReporte,
        string? CodTipoArchivoReporte);

    private async Task<TicketStatusInfo?> QueryTicketStatusAsync(
        string token, string periodo, string ticket, string codLibro, CancellationToken ct)
    {
        var url = $"{BaseSireUrl}/rvierce/gestionprocesosmasivos/web/masivo/consultaestadotickets" +
                  $"?perIni={Uri.EscapeDataString(periodo)}&perFin={Uri.EscapeDataString(periodo)}" +
                  $"&page=1&perPage=20&numTicket={Uri.EscapeDataString(ticket)}" +
                  $"&codLibro={Uri.EscapeDataString(codLibro)}&codOrigenEnvio=2";

        using var res = await SendAuthorizedGetAsync(url, token, ct);
        if (!res.IsSuccessStatusCode)
            return null;

        var body = await res.Content.ReadAsStringAsync(ct);
        if (string.IsNullOrWhiteSpace(body))
            return null;

        using var doc = JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("registros", out var registros) || registros.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var reg in registros.EnumerateArray())
        {
            var regTicket = reg.TryGetProperty("numTicket", out var nt) ? nt.GetString() : null;
            if (!string.Equals(regTicket, ticket, StringComparison.OrdinalIgnoreCase) && registros.GetArrayLength() > 1)
                continue;

            var codEstado = reg.TryGetProperty("codEstadoProceso", out var ce) ? ce.GetString() : null;
            var desEstado = reg.TryGetProperty("desEstadoProceso", out var de) ? de.GetString() : null;
            var codProceso = reg.TryGetProperty("codProceso", out var cp) ? cp.GetString() : null;

            string? nomArchivo = null;
            string? codTipoArchivo = null;

            if (reg.TryGetProperty("archivoReporte", out var archivos) && archivos.ValueKind == JsonValueKind.Array)
            {
                foreach (var arch in archivos.EnumerateArray())
                {
                    nomArchivo ??= arch.TryGetProperty("nomArchivoReporte", out var na) ? na.GetString() : null;
                    codTipoArchivo ??= arch.TryGetProperty("codTipoArchivoReporte", out var cta) && cta.ValueKind == JsonValueKind.String
                        ? cta.GetString()
                        : (arch.TryGetProperty("codTipoAchivoReporte", out var ctaTypo) && ctaTypo.ValueKind == JsonValueKind.String
                            ? ctaTypo.GetString()
                            : null);
                }
            }

            return new TicketStatusInfo(codEstado, desEstado, codProceso, nomArchivo, codTipoArchivo);
        }

        return null;
    }

    private async Task<byte[]> DownloadReportZipAsync(
        string token,
        string nomArchivoReporte,
        string? codTipoArchivoReporte,
        string periodo,
        string codProceso,
        string numTicket,
        string codLibro,
        CancellationToken ct)
    {
        // Nota oficial Manual SUNAT v28 pág. 86:
        // "Si el campo codTipoAchivoReporte que devuelve el API 5.31 es null, colocar el mismo valor (null)"
        var tipoParam = string.IsNullOrWhiteSpace(codTipoArchivoReporte) ? "null" : codTipoArchivoReporte.Trim();

        var urls = new List<string>
        {
            $"{BaseSireUrl}/rvierce/gestionprocesosmasivos/web/masivo/archivoreporte" +
            $"?nomArchivoReporte={Uri.EscapeDataString(nomArchivoReporte)}" +
            $"&codTipoArchivoReporte={Uri.EscapeDataString(tipoParam)}" +
            $"&perTributario={Uri.EscapeDataString(periodo)}" +
            $"&codProceso={Uri.EscapeDataString(codProceso)}" +
            $"&numTicket={Uri.EscapeDataString(numTicket)}" +
            $"&codLibro={Uri.EscapeDataString(codLibro)}"
        };

        if (tipoParam == "null")
        {
            urls.Add(
                $"{BaseSireUrl}/rvierce/gestionprocesosmasivos/web/masivo/archivoreporte" +
                $"?nomArchivoReporte={Uri.EscapeDataString(nomArchivoReporte)}" +
                $"&codTipoArchivoReporte=01" +
                $"&perTributario={Uri.EscapeDataString(periodo)}" +
                $"&codProceso={Uri.EscapeDataString(codProceso)}" +
                $"&numTicket={Uri.EscapeDataString(numTicket)}" +
                $"&codLibro={Uri.EscapeDataString(codLibro)}");
        }

        string? lastErr = null;
        foreach (var url in urls)
        {
            using var res = await SendAuthorizedGetAsync(url, token, ct);
            if (res.IsSuccessStatusCode)
            {
                return await res.Content.ReadAsByteArrayAsync(ct);
            }
            var err = await res.Content.ReadAsStringAsync(ct);
            lastErr = ExtractSunatApiMessage(err) ?? $"HTTP {(int)res.StatusCode}";
        }

        throw new InvalidOperationException($"No se pudo descargar el archivo ZIP de la propuesta SIRE ({lastErr}).");
    }

    private Task<HttpResponseMessage> SendAuthorizedGetAsync(string url, string token, CancellationToken ct)
    {
        var http = _httpFactory.CreateClient("SunatOfficial");
        return _retryPipeline.ExecuteAsync(async innerCt =>
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            return await http.SendAsync(req, innerCt);
        }, ct).AsTask();
    }

    private static string? ExtractSunatApiMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("errors", out var errs) && errs.ValueKind == JsonValueKind.Array && errs.GetArrayLength() > 0)
            {
                var first = errs[0];
                if (first.TryGetProperty("msg", out var m) && !string.IsNullOrWhiteSpace(m.GetString()))
                    return m.GetString();
            }
            if (doc.RootElement.TryGetProperty("msg", out var msg) && !string.IsNullOrWhiteSpace(msg.GetString()))
                return msg.GetString();
            if (doc.RootElement.TryGetProperty("message", out var message) && !string.IsNullOrWhiteSpace(message.GetString()))
                return message.GetString();
        }
        catch { /* ignore */ }
        return null;
    }
}
