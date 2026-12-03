using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Polly;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Contracts.Comprobantes;

namespace RiqsiySunat.Infrastructure.Sunat.Official;

/// <summary>
/// Cliente oficial de Consulta Integrada de Validez de Comprobantes de Pago (api.sunat.gob.pe).
/// Ejecuta lotes concurrentes acotados con Polly (retries exponenciales) y renovación automática ante 401.
/// </summary>
public class ValidacionCpeApiClient : IValidacionCpeApiClient
{
    private const int MaxConcurrency = 4;
    private readonly IHttpClientFactory _httpFactory;
    private readonly ISunatOAuthClient _oauth;
    private readonly ILogger<ValidacionCpeApiClient> _logger;
    private readonly ResiliencePipeline<HttpResponseMessage> _retryPipeline;

    public ValidacionCpeApiClient(
        IHttpClientFactory httpFactory,
        ISunatOAuthClient oauth,
        ILogger<ValidacionCpeApiClient> logger)
    {
        _httpFactory = httpFactory;
        _oauth = oauth;
        _logger = logger;

        _retryPipeline = new ResiliencePipelineBuilder<HttpResponseMessage>()
            .AddRetry(new Polly.Retry.RetryStrategyOptions<HttpResponseMessage>
            {
                MaxRetryAttempts = 3,
                Delay = TimeSpan.FromMilliseconds(800),
                BackoffType = DelayBackoffType.Exponential,
                ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                    .Handle<HttpRequestException>()
                    .Handle<TaskCanceledException>()
                    .HandleResult(r => r.StatusCode is HttpStatusCode.TooManyRequests
                        or HttpStatusCode.InternalServerError
                        or HttpStatusCode.BadGateway
                        or HttpStatusCode.ServiceUnavailable
                        or HttpStatusCode.GatewayTimeout)
            })
            .Build();
    }

    public async Task<IReadOnlyList<ValidacionCpeResultadoItemDto>> ValidarLoteAsync(
        Guid tenantId,
        string rucConsulta,
        string cpeClientId,
        string cpeClientSecret,
        IReadOnlyList<ValidarCpeItemInput> items,
        Func<int, string, Task>? onProgress = null,
        CancellationToken ct = default)
    {
        if (items.Count == 0)
            return [];

        if (onProgress is not null)
            await onProgress(8, "Autenticando con la API oficial de Validación CPE de SUNAT...");

        var token = await _oauth.GetCpeAccessTokenAsync(tenantId, rucConsulta, cpeClientId, cpeClientSecret, forceRefresh: false, ct);
        var tokenLock = new SemaphoreSlim(1, 1);

        var results = new ValidacionCpeResultadoItemDto[items.Count];
        var semaphore = new SemaphoreSlim(MaxConcurrency);
        var completed = 0;

        var tasks = items.Select(async (item, index) =>
        {
            await semaphore.WaitAsync(ct);
            try
            {
                var currentToken = token;
                var (res, unauthorized) = await ValidateSingleAsync(rucConsulta, currentToken, item, ct);

                if (unauthorized)
                {
                    await tokenLock.WaitAsync(ct);
                    try
                    {
                        if (token == currentToken)
                        {
                            await _oauth.InvalidateOAuthTokenAsync(tenantId, SunatOAuthClient.CpeScopeKey, rucConsulta, ct);
                            token = await _oauth.GetCpeAccessTokenAsync(tenantId, rucConsulta, cpeClientId, cpeClientSecret, forceRefresh: true, ct);
                        }
                        currentToken = token;
                    }
                    finally
                    {
                        tokenLock.Release();
                    }

                    (res, _) = await ValidateSingleAsync(rucConsulta, currentToken, item, ct);
                }

                results[index] = res;

                var done = Interlocked.Increment(ref completed);
                if (onProgress is not null && (done == items.Count || done % Math.Max(1, items.Count / 15) == 0))
                {
                    var pct = Math.Min(95, 10 + (int)Math.Round(done * 85.0 / items.Count));
                    await onProgress(pct, $"Validando comprobantes en SUNAT ({done} de {items.Count})...");
                }

                if (items.Count > 1)
                {
                    await Task.Delay(120, ct);
                }
            }
            finally
            {
                semaphore.Release();
            }
        }).ToArray();

        await Task.WhenAll(tasks);
        return results;
    }

    private async Task<(ValidacionCpeResultadoItemDto Result, bool Unauthorized)> ValidateSingleAsync(
        string rucConsulta,
        string token,
        ValidarCpeItemInput item,
        CancellationToken ct)
    {
        var url = $"https://api.sunat.gob.pe/v1/contribuyente/contribuyentes/{rucConsulta.Trim()}/validarcomprobante";
        var formattedDate = NormalizeDateToDdMmYyyy(item.FechaEmision);
        var cleanNumero = NormalizeNumero(item.Numero);

        var payloadObj = new Dictionary<string, object?>
        {
            ["numRuc"] = item.RucEmisor.Trim(),
            ["codComp"] = item.TipoCpe.Trim().PadLeft(2, '0'),
            ["numeroSerie"] = item.Serie.Trim().ToUpperInvariant(),
            ["numero"] = cleanNumero,
            ["fechaEmision"] = formattedDate
        };

        if (item.Monto.HasValue)
        {
            payloadObj["monto"] = item.Monto.Value.ToString("0.00", CultureInfo.InvariantCulture);
        }

        var jsonBody = JsonSerializer.Serialize(payloadObj);
        var http = _httpFactory.CreateClient("SunatOfficial");

        try
        {
            using var res = await _retryPipeline.ExecuteAsync(async innerCt =>
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
                };
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                return await http.SendAsync(req, innerCt);
            }, ct);

