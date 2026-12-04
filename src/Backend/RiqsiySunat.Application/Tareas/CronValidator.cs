using System.Text.RegularExpressions;

namespace RiqsiySunat.Application.Tareas;

public static class CronValidator
{
    private static readonly Regex FieldRegex = new(
        @"^(\*|\*/[1-9]\d*|[0-9]+(-[0-9]+)?(/[1-9]\d*)?(,[0-9]+(-[0-9]+)?(/[1-9]\d*)?)*)$",
        RegexOptions.Compiled);

    /// <summary>
    /// Valida una expresión Cron estándar de 5 campos (minuto hora diaMes mes diaSemana).
    /// </summary>
    public static bool IsValidFiveFieldCron(string? cronExpression)
    {
        if (string.IsNullOrWhiteSpace(cronExpression))
            return false;

        var parts = cronExpression.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 5)
            return false;

        var limits = new (int Min, int Max)[]
        {
            (0, 59), // minuto
            (0, 23), // hora
            (1, 31), // día del mes
            (1, 12), // mes
            (0, 7)   // día de la semana (0 o 7 = domingo)
        };

        for (var i = 0; i < 5; i++)
        {
            var field = parts[i];
            if (!FieldRegex.IsMatch(field))
                return false;

            if (!ValidateRangeBounds(field, limits[i].Min, limits[i].Max))
                return false;
        }

        return true;
    }

    private static bool ValidateRangeBounds(string field, int min, int max)
    {
        foreach (var token in field.Split(','))
        {
            var stepSplit = token.Split('/');
            var basePart = stepSplit[0];

            if (stepSplit.Length == 2)
            {
                if (!int.TryParse(stepSplit[1], out var step) || step <= 0 || step > max)
                    return false;
            }

            if (basePart == "*") continue;

            var rangeSplit = basePart.Split('-');
            if (rangeSplit.Length == 1)
            {
                if (!int.TryParse(rangeSplit[0], out var v) || v < min || v > max)
                    return false;
            }
            else if (rangeSplit.Length == 2)
            {
                if (!int.TryParse(rangeSplit[0], out var start) ||
                    !int.TryParse(rangeSplit[1], out var end) ||
                    start < min || end > max || start > end)
                    return false;
            }
            else
            {
                return false;
            }
        }

        return true;
    }
}
