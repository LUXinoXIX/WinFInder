using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;

namespace Finder.Core.Search;

/// <param name="Total">Koľko položiek vyhovuje spolu; viac než <paramref name="Paths"/> znamená skrátený výsledok.</param>
public sealed record EverythingReply(int Total, IReadOnlyList<string> Paths);

/// <summary>Správy pre program Everything (voidtools), dotaz QUERY2 cez WM_COPYDATA. Bez Windows, aby sa dali testovať.</summary>
public static class EverythingProtocol
{
    public const int CopyDataQuery2W = 18;
    private const int FullPathAndName = 4;
    private const int SortByName = 1;
    private const int HeaderBytes = 28;

    /// <summary>Hľadaný text: všetko pod priečinkom, názov obsahuje všetky slová. Null = slová by Everything pochopil inak ako Finder.</summary>
    public static string? SearchText(string root, IReadOnlyList<string> terms)
    {
        if (terms.Any(t => t.IndexOfAny(['"', '*', '?', '\\', '/']) >= 0) || root.Contains('"')) return null;
        var text = new StringBuilder("path:\"").Append(root.TrimEnd('\\')).Append("\\\"");
        foreach (var term in terms) text.Append(" nopath:\"").Append(term).Append('"');
        return text.ToString();
    }

    public static byte[] BuildQuery(uint replyWindow, uint replyId, string search, int maxResults)
    {
        var bytes = new byte[HeaderBytes + (search.Length + 1) * 2];
        uint[] header = [replyWindow, replyId, 0, 0, (uint)maxResults, FullPathAndName, SortByName];
        for (var i = 0; i < header.Length; i++) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 4), header[i]);
        Encoding.Unicode.GetBytes(search, bytes.AsSpan(HeaderBytes));
        return bytes;
    }

    /// <summary>Rozbalí odpoveď; poškodené údaje = null.</summary>
    public static EverythingReply? ParseReply(ReadOnlySpan<byte> data)
    {
        if (data.Length < 20) return null;
        var total = BinaryPrimitives.ReadUInt32LittleEndian(data);
        var count = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if ((BinaryPrimitives.ReadUInt32LittleEndian(data[12..]) & FullPathAndName) == 0) return null;
        if (20 + count * 8L > data.Length) return null;
        var paths = new List<string>((int)count);
        for (var i = 0; i < count; i++)
        {
            long offset = BinaryPrimitives.ReadUInt32LittleEndian(data[(20 + i * 8 + 4)..]);
            if (offset + 4 > data.Length) return null;
            long length = BinaryPrimitives.ReadUInt32LittleEndian(data[(int)offset..]);
            if (offset + 4 + length * 2 > data.Length) return null;
            paths.Add(new string(MemoryMarshal.Cast<byte, char>(data.Slice((int)offset + 4, (int)length * 2))));
        }
        return new EverythingReply((int)Math.Min(total, int.MaxValue), paths);
    }

    /// <summary>
    /// Zjednotí výsledky s hľadaním Findra: len pod priečinkom, zhoda názvu bez diakritiky, nič zo skrytých priečinkov,
    /// bližšie položky skôr.
    /// </summary>
    /// <param name="isHiddenFolder">Je priečinok skrytý? Null = skryté sa zobrazujú. Volá sa raz pre každý priečinok.</param>
    public static IEnumerable<string> Select(string root, SearchQuery query, IEnumerable<string> paths, Func<string, bool>? isHiddenFolder)
    {
        var prefix = root.TrimEnd('\\') + "\\";
        var hidden = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        return paths
            .Where(p => p.Length > prefix.Length && p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && query.MatchesName(Name(p)))
            .OrderBy(p => p.AsSpan(prefix.Length).Count('\\'))
            .ThenBy(p => p, StringComparer.CurrentCultureIgnoreCase)
            .Where(p => isHiddenFolder is null || !(Name(p).StartsWith('.') || InHidden(Parent(p))));

        bool InHidden(string folder)
        {
            if (folder.Length < prefix.Length) return false;   // samotný prehľadávaný priečinok
            if (hidden.TryGetValue(folder, out var known)) return known;
            return hidden[folder] = Name(folder).StartsWith('.') || InHidden(Parent(folder)) || isHiddenFolder!(folder);
        }

        static string Name(string path) => path[(path.LastIndexOf('\\') + 1)..];
        static string Parent(string path) => path[..Math.Max(0, path.LastIndexOf('\\'))];
    }
}