            if (res.StatusCode == HttpStatusCode.Unauthorized)
            {
                return (BuildErrorItem(item, formattedDate, "Sesión OAuth expirada"), true);
            }

            var body = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode)
            {
                _logger.LogWarning("Validación CPE HTTP {Status} para {Ruc}-{Serie}-{Num}: {Body}",
                    (int)res.StatusCode, item.RucEmisor, item.Serie, cleanNumero, body.Length > 200 ? body[..200] : body);
                return (BuildErrorItem(item, formattedDate, ExtractErrorText(body) ?? "SUNAT no pudo procesar este comprobante."), false);
            }

            using var doc = JsonDocument.Parse(body);
            var success = doc.RootElement.TryGetProperty("success", out var sProp) && sProp.ValueKind == JsonValueKind.True;

            if (!success || !doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
            {
                var msg = doc.RootElement.TryGetProperty("message", out var mp) ? mp.GetString() : "Sin datos de validación";
                return (BuildErrorItem(item, formattedDate, msg ?? "Sin respuesta válida de SUNAT"), false);
            }

            var estadoCp = ReadStringOrNumber(data, "estadoCp") ?? "0";
            var estadoRuc = ReadStringOrNumber(data, "estadoRuc");
            var condDomi = ReadStringOrNumber(data, "condDomiRuc");

            string? obs = null;
            if (data.TryGetProperty("observaciones", out var obsArr) && obsArr.ValueKind == JsonValueKind.Array)
            {
                var obsList = obsArr.EnumerateArray()
                    .Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() : x.GetRawText())
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .ToList();
                if (obsList.Count > 0)
                    obs = string.Join(" | ", obsList);
            }

            return (new ValidacionCpeResultadoItemDto(
                RucEmisor: item.RucEmisor.Trim(),
                RazonSocialEmisor: item.RazonSocialEmisor,
                TipoCpe: item.TipoCpe.Trim().PadLeft(2, '0'),
                Serie: item.Serie.Trim().ToUpperInvariant(),
                Numero: cleanNumero,
                FechaEmision: formattedDate,
                Monto: item.Monto,
                ExitoConsulta: true,
                EstadoCpCodigo: estadoCp,
                EstadoCpDescripcion: MapEstadoCp(estadoCp),
                EstadoRucCodigo: estadoRuc,
                EstadoRucDescripcion: MapEstadoRuc(estadoRuc),
                CondicionDomicilioCodigo: condDomi,
                CondicionDomicilioDescripcion: MapCondicionDomicilio(condDomi),
                Observaciones: obs,
                SireComprobanteId: item.SireComprobanteId), false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Excepción validando CPE {Ruc}-{Serie}-{Num}", item.RucEmisor, item.Serie, cleanNumero);
            return (BuildErrorItem(item, formattedDate, "Error de comunicación temporal con SUNAT."), false);
        }
    }

    private static ValidacionCpeResultadoItemDto BuildErrorItem(ValidarCpeItemInput item, string fecha, string obs) =>
        new(
            item.RucEmisor.Trim(),
            item.RazonSocialEmisor,
            item.TipoCpe.Trim().PadLeft(2, '0'),
            item.Serie.Trim().ToUpperInvariant(),
            NormalizeNumero(item.Numero),
            fecha,
            item.Monto,
            ExitoConsulta: false,
            EstadoCpCodigo: "ERR",
            EstadoCpDescripcion: "Error de consulta",
            EstadoRucCodigo: null,
            EstadoRucDescripcion: null,
            CondicionDomicilioCodigo: null,
            CondicionDomicilioDescripcion: null,
            Observaciones: obs,
            SireComprobanteId: item.SireComprobanteId);

    public static string NormalizeDateToDdMmYyyy(string raw)
    {
        var clean = raw.Trim();
        string[] formats = ["dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "yyyy/MM/dd", "dd-MM-yyyy"];
        if (DateOnly.TryParseExact(clean, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            return d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        if (DateOnly.TryParse(clean, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fb))
            return fb.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        return clean;
    }

    public static string NormalizeNumero(string numero)
    {
        var trimmed = numero.Trim().TrimStart('0');
        return string.IsNullOrEmpty(trimmed) ? "0" : trimmed;
    }

    public static string MapEstadoCp(string? code) => code switch
    {
        "0" => "No existe",
        "1" => "Aceptado",
        "2" => "Anulado",
        "3" => "Autorizado",
        "4" => "No autorizado",
        _ => string.IsNullOrWhiteSpace(code) ? "Desconocido" : $"Código {code}"
    };

    public static string? MapEstadoRuc(string? code) => code switch
    {
        null or "" => null,
        "00" => "Activo",
        "01" => "Baja provisional",
        "02" => "Baja prov. por oficio",
        "03" => "Suspensión temporal",
        "10" => "Baja definitiva",
        "11" => "Baja de oficio",
        "22" => "Inhabilitado",
        _ => $"Estado {code}"
    };

    public static string? MapCondicionDomicilio(string? code) => code switch
    {
        null or "" => null,
        "00" => "Habido",
        "09" => "Pendiente",
        "11" => "Por verificar",
        "12" => "No habido",
        "20" => "No hallado",
        _ => $"Condición {code}"
    };

    private static string? ReadStringOrNumber(JsonElement obj, string propName)
    {
        if (!obj.TryGetProperty(propName, out var prop)) return null;
        return prop.ValueKind switch
        {
            JsonValueKind.String => prop.GetString(),
            JsonValueKind.Number => prop.GetRawText(),
            _ => null
        };
    }

    private static string? ExtractErrorText(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("message", out var m)) return m.GetString();
            if (doc.RootElement.TryGetProperty("msg", out var m2)) return m2.GetString();
        }
        catch { /* ignore */ }
        return null;
    }
}
