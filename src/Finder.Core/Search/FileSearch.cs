using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Finder.Core.Models;
using Finder.Core.Providers;

namespace Finder.Core.Search;

/// <summary>
/// Hľadanie podľa názvu ako vo Finderi: v zvolenom priečinku a všetkých podpriečinkoch, bez ohľadu na veľkosť písmen
/// a diakritiku („subor" nájde „Súbor"). Viac slov = musia sa nájsť všetky. Výsledky prichádzajú postupne
/// (prehľadávanie do šírky, takže bližšie položky sú skôr). Neprístupné priečinky sa preskočia.
/// Obsah súborov sa nečíta (OneDrive nič nesťahuje).
/// </summary>
public sealed class FileSearch
{
    private readonly IFolderProvider _provider;

    public FileSearch(IFolderProvider provider) => _provider = provider;

    public int MaxDepth { get; init; } = 32;

    public IAsyncEnumerable<FileSystemItem> SearchAsync(
        string root,
        string query,
        bool includeHidden,
        int maxResults = 5000,
        CancellationToken cancellationToken = default) =>
        SearchAsync(root, SearchQuery.Parse(query), includeHidden, maxResults, cancellationToken);

    /// <summary>
    /// Hľadanie s filtrami (druh, dátum). <see cref="SearchQuery.Contents"/>: zhoda aj v obsahu textových súborov
    /// (len lokálne, nie súbory „len online"; Office a PDF hľadá index Windows v UI).
    /// </summary>
    public async IAsyncEnumerable<FileSystemItem> SearchAsync(
        string root,
        SearchQuery query,
        bool includeHidden,
        int maxResults = 5000,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (query.IsEmpty) yield break;
        var now = DateTimeOffset.Now;

        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<(string Path, int Depth)>();
        queue.Enqueue((root, 0));
        var found = 0;

        while (queue.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (folder, depth) = queue.Dequeue();
            if (!visited.Add(folder.TrimEnd('\\', '/'))) continue;

            var items = new List<FileSystemItem>();
            try
            {
                await foreach (var item in _provider.EnumerateAsync(folder, includeHidden, cancellationToken))
                    items.Add(item);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                continue;
            }

            foreach (var item in items)
            {
                if (item.IsDirectory && depth < MaxDepth) queue.Enqueue((item.FullPath, depth + 1));
                if (!query.MatchesFilters(item, now)) continue;
                if (!query.MatchesName(item.Name)
                    && !(query.Contents && query.Terms.Length > 0 && !item.IsDirectory
                         && await TextContent.ContainsAllAsync(item, query.Terms, cancellationToken))) continue;
                yield return item;
                if (++found >= maxResults) yield break;
            }
        }
    }
}

/// <summary>Hľadanie v obsahu textových súborov (bez indexu). Nečíta súbory len v cloude, veľké ani binárne.</summary>
public static class TextContent
{
    public const long MaxBytes = 4L * 1024 * 1024;
    private const int Offline = 0x1000, RecallOnOpen = 0x40000, RecallOnDataAccess = 0x400000;

    public static bool CanRead(FileSystemItem item) =>
        !item.IsDirectory && item.Size <= MaxBytes && item.Cloud != CloudState.OnlineOnly
        && (item.Attributes & (Offline | RecallOnOpen | RecallOnDataAccess)) == 0
        && (FileKinds.Of(item) == FileKind.Text || item.Name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase));

    public static async Task<bool> ContainsAllAsync(FileSystemItem item, string[] normalizedTerms, CancellationToken cancellationToken)
    {
        if (!CanRead(item)) return false;
        try
        {
            using var reader = new StreamReader(item.FullPath, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var text = await reader.ReadToEndAsync(cancellationToken);
            if (text.Contains('\0')) return false;   // binárny súbor s textovou príponou
            var normalized = SearchText.Normalize(text);
            return normalizedTerms.All(t => normalized.Contains(t, StringComparison.Ordinal));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

/// <summary>Porovnávanie textu pre hľadanie: malé písmená, bez diakritiky.</summary>
public static class SearchText
{
    public static string Normalize(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                builder.Append(char.ToLowerInvariant(c));
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    public static string[] Terms(string query) =>
        Normalize(query).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static bool Matches(string name, string[] normalizedTerms)
    {
        var normalized = Normalize(name);
        foreach (var term in normalizedTerms)
            if (!normalized.Contains(term, StringComparison.Ordinal)) return false;
        return true;
    }
}
