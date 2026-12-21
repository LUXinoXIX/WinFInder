using System.Globalization;
using System.Text.RegularExpressions;
using Finder.Core.Localization;
using Xunit;

namespace Finder.Core.Tests;

/// <summary>Preklady: každý text z kódu a XAML má preklad v každom jazyku, s rovnakými {0}, {1}…</summary>
public sealed class LocalizationTests
{
    private const string Literal = "\"((?:[^\"\\\\]|\\\\.)*)\"";
    private static readonly Regex[] CodePatterns =
    {
        new(@"(?<![\w.])(?:T|N)\(\s*" + Literal + @"\s*\)"),
        new(@"(?<![\w.])F\(\s*" + Literal),
        new(@"(?<![\w.])Plural\([^,""]+,\s*" + Literal + @"\s*,\s*" + Literal + @"\s*,\s*" + Literal),
    };
    private static readonly Regex XamlPattern = new(@"\{local:T '([^']*)'\}");

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Directory.Build.props")) && Directory.Exists(Path.Combine(dir.FullName, "src")))
                return dir.FullName;
        throw new DirectoryNotFoundException("Koreň repozitára sa nenašiel.");
    }

    /// <summary>Kľúče z kódu: T("…"), N("…"), F("…", …), Plural(n, "…", "…", "…") a {local:T '…'} v XAML.</summary>
    internal static HashSet<string> SourceKeys()
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), "*.*", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
            if (file.EndsWith(".cs", StringComparison.Ordinal))
            {
                var text = File.ReadAllText(file);
                foreach (var pattern in CodePatterns)
                    foreach (Match m in pattern.Matches(text))
                        for (var g = 1; g < m.Groups.Count; g++) keys.Add(Regex.Unescape(m.Groups[g].Value.Replace("\\\"", "\"")));
            }
            else if (file.EndsWith(".xaml", StringComparison.Ordinal))
            {
                foreach (Match m in XamlPattern.Matches(File.ReadAllText(file))) keys.Add(m.Groups[1].Value.Replace("&amp;", "&"));
            }
        }
        keys.RemoveWhere(k => !k.Any(char.IsLetter));   // „{0} × {1}" sa neprekladá
        return keys;
    }

    private static IEnumerable<int> Placeholders(string text) =>
        Regex.Matches(text, @"\{(\d+)").Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).Distinct().Order();

    public static TheoryData<string> Translations() => new(Loc.Languages.Where(l => l != "sk"));

    [Fact]
    public void SourceKeys_AreFound() => Assert.Contains("Nová karta", SourceKeys());

    [Theory]
    [MemberData(nameof(Translations))]
    public void EveryText_IsTranslated(string language)
    {
        var table = Loc.Load(language);
        var missing = SourceKeys().Where(k => !table.TryGetValue(k, out var t) || string.IsNullOrWhiteSpace(t)).Order().ToList();
        Assert.True(missing.Count == 0, $"{language}: chýba {missing.Count} prekladov, napr.:\n" + string.Join("\n", missing.Take(15)));
    }

    [Theory]
    [MemberData(nameof(Translations))]
    public void Translations_KeepPlaceholders(string language)
    {
        var wrong = Loc.Load(language).Where(p => !Placeholders(p.Key).SequenceEqual(Placeholders(p.Value))).Select(p => p.Key).ToList();
        Assert.True(wrong.Count == 0, $"{language}: iné {{0}} v: " + string.Join(" | ", wrong));
    }

    [Theory]
    [MemberData(nameof(Translations))]
    public void Translations_AreFormattable(string language)
    {
        var culture = CultureInfo.GetCultureInfo("en-US");
        foreach (var (key, value) in Loc.Load(language))
        {
            if (key == "d. MMMM yyyy") { _ = DateTime.Now.ToString(value, culture); continue; }
            var args = Enumerable.Repeat<object?>(3, 4).ToArray();
            _ = string.Format(culture, value, args);
        }
    }

    [Theory]
    [InlineData("sk", 1, 0)]
    [InlineData("sk", 3, 1)]
    [InlineData("sk", 5, 2)]
    [InlineData("sk", 22, 2)]
    [InlineData("pl", 22, 1)]
    [InlineData("pl", 12, 2)]
    [InlineData("uk", 21, 0)]
    [InlineData("uk", 11, 2)]
    [InlineData("en", 1, 0)]
    [InlineData("en", 3, 2)]
    [InlineData("ar", 3, 1)]
    [InlineData("ar", 11, 2)]
    public void PluralForm_FollowsLanguageRules(string language, long count, int form) =>
        Assert.Equal(form, Loc.PluralForm(language, count));

    [Theory]
    [InlineData(null, "sk-SK", "sk")]
    [InlineData(null, "de-AT", "de")]
    [InlineData(null, "he-IL", "he")]
    [InlineData(null, "fr-FR", "en")]
    [InlineData("pl", "sk-SK", "pl")]
    [InlineData("xx", "cs-CZ", "cs")]
    public void Resolve_UsesSettingThenWindows(string? setting, string windows, string expected) =>
        Assert.Equal(expected, Loc.Resolve(setting, CultureInfo.GetCultureInfo(windows)));
}
