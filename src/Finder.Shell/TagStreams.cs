using System.Collections.Concurrent;
using System.Text;

namespace Finder.Shell;

/// <summary>
/// Štítky uložené aj pri súbore: alternatívny dátový prúd NTFS „:Finder.Tags" (obdoba rozšírených atribútov na Macu).
/// Prúd ide so súborom pri premenovaní a presune (aj v Prieskumníkovi) a pri kopírovaní na NTFS. Dátum zmeny súboru
/// sa zachová. Nepoužíva sa na sieti, FAT/exFAT ani v OneDrive (prúd by sa nesynchronizoval a zápis by mohol súbor stiahnuť).
/// </summary>
public static class TagStreams
{
    private const string Stream = ":Finder.Tags";
    private static readonly ConcurrentDictionary<string, bool> NtfsByRoot = new(StringComparer.OrdinalIgnoreCase);

    public static bool IsSupported(string path)
    {
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || !Path.IsPathRooted(path)) return false;
        var root = Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root)) return false;
        var ntfs = NtfsByRoot.GetOrAdd(root, r =>
        {
            try
            {
                var drive = new DriveInfo(r);
                return drive.DriveType == DriveType.Fixed && drive.DriveFormat.Equals("NTFS", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
            {
                return false;
            }
        });
        return ntfs && !CloudFiles.IsInSyncRoot(path);
    }

    /// <summary>Zapíše štítky (prázdny zoznam prúd zmaže). Volať mimo UI vlákna.</summary>
    public static void Write(string path, IReadOnlyList<string> names)
    {
        if (!IsSupported(path) || !Path.Exists(path)) return;
        try
        {
            var isDirectory = Directory.Exists(path);
            var modified = isDirectory ? Directory.GetLastWriteTimeUtc(path) : File.GetLastWriteTimeUtc(path);
            var stream = path.TrimEnd('\\') + Stream;
            if (names.Count == 0)
            {
                if (File.Exists(stream)) File.Delete(stream);
            }
            else
            {
                File.WriteAllText(stream, string.Join("\n", names), new UTF8Encoding(false));
            }
            // Zápis prúdu mení dátum zmeny súboru: vrátiť pôvodný (štítok nie je zmena obsahu).
            if (isDirectory) Directory.SetLastWriteTimeUtc(path, modified);
            else File.SetLastWriteTimeUtc(path, modified);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
        }
    }

    /// <summary>Štítky zo súboru, alebo prázdne. Volať mimo UI vlákna.</summary>
    public static IReadOnlyList<string> Read(string path)
    {
        try
        {
            var stream = path.TrimEnd('\\') + Stream;
            if (!File.Exists(stream)) return Array.Empty<string>();
            return File.ReadAllText(stream, Encoding.UTF8)
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return Array.Empty<string>();
        }
    }
}
