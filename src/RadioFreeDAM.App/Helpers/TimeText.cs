using System.Globalization;

namespace RadioFreeDAM.App.Helpers;

/// <summary>Fechas en lenguaje natural para el historial.</summary>
public static class TimeText
{
    private static readonly CultureInfo Es = new("es-ES");

    public static string Relative(DateTime utc)
    {
        var local = (utc.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(utc, DateTimeKind.Utc) : utc).ToLocalTime();
        var now = DateTime.Now;
        var diff = now - local;

        if (diff < TimeSpan.FromMinutes(1)) return "Ahora mismo";
        if (diff < TimeSpan.FromHours(1)) return $"Hace {(int)diff.TotalMinutes} min";
        if (local.Date == now.Date) return diff < TimeSpan.FromHours(6)
            ? $"Hace {(int)diff.TotalHours} h"
            : $"Hoy, {local:HH:mm}";
        if (local.Date == now.Date.AddDays(-1)) return $"Ayer, {local:HH:mm}";
        if (diff < TimeSpan.FromDays(7)) return Capitalize(local.ToString("dddd, HH:mm", Es));
        if (local.Year == now.Year) return local.ToString("d MMM, HH:mm", Es);
        return local.ToString("d MMM yyyy", Es);
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpper(s[0], Es) + s[1..];
}
