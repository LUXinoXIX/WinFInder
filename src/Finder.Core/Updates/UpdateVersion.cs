using System.Globalization;

namespace Finder.Core.Updates;

/// <summary>Porovnanie verzií po číslach („1.0.10" je novšia ako „1.0.9"), nie podľa dátumu ani textu.</summary>
public static class UpdateVersion
{
    /// <summary>„1.0.57", „v1.0.57" alebo „1.0.57.0" → System.Version; iné (prázdne, „1.x", záporné) = null.</summary>
    public static Version? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim().TrimStart('v', 'V');
        var plus = text.IndexOfAny(['+', '-']);   // „1.0.57+abc" (informačná verzia z .NET SDK)
        if (plus > 0) text = text[..plus];
        var parts = text.Split('.');
        if (parts.Length is < 1 or > 4) return null;
        var numbers = new int[4];
        for (var i = 0; i < parts.Length; i++)
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i])) return null;
        return new Version(numbers[0], numbers[1], numbers[2], numbers[3]);
    }

    /// <summary>Je <paramref name="candidate"/> novšia ako <paramref name="current"/>? Neplatná verzia nie je nikdy novšia.</summary>
    public static bool IsNewer(string? candidate, string? current)
    {
        var a = TryParse(candidate);
        var b = TryParse(current);
        return a is not null && b is not null && a > b;
    }

    /// <summary>Verzia na zobrazenie: tri čísla („1.0.57").</summary>
    public static string Display(string version) => TryParse(version)?.ToString(3) ?? version;
}
