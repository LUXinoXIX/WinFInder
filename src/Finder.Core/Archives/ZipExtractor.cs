using System.IO.Compression;

namespace Finder.Core.Archives;

/// <summary>
/// Rozbalenie ZIP dvojklikom: vedľa archívu vznikne priečinok s názvom archívu a jeho obsahom.
/// Ak má archív jediný priečinok na najvyššej úrovni s rovnakým názvom, nevnára sa.
/// Existujúce súbory sa neprepisujú: názov dostane číslo („Fotky 2").
/// </summary>
public static class ZipExtractor
{
    /// <summary>Vráti cestu k vytvorenému priečinku.</summary>
    public static Task<string> ExtractAsync(string zipPath, CancellationToken token = default) =>
        Task.Run(() => Extract(zipPath, token), token);

    public static string Extract(string zipPath, CancellationToken token = default)
    {
        var parent = Path.GetDirectoryName(zipPath) ?? throw new ArgumentException(T("Archív nemá priečinok."), nameof(zipPath));
        using var archive = ZipFile.OpenRead(zipPath);
        // Archív stiahnutý z internetu: rozbalené súbory dostanú rovnakú značku ako v Prieskumníkovi (SmartScreen).
        var zone = MarkOfTheWeb.ForExtracted(MarkOfTheWeb.Read(zipPath), zipPath);
        var entries = archive.Entries.Where(e => !IsJunk(e.FullName)).ToList();

        // Priečinok má vždy názov archívu (ADV.zip → ADV). Jediný koreňový priečinok s rovnakým názvom sa nevnára
        // (ADV.zip s ADV/… → ADV/…, nie ADV/ADV/…); s iným názvom ostane vnútri (ADV/Projekt/…), nič sa nerozsype vedľa.
        var name = Path.GetFileNameWithoutExtension(zipPath);
        var single = SingleRootFolder(entries.Select(e => e.FullName));
        var root = single is not null && single.Equals(name, StringComparison.OrdinalIgnoreCase) ? single : null;
        var target = UniqueDirectory(parent, name);
        var temp = Path.Combine(parent, "." + Path.GetFileName(target) + ".rozbaľuje-sa-" + Guid.NewGuid().ToString("N")[..8]);
        // Skrytý, aby sa počas rozbaľovania neukázal v okne (watcher); po dokončení sa skrytie zruší.
        var tempInfo = Directory.CreateDirectory(temp);
        if (OperatingSystem.IsWindows()) tempInfo.Attributes |= FileAttributes.Hidden;
        try
        {
            var tempFull = Path.GetFullPath(temp) + Path.DirectorySeparatorChar;
            foreach (var entry in entries)
            {
                token.ThrowIfCancellationRequested();
                var relative = entry.FullName.Replace('\\', '/');
                if (root is not null) relative = relative[(root.Length + 1)..];
                if (relative.Length == 0) continue;
                var destination = Path.GetFullPath(Path.Combine(temp, relative.Replace('/', Path.DirectorySeparatorChar)));
                // Ochrana pred „zip slip" (../ v názve položky).
                if (!destination.StartsWith(tempFull, StringComparison.OrdinalIgnoreCase)) continue;
                if (relative.EndsWith('/'))
                {
                    Directory.CreateDirectory(destination);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                entry.ExtractToFile(destination, overwrite: false);
                MarkOfTheWeb.Write(destination, zone);
            }
            // Až hotový obsah dostane konečný názov (nedokončené rozbalenie nenechá polovičný priečinok).
            Directory.Move(temp, target);
            if (OperatingSystem.IsWindows())
            {
                var info = new DirectoryInfo(target);
                info.Attributes &= ~FileAttributes.Hidden;
            }
            return target;
        }
        catch
        {
            try
            {
                Directory.Delete(temp, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            throw;
        }
    }

    /// <summary>Priečinky, ktoré pridáva macOS (__MACOSX, .DS_Store) – Archive Utility ich tiež vynechá.</summary>
    public static bool IsJunk(string entryName)
    {
        var name = entryName.Replace('\\', '/');
        return name.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)
               || name.Equals(".DS_Store", StringComparison.OrdinalIgnoreCase)
               || name.EndsWith("/.DS_Store", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Názov jediného priečinka na najvyššej úrovni, ak je všetko v ňom; inak null.</summary>
    public static string? SingleRootFolder(IEnumerable<string> entryNames)
    {
        string? root = null;
        var any = false;
        foreach (var raw in entryNames)
        {
            var name = raw.Replace('\\', '/');
            if (name.Length == 0) continue;
            any = true;
            var slash = name.IndexOf('/');
            if (slash <= 0) return null;   // súbor priamo v koreni archívu
            var first = name[..slash];
            if (root is null) root = first;
            else if (!root.Equals(first, StringComparison.OrdinalIgnoreCase)) return null;
        }
        return any ? root : null;
    }

    /// <summary>„Fotky", ak neexistuje; inak „Fotky 2", „Fotky 3"…</summary>
    public static string UniqueDirectory(string parent, string name)
    {
        var path = Path.Combine(parent, name);
        for (var i = 2; Directory.Exists(path) || File.Exists(path); i++) path = Path.Combine(parent, $"{name} {i}");
        return path;
    }
}
