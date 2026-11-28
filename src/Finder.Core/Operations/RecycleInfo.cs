using System.Text;

namespace Finder.Core.Operations;

/// <summary>
/// Súbor „$I…" v $Recycle.Bin: pôvodná cesta a čas zmazania položky „$R…" (Windows Vista+; verzia 1 a 2).
/// Slúži na Späť po zmazaní (obnoviť presne tú položku, ktorú Finder zmazal).
/// </summary>
public sealed record RecycleInfo(string OriginalPath, DateTimeOffset Deleted)
{
    public static RecycleInfo? Parse(byte[] data)
    {
        if (data.Length < 24) return null;
        var version = BitConverter.ToInt64(data, 0);
        var deleted = DateTimeOffset.FromFileTime(Math.Max(0, BitConverter.ToInt64(data, 16)));
        string path;
        if (version == 2)
        {
            if (data.Length < 28) return null;
            var chars = BitConverter.ToInt32(data, 24);
            if (chars <= 0 || 28 + chars * 2L > data.Length) return null;
            path = Encoding.Unicode.GetString(data, 28, chars * 2);
        }
        else if (version == 1)
        {
            path = Encoding.Unicode.GetString(data, 24, Math.Min(520, data.Length - 24));
        }
        else
        {
            return null;
        }
        path = path.TrimEnd('\0');
        return path.Length == 0 ? null : new RecycleInfo(path, deleted);
    }

    /// <summary>„$IAB12CD.txt" → „$RAB12CD.txt" (fyzická položka Koša).</summary>
    public static string DataFileName(string infoFileName) =>
        infoFileName.StartsWith("$I", StringComparison.OrdinalIgnoreCase) ? "$R" + infoFileName[2..] : infoFileName;
}
