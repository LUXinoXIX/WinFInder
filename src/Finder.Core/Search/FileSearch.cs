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

    public async IAsyncEnumerable<FileSystemItem> SearchAsync(
        string root,
        string query,
        bool includeHidden,
        int maxResults = 5000,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var terms = SearchText.Terms(query);
        if (terms.Length == 0) yield break;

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
                if (!SearchText.Matches(item.Name, terms)) continue;
                yield return item;
                if (++found >= maxResults) yield break;
            }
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
