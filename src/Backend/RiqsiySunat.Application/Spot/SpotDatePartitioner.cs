using RiqsiySunat.Contracts.Spot;

namespace RiqsiySunat.Application.Spot;

public static class SpotDatePartitioner
{
    public const int MaxRangeDays = 731; // Hasta 2 años por consulta

    /// <summary>
    /// Divide un rango de fechas en ventanas mensuales calendario (formato exigido por SUNAT SPOT).
    /// Ejemplo: 2026-01-15 .. 2026-03-10 => [2026-01-15..2026-01-31], [2026-02-01..2026-02-28], [2026-03-01..2026-03-10].
    /// </summary>
    public static IReadOnlyList<(DateOnly Inicio, DateOnly Fin)> PartitionByCalendarMonth(DateOnly inicio, DateOnly fin)
    {
        if (fin < inicio)
            throw new ArgumentException("La fecha fin no puede ser menor a la fecha inicio.");

        var windows = new List<(DateOnly Inicio, DateOnly Fin)>();
        var cursor = inicio;

        while (cursor <= fin)
        {
            var lastDayOfMonth = new DateOnly(cursor.Year, cursor.Month, DateTime.DaysInMonth(cursor.Year, cursor.Month));
            var windowEnd = lastDayOfMonth < fin ? lastDayOfMonth : fin;
            windows.Add((cursor, windowEnd));
            cursor = windowEnd.AddDays(1);
        }

        return windows;
    }

    /// <summary>
    /// Consolida y deduplica registros SPOT provenientes de múltiples ventanas mensuales.
    /// </summary>
    public static IReadOnlyList<SpotRegistroDto> ConsolidateAndDeduplicate(IEnumerable<SpotRegistroDto> registros)
    {
        return registros
            .GroupBy(r => BuildStableKey(r), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderByDescending(r => r.FechaOperacion)
            .ThenByDescending(r => r.NumeroConstancia)
            .ToList();
    }

    public static string BuildStableKey(SpotRegistroDto r)
    {
        if (!string.IsNullOrWhiteSpace(r.ClaveUnica))
            return r.ClaveUnica.Trim();

        if (!string.IsNullOrWhiteSpace(r.NumeroConstancia))
            return $"{r.TipoSpot}|{r.NumeroConstancia.Trim()}|{r.SerieNumero?.Trim()}";

        return $"{r.TipoSpot}|{r.FechaOperacion}|{r.RucContraparte}|{r.SerieNumero}|{r.MontoSpot:F2}";
    }
}
