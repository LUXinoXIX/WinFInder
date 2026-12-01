using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace Finder.Core.Localization;

/// <summary>
/// Preklady textov pre používateľa. Kľúčom je slovenský text priamo z kódu (<c>T("Nová karta")</c>),
/// preklady sú v <c>Localization/strings.&lt;jazyk&gt;.json</c> (vložené do assembly). Chýbajúci preklad = slovenský text.
/// Jazyk sa volí pri štarte (podľa Windowsu alebo nastavenia); zmena sa prejaví po reštarte aplikácie.
/// </summary>
public static class Loc
{
    /// <summary>Podporované jazyky (dvojpísmenový kód ISO 639-1). Slovenčina je zdrojová.</summary>
    public static IReadOnlyList<string> Languages { get; } = ["sk", "en", "cs", "de", "hu", "pl", "uk", "he", "ar"];

    public static string Language { get; private set; } = "sk";

    /// <summary>Kultúra pre dátumy a čísla v aktuálnom jazyku.</summary>
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("sk-SK");

    /// <summary>Hebrejčina a arabčina sa píšu sprava doľava (zrkadlené rozloženie okna).</summary>
    public static bool IsRightToLeft => Language is "he" or "ar";

    private static IReadOnlyDictionary<string, string> _table = new Dictionary<string, string>();

    /// <summary>Jazyk z nastavenia ("auto"/null = podľa Windowsu); jazyk, ktorý nepoznáme, je angličtina.</summary>
    public static string Resolve(string? setting, CultureInfo windows)
    {
        if (setting is not null && Languages.Contains(setting)) return setting;
        var code = windows.TwoLetterISOLanguageName;
        if (code == "iw") code = "he";
        return Languages.Contains(code) ? code : "en";
    }

    /// <summary>Nastaví jazyk. <paramref name="regional"/> = regionálne nastavenia Windowsu (formát dátumu), ak sú v tom istom jazyku.</summary>
    public static void SetLanguage(string language, CultureInfo? regional = null)
    {
        if (!Languages.Contains(language)) language = "en";
        Language = language;
        Culture = regional is not null && Resolve(null, regional) == language && !regional.IsNeutralCulture && IsGregorian(regional)
            ? regional
            : CultureInfo.GetCultureInfo(DefaultCulture(language));
        _table = language == "sk" ? new Dictionary<string, string>() : Load(language);
    }

    private static bool IsGregorian(CultureInfo culture) => culture.Calendar is GregorianCalendar;

    private static string DefaultCulture(string language) => language switch
    {
        "sk" => "sk-SK",
        "en" => "en-US",
        "cs" => "cs-CZ",
        "de" => "de-DE",
        "hu" => "hu-HU",
        "pl" => "pl-PL",
        "uk" => "uk-UA",
        "he" => "he-IL",
        "ar" => "ar-EG",   // gregoriánsky kalendár (ar-SA má hidžru)
        _ => "en-US",
    };

    /// <summary>Názov jazyka v ňom samom (pre výber v Nastaveniach).</summary>
    public static string NativeName(string language) => language switch
    {
        "sk" => "Slovenčina",
        "en" => "English",
        "cs" => "Čeština",
        "de" => "Deutsch",
        "hu" => "Magyar",
        "pl" => "Polski",
        "uk" => "Українська",
        "he" => "עברית",
        "ar" => "العربية",
        _ => language,
    };

    /// <summary>
    /// Názov s latinkou a zátvorkou na konci („Windows (C:)") v rozhraní sprava doľava: znak LRM na konci
    /// udrží zátvorku na mieste (inak sa zobrazí „(:Windows (C").
    /// </summary>
    public static string Ltr(string text)
    {
        if (!IsRightToLeft || text.Length == 0) return text;
        if (text[0] == '(') text = "\u200E" + text;   // „(T:) nav_objednavky": zátvorka na začiatku by inak skočila na koniec
        return text[^1] == ')' ? text + "\u200E" : text;
    }

    /// <summary>Preložený text (kľúč = slovenský text).</summary>
    public static string T(string sk) => _table.TryGetValue(sk, out var text) && text.Length > 0 ? text : sk;

    /// <summary>Preložený text s parametrami {0}, {1}…</summary>
    public static string F(string sk, params object?[] args) => string.Format(Culture, T(sk), args);

    /// <summary>
    /// Text s počtom v správnom tvare: slovenské tvary (1 položka, 2 položky, 5 položiek) sú kľúče,
    /// preklad každého tvaru je tvar cieľového jazyka pre tú istú skupinu čísel; skupinu určí pravidlo jazyka.
    /// </summary>
    /// <remarks>{0} = počet, {1}, {2}… = ďalšie <paramref name="args"/>.</remarks>
    public static string Plural(long count, string one, string few, string many, params object?[] args) =>
        string.Format(Culture, T(PluralForm(Language, count) switch { 0 => one, 1 => few, _ => many }), [count, .. args]);

    /// <summary>Kľúč na preklad, ktorý sa prekladá až pri zobrazení (napr. názvy štítkov, ktoré sa ukladajú po slovensky).</summary>
    public static string N(string sk) => sk;

    /// <summary>0 = jednotné číslo, 1 = „málo" (2–4), 2 = „veľa".</summary>
    public static int PluralForm(string language, long count)
    {
        var n = Math.Abs(count);
        switch (language)
        {
            case "sk" or "cs":
                return n == 1 ? 0 : n is >= 2 and <= 4 ? 1 : 2;
            case "pl":
                if (n == 1) return 0;
                return n % 10 is >= 2 and <= 4 && n % 100 is < 12 or > 14 ? 1 : 2;
            case "uk":
                if (n % 10 == 1 && n % 100 != 11) return 0;
                return n % 10 is >= 2 and <= 4 && n % 100 is < 12 or > 14 ? 1 : 2;
            case "ar":
                // 1 = jednotné, 2–10 = množné (tvar „málo"), 0 a 11+ = tvar „veľa".
                return n == 1 ? 0 : n % 100 is >= 2 and <= 10 ? 1 : 2;
            default:
                return n == 1 ? 0 : 2;   // en, de, hu, he: 1 / ostatné
        }
    }

    /// <summary>Preklady jazyka z vloženého súboru (prázdne, ak súbor chýba).</summary>
    public static IReadOnlyDictionary<string, string> Load(string language)
    {
        using var stream = typeof(Loc).Assembly.GetManifestResourceStream($"Finder.Core.Localization.strings.{language}.json");
        if (stream is null) return new Dictionary<string, string>();
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? new Dictionary<string, string>();
    }
}
