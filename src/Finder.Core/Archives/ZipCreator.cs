using System.IO.Compression;

namespace Finder.Core.Archives;

/// <summary>
/// ZIP z položiek z rôznych priečinkov (zásobník súborov). „Komprimovaný priečinok" Windowsu vie zabaliť len položky
/// z jedného priečinka. Archív vzniká pod dočasným názvom, takže zrušenie alebo chyba nenechá polovičný súbor.
/// </summary>
public static class ZipCreator
{
    /// <summary>Zabalí položky (cesta a názov v archíve). Existujúci súbor neprepíše.</summary>
    public static Task CreateAsync(IReadOnlyList<(string Path, string Name)> items, string zipPath, CancellationToken token = default) =>
        Task.Run(() => Create(items, zipPath, token), token);

    public static void Create(IReadOnlyList<(string Path, string Name)> items, string zipPath, CancellationToken token = default)
    {
        var temp = Path.Combine(Path.GetDirectoryName(zipPath)!, "." + Path.GetFileName(zipPath) + "." + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                if (OperatingSystem.IsWindows()) File.SetAttributes(temp, FileAttributes.Hidden);   // neukázať v okne, kým nie je hotový
                using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
                foreach (var (path, name) in items)
                {
                    if (Directory.Exists(path)) AddFolder(archive, new DirectoryInfo(path), name, temp, token);
                    else AddFile(archive, path, name, token);
                }
            }
            if (OperatingSystem.IsWindows()) File.SetAttributes(temp, FileAttributes.Normal);
            File.Move(temp, zipPath, overwrite: false);
        }
        catch
        {
            try
            {
                File.Delete(temp);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
            throw;
        }
    }

    private static void AddFolder(ZipArchive archive, DirectoryInfo folder, string name, string skip, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        archive.CreateEntry(name + "/");
        foreach (var entry in folder.EnumerateFileSystemInfos())
        {
            if (entry is DirectoryInfo sub)
            {
                // Odkaz na iný priečinok (junction, symlink) nesledovať: mohol by viesť dookola.
                if (sub.LinkTarget is null) AddFolder(archive, sub, $"{name}/{sub.Name}", skip, token);
            }
            else if (!string.Equals(entry.FullName, skip, StringComparison.OrdinalIgnoreCase))   // archív vzniká vnútri baleného priečinka
            {
                AddFile(archive, entry.FullName, $"{name}/{entry.Name}", token);
            }
        }
    }

    private static void AddFile(ZipArchive archive, string path, string name, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        archive.CreateEntryFromFile(path, name, CompressionLevel.Optimal);
    }
}
