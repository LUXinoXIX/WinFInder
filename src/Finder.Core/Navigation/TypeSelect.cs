using System.Globalization;
using System.Text;

namespace Finder.Core.Navigation;

/// <summary>
/// Skok písaním názvu (ako vo Finderi a Prieskumníkovi): písmená napísané rýchlo za sebou tvoria
/// predponu, výber skočí na prvú položku, ktorej názov ňou začína. Opakované to isté písmeno
/// prechádza položkami s týmto začiatočným písmenom. Veľké/malé písmená a diakritika sa nerozlišujú.
/// </summary>
public sealed class TypeSelect
{
    private readonly StringBuilder _buffer = new();
    private DateTimeOffset _last = DateTimeOffset.MinValue;

    /// <summary>Pauza, po ktorej sa začína nové hľadanie.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Práve sa píše (medzerník patrí do názvu, nie do Quick Look).</summary>
    public bool IsActive(DateTimeOffset now) => _buffer.Length > 0 && now - _last <= Timeout;

    public string Text => _buffer.ToString();

    public void Reset() => _buffer.Clear();

    /// <summary>
    /// Pridá napísaný text a vráti index položky, na ktorú skočiť, alebo -1 (nič nezodpovedá, výber ostane).
    /// <paramref name="current"/> je index vybranej položky (-1 = žiadna).
    /// </summary>
    public int Type(IReadOnlyList<string> names, int current, string input, DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(input) || input.Any(char.IsControl)) return -1;
        if (!IsActive(now)) _buffer.Clear();
        if (_buffer.Length == 0 && string.IsNullOrWhiteSpace(input)) return -1;
        _buffer.Append(input);
        _last = now;

        var typed = Normalize(_buffer.ToString());
        if (typed.Length == 0 || names.Count == 0) return -1;

        // Rovnaké písmeno opakovane („ddd"): ďalšia položka na „d", ako v Prieskumníkovi.
        var repeated = typed.Length > 1 && typed.All(c => c == typed[0]);
        if (typed.Length == 1 || repeated)
        {
            var letter = typed[..1];
            var start = current >= 0 && StartsWith(names, current, letter) ? current + 1 : 0;
            for (var i = 0; i < names.Count; i++)
            {
                var index = (start + i) % names.Count;
                if (StartsWith(names, index, letter)) return index;
            }
            return -1;
        }
        return IndexOfPrefix(names, typed, 0);
    }

    private static int IndexOfPrefix(IReadOnlyList<string> names, string prefix, int start)
    {
        for (var i = start; i < names.Count; i++)
            if (StartsWith(names, i, prefix)) return i;
        return -1;
    }

    private static bool StartsWith(IReadOnlyList<string> names, int index, string prefix) =>
        index >= 0 && index < names.Count && Normalize(names[index]).StartsWith(prefix, StringComparison.Ordinal);

    /// <summary>Malé písmená bez diakritiky („Škola" → „skola").</summary>
    public static string Normalize(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var result = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                result.Append(char.ToLowerInvariant(c));
        return result.ToString().Normalize(NormalizationForm.FormC);
    }
}
