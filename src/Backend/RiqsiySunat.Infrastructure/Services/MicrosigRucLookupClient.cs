using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Contracts.Empresas;

namespace RiqsiySunat.Infrastructure.Services;

/// <summary>
/// Cliente HTTP liviano para autocompletar la Razón Social al registrar una empresa mediante RUC.
/// Consume el servicio configurado en Sunat:RucLookupUrl (por defecto https://apisunat.microsig.com/api/ConsultaRuc3?vRuc={ruc}).
/// </summary>
public class MicrosigRucLookupClient : IRucLookupClient
{
    private const string DefaultUrlTemplate = "https://apisunat.microsig.com/api/ConsultaRuc3?vRuc={ruc}";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly string _urlTemplate;
    private readonly ILogger<MicrosigRucLookupClient> _logger;

    public MicrosigRucLookupClient(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<MicrosigRucLookupClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _urlTemplate = configuration["Sunat:RucLookupUrl"] ?? DefaultUrlTemplate;
        _logger = logger;
    }

    public async Task<(RucLookupDto? Data, string? Error)> LookupAsync(string ruc, CancellationToken ct = default)
    {
        var clean = (ruc ?? string.Empty).Trim();
        if (clean.Length != 11 || !clean.All(char.IsDigit))
            return (null, "Ingresa un RUC válido de 11 dígitos.");

        try
        {
            var url = _urlTemplate.Replace("{ruc}", Uri.EscapeDataString(clean), StringComparison.OrdinalIgnoreCase);
            var client = _httpClientFactory.CreateClient("SunatOfficial");
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(8));

            using var res = await client.GetAsync(url, cts.Token);
            if (!res.IsSuccessStatusCode)
            {
                _logger.LogWarning("Servicio de consulta RUC devolvió HTTP {Status} para RUC={Ruc}", (int)res.StatusCode, clean);
                return (null, "No pudimos consultar la razón social en este momento. Puedes ingresarla manualmente.");
            }

            var body = await res.Content.ReadAsStringAsync(cts.Token);
            var parsed = ParseMicrosigResponse(body, clean);
            if (parsed is null)
                return (null, "No se encontró razón social para ese RUC. Puedes ingresarla manualmente.");

            return (parsed, null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning("Timeout (8s) consultando razón social para RUC={Ruc}", clean);
            return (null, "La consulta tardó demasiado. Puedes ingresar la razón social manualmente.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Error consultando razón social para RUC={Ruc}", clean);
            return (null, "No pudimos consultar la razón social en este momento. Puedes ingresarla manualmente.");
        }
    }

    public static RucLookupDto? ParseMicrosigResponse(string json, string fallbackRuc)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            if (root.TryGetProperty("success", out var successProp) && successProp.ValueKind == JsonValueKind.False)
                return null;

            var razon = ReadStr(root, "nombre_o_razon_social", "razonSocial", "razon_social", "nombre");
            if (string.IsNullOrWhiteSpace(razon)) return null;

            var ruc = ReadStr(root, "ruc", "numeroDocumento") ?? fallbackRuc;
            var estado = ReadStr(root, "contribuyente_estado", "estado");
            var condicion = ReadStr(root, "contribuyente_condicion", "condicion");
            var tipo = ReadStr(root, "contribuyente_tipo", "tipo");

            return new RucLookupDto(ruc, razon, estado, condicion, tipo);
        }
        catch
        {
            return null;
        }
    }

    private static string? ReadStr(JsonElement obj, params string[] names)
    {
        foreach (var name in names)
        {
            if (obj.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String)
            {
                var val = prop.GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(val) && val != "-")
                    return val;
            }
        }
        return null;
    }
}
