using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RiqsiySunat.Application.Buzon;

public static class BuzonMensajeClassifier
{
    private static readonly Regex DocCodeRegex = new(
        @"(?:(?:R\.?I\.?|R\.?M\.?|R\.?C\.?|R\.?D\.?|O\.?P\.?|CARTA(?:\s+INDUCTIVA)?|ESQUELA(?:\s+DE\s+CITACI[OÓ]N)?|CITACI[OÓ]N|REQUERIMIENTO|RESOLUCI[OÓ]N)\s*(?:N[°º\.]*\s*)?[0-9][0-9A-Z\-/]{3,29}|N[°º]\s*[0-9][0-9A-Z\-/]{3,29})",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static (string Categoria, bool Urgente, string? CodigoDocumento) Classify(
        string? asunto,
        string? codigoDocumentoOriginal = null)
    {
        var raw = (asunto ?? string.Empty).Trim();
        var norm = Normalize(raw);

        var codigo = !string.IsNullOrWhiteSpace(codigoDocumentoOriginal)
            ? codigoDocumentoOriginal.Trim()
            : ExtractCodigoDocumento(raw);

        if (ContainsAny(norm, "citacion", "comparecencia", "esquela", "carta inductiva", "requerimiento"))
            return ("Citaciones", true, codigo);

        if (ContainsAny(norm, "resolucion", "orden de pago", "coactiva", "embargo", "multa", "sancion", "valor", "cierre temporal", "deuda tributaria", "ejecucion coactiva"))
            return ("Resoluciones", true, codigo);

        if (ContainsAny(norm, "fiscalizacion", "auditoria", "verificacion", "inconsistencia", "omision", "observacion", "subsanar", "infraccion", "rectificatoria"))
            return ("Fiscalización", true, codigo);

        if (ContainsAny(norm, "informativo", "recordatorio", "campana", "comunicado", "constancia", "actualizacion", "encuesta", "invitacion"))
            return ("Informativo", false, codigo);

        return ("Notificaciones", false, codigo);
    }

    public static string? ExtractCodigoDocumento(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var match = DocCodeRegex.Match(text);
        return match.Success ? match.Value.Trim() : null;
    }

    public static DateTime ParseSunatDateToUtc(string? rawDate)
    {
        if (string.IsNullOrWhiteSpace(rawDate))
            return DateTime.UtcNow;

        var trimmed = rawDate.Trim();

        // Unix timestamp en milisegundos o segundos
        if (long.TryParse(trimmed, out var epoch))
        {
            if (epoch > 1_000_000_000_000)
                return DateTimeOffset.FromUnixTimeMilliseconds(epoch).UtcDateTime;
            if (epoch > 1_000_000_000)
                return DateTimeOffset.FromUnixTimeSeconds(epoch).UtcDateTime;
        }

        string[] peruFormats =
        [
            "dd/MM/yyyy HH:mm:ss",
            "dd/MM/yyyy HH:mm",
            "dd/MM/yyyy",
            "dd-MM-yyyy HH:mm:ss",
            "dd-MM-yyyy",
            "yyyy-MM-dd HH:mm:ss",
            "yyyy-MM-ddTHH:mm:ss",
            "yyyy-MM-dd"
        ];

        if (DateTime.TryParseExact(trimmed, peruFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var localPeru))
        {
            // SUNAT devuelve fechas en hora Perú (UTC-5)
            return DateTime.SpecifyKind(localPeru.AddHours(5), DateTimeKind.Utc);
        }

        if (DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto))
        {
            return dto.UtcDateTime;
        }

        return DateTime.UtcNow;
    }

    private static bool ContainsAny(string text, params string[] keywords)
        => keywords.Any(k => text.Contains(k, StringComparison.Ordinal));

    private static string Normalize(string input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        var decomposed = input.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(char.ToLowerInvariant(ch));
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
