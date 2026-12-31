namespace Finder.Core.Remote;

public enum ConflictChoice
{
    Replace,
    Skip,
    Cancel,
}

/// <param name="TotalBytes">0, kým sa zisťuje, čo sa bude kopírovať.</param>
public sealed record TransferProgress(string Name, int FilesDone, int Files, long Bytes, long TotalBytes);

/// <param name="Completed">Zdrojové položky, ktoré sa preniesli celé (pri presune sa smú zmazať).</param>
/// <param name="Created">Názvy, ktoré v cieľovom priečinku vznikli.</param>
public sealed record TransferResult(IReadOnlyList<string> Completed, IReadOnlyList<string> Created, IReadOnlyList<string> Errors, int Skipped);

/// <summary>Kopírovanie medzi diskom a servermi: priečinky aj s obsahom, zhody názvov, priebeh, zrušenie.</summary>
public static class FileTransfer
{
    private sealed record Step(StoreEntry Source, string Target, int Top);

    public static async Task<TransferResult> CopyAsync(IFileStore from, IReadOnlyList<string> sources, IFileStore to, string folder,
        Func<IReadOnlyList<string>, Task<ConflictChoice>> onConflicts, IProgress<TransferProgress>? progress, CancellationToken token)
    {
        var errors = new List<string>();
        var incomplete = new HashSet<int>();
        var created = new List<string>();
        var folders = new List<Step>();
        var files = new List<Step>();
        var conflicts = new List<Step>();
        // Čo už v cieľových priečinkoch je (aj čo tam pribudne): zhody názvov bez otázky na server pre každý súbor.
        var taken = new Dictionary<string, Dictionary<string, StoreEntry?>>(StringComparer.Ordinal);

        void Fail(int top, string name, string message)
        {
            errors.Add($"{name}: {message}");
            incomplete.Add(top);
        }

        async Task<Dictionary<string, StoreEntry?>> TakenAsync(string target, bool exists)
        {
            if (taken.TryGetValue(target, out var names)) return names;
            names = new Dictionary<string, StoreEntry?>(to.NameComparer);
            if (exists)
                foreach (var entry in await to.ListAsync(target, token).ConfigureAwait(false)) names[entry.Name] = entry;
            return taken[target] = names;
        }

        async Task ScanAsync(StoreEntry entry, string targetFolder, bool targetExists, int top, bool duplicate)
        {
            token.ThrowIfCancellationRequested();
            progress?.Report(new TransferProgress(entry.Name, 0, files.Count, 0, 0));
            if (entry.IsLink && entry.IsDirectory)
            {
                // Odkaz na priečinok môže ukazovať aj na vlastného predka: nekopírovať, povedať to.
                Fail(top, entry.Name, T("Odkaz na priečinok sa nekopíruje."));
                return;
            }
            var names = await TakenAsync(targetFolder, targetExists).ConfigureAwait(false);
            var name = to is LocalFileStore ? RemotePath.LocalName(entry.Name) : entry.Name;
            var hasExisting = names.TryGetValue(name, out var existing);
            // Kópia vedľa originálu, alebo dva názvy zo servera, ktoré sú vo Windowse rovnaké (README a readme).
            if (hasExisting && (duplicate || existing is null))
            {
                name = UniqueName(name, entry.IsDirectory, names.ContainsKey);
                (hasExisting, existing) = (false, null);
            }
            var target = to.Combine(targetFolder, name);
            if (existing is not null && existing.IsDirectory != entry.IsDirectory)
            {
                Fail(top, entry.Name, T("V cieli je položka iného druhu s rovnakým názvom."));
                return;
            }
            names[name] = null;
            if (!hasExisting && ReferenceEquals(names, taken[folder])) created.Add(name);
            var step = new Step(entry, target, top);
            if (!entry.IsDirectory)
            {
                (hasExisting ? conflicts : files).Add(step);
                return;
            }
            if (!hasExisting) folders.Add(step);
            IReadOnlyList<StoreEntry> children;
            try
            {
                children = await from.ListAsync(entry.Path, token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException and not RemoteConnectionException)
            {
                Fail(top, entry.Name, ex.Message);
                return;
            }
            foreach (var child in children) await ScanAsync(child, target, hasExisting, top, duplicate: false).ConfigureAwait(false);
        }

        for (var i = 0; i < sources.Count; i++)
        {
            var source = sources[i].Length > 1 ? sources[i].TrimEnd('/', '\\') : sources[i];
            if (await from.StatAsync(source, token).ConfigureAwait(false) is not { } entry)
            {
                Fail(i, source, T("Položka už neexistuje."));
                continue;
            }
            if (SameStore(from, to) && entry.IsDirectory && (folder.TrimEnd('/') + "/").StartsWith(source + "/", StringComparison.Ordinal))
            {
                Fail(i, entry.Name, T("Priečinok sa nedá skopírovať sám do seba."));
                continue;
            }
            var duplicate = SameStore(from, to) && to.Combine(folder, entry.Name) == source;
            await ScanAsync(entry, folder, targetExists: true, i, duplicate).ConfigureAwait(false);
        }

        var skipped = 0;
        if (conflicts.Count > 0)
        {
            switch (await onConflicts(conflicts.Select(c => c.Source.Name).ToList()).ConfigureAwait(false))
            {
                case ConflictChoice.Cancel: throw new OperationCanceledException();
                case ConflictChoice.Replace: files.AddRange(conflicts); break;
                default:
                    skipped = conflicts.Count;
                    foreach (var step in conflicts) incomplete.Add(step.Top);
                    break;
            }
        }

        foreach (var step in folders)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                await to.CreateDirectoryAsync(step.Target, token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException and not RemoteConnectionException)
            {
                Fail(step.Top, step.Source.Name, ex.Message);
            }
        }

        var total = files.Sum(f => Math.Max(0, f.Source.Size));
        long done = 0;
        for (var i = 0; i < files.Count; i++)
        {
            var step = files[i];
            token.ThrowIfCancellationRequested();
            var (index, before) = (i, done);
            progress?.Report(new TransferProgress(step.Source.Name, i, files.Count, done, total));
            var fileProgress = progress is null ? null : new Relay(bytes => progress.Report(new TransferProgress(step.Source.Name, index, files.Count, before + bytes, total)));
            try
            {
                await CopyFileAsync(from, step.Source, to, step.Target, fileProgress, token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException and not RemoteConnectionException)
            {
                Fail(step.Top, step.Source.Name, ex.Message);
            }
            done += Math.Max(0, step.Source.Size);
        }
        progress?.Report(new TransferProgress("", files.Count, files.Count, done, total));
        return new TransferResult(sources.Where((_, i) => !incomplete.Contains(i)).ToList(), created, errors, skipped);
    }

    /// <summary>Jeden súbor. Stiahnutý súbor inej veľkosti, než má na serveri, je chyba (prerušený prenos).</summary>
    public static async Task CopyFileAsync(IFileStore from, StoreEntry source, IFileStore to, string target, IProgress<long>? progress, CancellationToken token)
    {
        DateTimeOffset? modified = source.Modified.Year > 1980 ? source.Modified : null;
        if (from is LocalFileStore && to is RemoteStore upload)
        {
            await using var stream = LocalFileStore.OpenRead(source.Path);
            await upload.UploadAsync(stream, target, modified, progress, token).ConfigureAwait(false);
            return;
        }
        await to.WriteAsync(target, async stream =>
        {
            await from.ReadAsync(source.Path, stream, progress, token).ConfigureAwait(false);
            if (source.Size >= 0 && stream.Length != source.Size
                && await from.StatAsync(source.Path, token).ConfigureAwait(false) is { Size: >= 0 } now && now.Size != stream.Length)
                throw new IOException(T("Súbor sa nepreniesol celý."));
        }, modified, null, token).ConfigureAwait(false);
    }

    /// <summary>Zmaže súbory a priečinky aj s obsahom. Symbolický odkaz zmaže, ale do priečinka za ním nevstúpi.</summary>
    public static async Task DeleteAsync(IFileStore store, IEnumerable<string> paths, IProgress<TransferProgress>? progress, CancellationToken token)
    {
        var count = 0;
        async Task DeleteEntryAsync(StoreEntry entry)
        {
            token.ThrowIfCancellationRequested();
            progress?.Report(new TransferProgress(entry.Name, count, 0, 0, 0));
            if (entry.IsDirectory && !entry.IsLink)
            {
                foreach (var child in await store.ListAsync(entry.Path, token).ConfigureAwait(false)) await DeleteEntryAsync(child).ConfigureAwait(false);
                await store.DeleteDirectoryAsync(entry.Path, token).ConfigureAwait(false);
            }
            else
            {
                await store.DeleteFileAsync(entry.Path, token).ConfigureAwait(false);
            }
            count++;
        }
        foreach (var path in paths)
            if (await store.StatAsync(path, token).ConfigureAwait(false) is { } entry) await DeleteEntryAsync(entry).ConfigureAwait(false);
    }

    /// <summary>
    /// Presun na tom istom serveri premenovaním (nič sa neprenáša). Čo má v cieli zhodu názvu alebo by skončilo samo v sebe,
    /// vráti v <c>Remaining</c>: to treba skopírovať a zmazať. Položka, ktorá už v cieli je, nie je ani v jednom zozname.
    /// </summary>
    public static async Task<(IReadOnlyList<string> Moved, IReadOnlyList<string> Remaining)> MoveWithinAsync(IFileStore store, IReadOnlyList<string> sources,
        string folder, CancellationToken token)
    {
        var taken = (await store.ListAsync(folder, token).ConfigureAwait(false)).Select(e => e.Name).ToHashSet(store.NameComparer);
        var (moved, rest) = (new List<string>(), new List<string>());
        foreach (var source in sources)
        {
            var name = source[(source.LastIndexOf('/') + 1)..];
            var target = store.Combine(folder, name);
            if (target == source) continue;
            if (taken.Contains(name) || (folder + "/").StartsWith(source + "/", StringComparison.Ordinal))
            {
                rest.Add(source);
                continue;
            }
            await store.RenameAsync(source, target, token).ConfigureAwait(false);
            taken.Add(name);
            moved.Add(source);
        }
        return (moved, rest);
    }

    /// <summary>Premenuje položky v priečinku, aj keď si názvy medzi sebou vymenia. Inú existujúcu položku neprepíše.</summary>
    public static async Task RenameAsync(IFileStore store, string folder, IReadOnlyList<(string From, string To)> names, CancellationToken token)
    {
        var sources = names.Select(n => n.From).ToHashSet(StringComparer.Ordinal);
        var taken = (await store.ListAsync(folder, token).ConfigureAwait(false)).Select(e => e.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var (_, to) in names)
        {
            if (to.Length == 0 || to is "." or ".." || to.Contains('/')) throw new IOException(F("Názov „{0}“ sa nedá použiť.", to));
            if (taken.Contains(to) && !sources.Contains(to)) throw new IOException(F("Položka „{0}“ už v priečinku je.", to));
        }
        if (!names.Any(n => sources.Contains(n.To)))
        {
            foreach (var (from, to) in names) await store.RenameAsync(store.Combine(folder, from), store.Combine(folder, to), token).ConfigureAwait(false);
            return;
        }
        // Výmena názvov (A→B, B→A): najprv dočasné názvy. Pri chybe sa položky, ktoré ešte nemajú nový názov, vrátia na pôvodný.
        var prefix = ".finder-rename-" + Guid.NewGuid().ToString("N")[..8] + "-";
        var temporary = new Dictionary<int, string>();
        try
        {
            for (var i = 0; i < names.Count; i++)
            {
                var name = store.Combine(folder, prefix + i);
                await store.RenameAsync(store.Combine(folder, names[i].From), name, token).ConfigureAwait(false);
                temporary[i] = name;
            }
            for (var i = 0; i < names.Count; i++)
            {
                await store.RenameAsync(temporary[i], store.Combine(folder, names[i].To), token).ConfigureAwait(false);
                temporary.Remove(i);
            }
        }
        catch
        {
            foreach (var (i, name) in temporary)
            {
                try
                {
                    await store.RenameAsync(name, store.Combine(folder, names[i].From), CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
                {
                }
            }
            throw;
        }
    }

    /// <summary>„názov (2).txt" ako v Prieskumníkovi.</summary>
    public static string UniqueName(string name, bool isDirectory, Func<string, bool> exists)
    {
        if (!exists(name)) return name;
        var extension = isDirectory ? "" : Path.GetExtension(name);
        var stem = name[..^extension.Length];
        if (stem.Length == 0) (stem, extension) = (name, "");
        for (var i = 2; ; i++)
        {
            var candidate = $"{stem} ({i}){extension}";
            if (!exists(candidate)) return candidate;
        }
    }

    public static bool SameStore(IFileStore a, IFileStore b) =>
        ReferenceEquals(a, b) || a is RemoteStore x && b is RemoteStore y && x.Address == y.Address;

    private sealed class Relay(Action<long> report) : IProgress<long>
    {
        public void Report(long value) => report(value);
    }
}
