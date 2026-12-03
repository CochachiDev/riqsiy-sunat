using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Infrastructure.Sunat.Official;

/// <summary>
/// Parser determinista para los archivos .zip / .txt delimitados por pipe (|)
/// que entrega la API oficial SIRE de SUNAT (RCE Compras Anexo 8 y RVIE Ventas Anexo 2).
/// </summary>
public static class SireTxtParser
{
    private static readonly string[] DateFormats = ["dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd"];

    public static IReadOnlyList<ParsedSireRow> ParseZip(byte[] zipBytes, TipoRegistroSire tipoRegistro)
    {
        if (zipBytes.Length == 0)
            return [];

        using var ms = new MemoryStream(zipBytes);
        using var archive = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: false);

        var txtEntry = archive.Entries
            .FirstOrDefault(e => e.Name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            ?? archive.Entries.FirstOrDefault(e => e.Length > 0);

        if (txtEntry is null)
            return [];

        using var entryStream = txtEntry.Open();
        using var copy = new MemoryStream();
        entryStream.CopyTo(copy);
        var rawBytes = copy.ToArray();

        // SUNAT entrega generalmente UTF-8 o ISO-8859-1; decodificar limpiamente
        var content = DecodeTextSafe(rawBytes);
        return ParsePipeText(content, tipoRegistro);
    }

    public static IReadOnlyList<ParsedSireRow> ParsePipeText(string content, TipoRegistroSire tipoRegistro)
    {
        if (string.IsNullOrWhiteSpace(content))
            return [];

        var lines = content
            .Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .ToList();

        if (lines.Count == 0)
            return [];

        string[]? headers = null;
        var startIndex = 0;

        // Detectar cabecera oficial (ej. "Ruc|Razon Social|Periodo|CAR SUNAT|...")
        var firstCols = lines[0].Split('|');
        if (firstCols.Length >= 5 && !IsNumericRuc(firstCols[0]))
        {
            headers = firstCols.Select(h => h.Trim()).ToArray();
            startIndex = 1;
        }

        var rows = new List<ParsedSireRow>(Math.Max(0, lines.Count - startIndex));

        for (var i = startIndex; i < lines.Count; i++)
        {
            var cols = lines[i].Split('|');
            if (cols.Length < 12)
                continue;

            var row = tipoRegistro == TipoRegistroSire.RceCompras
                ? ParseRceRow(cols, headers)
                : ParseRvieRow(cols, headers);

            if (row is not null)
                rows.Add(row);
        }

        return rows;
    }

    private static ParsedSireRow? ParseRceRow(string[] cols, string[]? headers)
    {
        // RCE (Anexo 8):
        // 0:RUC | 1:RazonSocial | 2:Periodo | 3:CAR | 4:FecEmision | 5:FecVcto | 6:TipoCP
        // 7:Serie | 8:Anio | 9:NroCP | 10:NroFinal | 11:TipoDocProv | 12:NroDocProv | 13:RazonSocialProv
        // 14:BI_DG | 15:IGV_DG | 16:BI_DGNG | 17:IGV_DGNG | 18:BI_DNG | 19:IGV_DNG | 20:ValorAdqNG
        // 21:ISC | 22:ICBPER | 23:OtrosTrib | 24:TotalCP | 25:Moneda | 26:TipoCambio
        var tipoCpe = GetCol(cols, 6);
        var serie = GetCol(cols, 7);
        var numero = GetCol(cols, 9);
        if (string.IsNullOrWhiteSpace(tipoCpe) && string.IsNullOrWhiteSpace(numero))
            return null;

        var baseImp = GetDecimal(cols, 14) + GetDecimal(cols, 16) + GetDecimal(cols, 18) + GetDecimal(cols, 20);
        var igv = GetDecimal(cols, 15) + GetDecimal(cols, 17) + GetDecimal(cols, 19);
        var total = GetDecimal(cols, 24);
        var moneda = GetCol(cols, 25);
        if (string.IsNullOrWhiteSpace(moneda)) moneda = "PEN";

        return new ParsedSireRow(
            CarSunat: NullIfEmpty(GetCol(cols, 3)),
            RucEmisor: GetCol(cols, 12),
            RazonSocialEmisor: Truncate(GetCol(cols, 13), 250),
            TipoCpe: Truncate(tipoCpe, 4),
            Serie: Truncate(serie, 15),
            Numero: Truncate(numero, 20),
            FechaEmision: ParseDate(GetCol(cols, 4)),
            FechaVencimiento: ParseDate(GetCol(cols, 5)),
            Moneda: Truncate(moneda.ToUpperInvariant(), 5),
            TipoCambio: ParseNullableDecimal(GetCol(cols, 26)),
            BaseImponible: baseImp,
            Igv: igv,
            ImporteTotal: total,
            MetadataJson: BuildMetadataJson(cols, headers));
    }

