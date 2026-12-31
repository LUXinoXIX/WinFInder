namespace Finder.Core.Archives;

/// <summary>
/// Rozbalenie archívu dvojklikom (ZIP, 7z, RAR, TAR a jeho komprimované podoby): vedľa archívu vznikne priečinok
/// s názvom archívu a jeho obsahom. Ak má archív jediný priečinok na najvyššej úrovni s rovnakým názvom, nevnára sa.
/// Existujúce súbory sa neprepisujú: názov dostane číslo („Fotky 2").
/// </summary>
public static class ZipExtractor
{
    /// <summary>Vráti cestu k vytvorenému priečinku.</summary>
    /// <param name="skippedLinks">Koľko odkazov (Linux, Mac) sa nedalo vytvoriť, lebo vedú mimo archívu.</param>
    public static Task<string> ExtractAsync(string archivePath, string? password = null, Action<int>? skippedLinks = null, CancellationToken token = default) =>
        Task.Run(() => Extract(archivePath, password, skippedLinks, token), token);

    public static string Extract(string archivePath, string? password = null, Action<int>? skippedLinks = null, CancellationToken token = default)
    {
        var parent = Path.GetDirectoryName(archivePath) ?? throw new ArgumentException(T("Archív nemá priečinok."), nameof(archivePath));
        // Archív stiahnutý z internetu: rozbalené súbory dostanú rovnakú značku ako v Prieskumníkovi (SmartScreen).
        var zone = MarkOfTheWeb.ForExtracted(MarkOfTheWeb.Read(archivePath), archivePath);

        // Priečinok má vždy názov archívu (ADV.zip → ADV). Jediný koreňový priečinok s rovnakým názvom sa nevnára
        // (ADV.zip s ADV/… → ADV/…, nie ADV/ADV/…); s iným názvom ostane vnútri (ADV/Projekt/…), nič sa nerozsype vedľa.
        // Rozhodne sa až po rozbalení, aby sa .tar.gz nemusel čítať dvakrát.
        var name = ArchiveFormats.Stem(Path.GetFileName(archivePath));
        var target = UniqueDirectory(parent, name);
        var temp = Path.Combine(parent, "." + Path.GetFileName(target) + ".rozbaľuje-sa-" + Guid.NewGuid().ToString("N")[..8]);
        // Skrytý, aby sa počas rozbaľovania neukázal v okne (watcher); po dokončení sa skrytie zruší.
        var tempInfo = Directory.CreateDirectory(temp);
        if (OperatingSystem.IsWindows()) tempInfo.Attributes |= FileAttributes.Hidden;
        try
        {
            var names = new List<string>();
            var links = new List<(string Destination, string Source)>();
            var folders = new List<(string Path, DateTimeOffset Modified)>();
            var skipped = 0;
            ArchiveReader.Read(archivePath, password, (entry, content) =>
            {
                if (IsJunk(entry.Name)) return true;
                // Ochrana pred „zip slip" (../ v názve položky).
                if (SafePath(temp, entry.Name) is not { } destination) return true;
                names.Add(entry.Name);
                if (entry.IsDirectory)
                {
                    Directory.CreateDirectory(destination);
                    folders.Add((destination, entry.Modified));
                    return true;
                }
                if (entry.LinkTarget is { } link)
                {
                    var from = link.StartsWith('/') ? "" : entry.Name[..(entry.Name.LastIndexOf('/') + 1)];
                    if (SafePath(temp, Collapse(from + link.TrimStart('/'))) is { } source) links.Add((destination, source));
                    else skipped++;
                    return true;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                using (var file = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                    CopyTo(content!, file, token);
                SetTime(destination, entry.Modified, directory: false);
                MarkOfTheWeb.Write(destination, zone);
                return true;
            }, token);

            // Odkazy na súbory v archíve sa nahradia kópiou (skutočný odkaz by na Windows potreboval práva správcu
            // a mohol by viesť mimo priečinka). Viac prechodov: odkaz môže viesť na iný odkaz.
            for (var pending = links.Count + 1; links.Count > 0 && links.Count < pending;)
            {
                pending = links.Count;
                links.RemoveAll(l =>
                {
                    if (!File.Exists(l.Source) || File.Exists(l.Destination)) return false;
                    Directory.CreateDirectory(Path.GetDirectoryName(l.Destination)!);
                    File.Copy(l.Source, l.Destination);
                    MarkOfTheWeb.Write(l.Destination, zone);
                    return true;
                });
            }
            skipped += links.Count;
            foreach (var (path, modified) in Enumerable.Reverse(folders)) SetTime(path, modified, directory: true);

            // Až hotový obsah dostane konečný názov (nedokončené rozbalenie nenechá polovičný priečinok).
            var single = SingleRootFolder(names);
            var flatten = single is not null && single.Equals(name, StringComparison.OrdinalIgnoreCase) && Directory.Exists(Path.Combine(temp, single));
            Directory.Move(flatten ? Path.Combine(temp, single!) : temp, target);
            if (flatten) Directory.Delete(temp, recursive: true);
            if (OperatingSystem.IsWindows())
            {
                var info = new DirectoryInfo(target);
                info.Attributes &= ~FileAttributes.Hidden;
            }
            if (skipped > 0) skippedLinks?.Invoke(skipped);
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

    /// <summary>
    /// Cesta na disku pre položku archívu, alebo null, ak by viedla mimo <paramref name="root"/>. Znaky, ktoré Windows
    /// v názve nedovolí (archívy z Linuxu a Macu), sa nahradia „_"; dvojbodka by inak zapísala skrytý prúd NTFS.
    /// </summary>
    public static string? SafePath(string root, string? entryName)
    {
        if (entryName is null) return null;
        var parts = entryName.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts.Contains("..")) return null;
        return Path.Combine([root, .. parts.Select(SafeName)]);
    }

    private static string SafeName(string name)
    {
        var safe = string.Concat(name.Select(c => c < ' ' || c is ':' or '*' or '?' or '"' or '<' or '>' or '|' ? '_' : c));
        var trimmed = safe.TrimEnd(' ', '.');
        return trimmed.Length == safe.Length ? safe : trimmed + new string('_', safe.Length - trimmed.Length);
    }

    /// <summary>„a/b/../c" → „a/c"; null, ak vedie nad koreň.</summary>
    private static string? Collapse(string path)
    {
        var stack = new List<string>();
        foreach (var part in path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".") continue;
            if (part != "..") stack.Add(part);
            else if (stack.Count == 0) return null;
            else stack.RemoveAt(stack.Count - 1);
        }
        return string.Join('/', stack);
    }

    private static void CopyTo(Stream source, Stream destination, CancellationToken token)
    {
        var buffer = new byte[1 << 16];
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            token.ThrowIfCancellationRequested();
            destination.Write(buffer, 0, read);
        }
    }

    private static void SetTime(string path, DateTimeOffset modified, bool directory)
    {
        if (modified.Year < 1980) return;
        try
        {
            if (directory) Directory.SetLastWriteTimeUtc(path, modified.UtcDateTime);
            else File.SetLastWriteTimeUtc(path, modified.UtcDateTime);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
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