    private static ParsedSireRow? ParseRvieRow(string[] cols, string[]? headers)
    {
        // RVIE (Anexo 2):
        // 0:RUC | 1:RazonSocial | 2:Periodo | 3:CAR | 4:FecEmision | 5:FecVcto | 6:TipoCP
        // 7:Serie | 8:NroCP | 9:NroFinal | 10:TipoDocCli | 11:NroDocCli | 12:RazonSocialCli
        // 13:ValFactExp | 14:BI_Grav | 15:DsctoBI | 16:IGV | 17:DsctoIGV | 18:Exonerado | 19:Inafecto
        // 20:ISC | 21:BI_IVAP | 22:IVAP | 23:ICBPER | 24:OtrosTrib | 25:TotalCP | 26:Moneda | 27:TipoCambio
        var tipoCpe = GetCol(cols, 6);
        var serie = GetCol(cols, 7);
        var numero = GetCol(cols, 8);
        if (string.IsNullOrWhiteSpace(tipoCpe) && string.IsNullOrWhiteSpace(numero))
            return null;

        var baseImp = GetDecimal(cols, 13) + GetDecimal(cols, 14) + GetDecimal(cols, 15)
            + GetDecimal(cols, 18) + GetDecimal(cols, 19) + GetDecimal(cols, 21);
        var igv = GetDecimal(cols, 16) + GetDecimal(cols, 17) + GetDecimal(cols, 22);
        var total = GetDecimal(cols, 25);
        var moneda = GetCol(cols, 26);
        if (string.IsNullOrWhiteSpace(moneda)) moneda = "PEN";

        return new ParsedSireRow(
            CarSunat: NullIfEmpty(GetCol(cols, 3)),
            RucEmisor: GetCol(cols, 11),
            RazonSocialEmisor: Truncate(GetCol(cols, 12), 250),
            TipoCpe: Truncate(tipoCpe, 4),
            Serie: Truncate(serie, 15),
            Numero: Truncate(numero, 20),
            FechaEmision: ParseDate(GetCol(cols, 4)),
            FechaVencimiento: ParseDate(GetCol(cols, 5)),
            Moneda: Truncate(moneda.ToUpperInvariant(), 5),
            TipoCambio: ParseNullableDecimal(GetCol(cols, 27)),
            BaseImponible: baseImp,
            Igv: igv,
            ImporteTotal: total,
            MetadataJson: BuildMetadataJson(cols, headers));
    }

    private static string BuildMetadataJson(string[] cols, string[]? headers)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < cols.Length; i++)
        {
            var val = cols[i].Trim();
            if (string.IsNullOrEmpty(val)) continue;
            var key = headers is not null && i < headers.Length && !string.IsNullOrWhiteSpace(headers[i])
                ? headers[i]
                : $"col_{i}";
            dict.TryAdd(key, val);
        }
        return JsonSerializer.Serialize(dict);
    }

    private static string DecodeTextSafe(byte[] bytes)
    {
        try
        {
            var utf8Strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
            return utf8Strict.GetString(bytes);
        }
        catch
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }

    private static bool IsNumericRuc(string val)
    {
        var trimmed = val.Trim();
        return trimmed.Length >= 8 && trimmed.All(char.IsDigit);
    }

    private static string GetCol(string[] cols, int index)
        => index < cols.Length ? cols[index].Trim() : string.Empty;

    private static decimal GetDecimal(string[] cols, int index)
        => ParseNullableDecimal(GetCol(cols, index)) ?? 0m;

    private static decimal? ParseNullableDecimal(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var clean = raw.Trim().Replace(",", "");
        return decimal.TryParse(clean, NumberStyles.Any, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    private static DateOnly? ParseDate(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (DateOnly.TryParseExact(raw.Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            return d;
        return DateOnly.TryParse(raw.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var fallback) ? fallback : null;
    }

    private static string? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s;
    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
