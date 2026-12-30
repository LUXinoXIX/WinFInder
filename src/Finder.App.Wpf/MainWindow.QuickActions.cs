using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Finder.Core.Archives;
using Finder.Core.Models;
using Finder.Core.Operations;
using Finder.Shell;
using Path = System.IO.Path;

namespace FinderApp;

/// <summary>
/// Rýchle akcie s obrázkami (otočiť, previesť, zmenšiť, PDF) a archívy (rozbaliť, zabaliť do 7z a TAR).
/// Všetko okrem otočenia vytvorí nový súbor vedľa pôvodného; všetko okrem rozbalenia sa dá vrátiť cez Ctrl+Z.
/// </summary>
public partial class MainWindow
{
    internal static string AppName => AppTitle;

    // ---------------------------------------------------------------- Rýchle akcie

    /// <summary>Podmenu „Rýchle akcie", ak sú všetky vybrané položky obrázky na disku; inak null.</summary>
    private MenuItem? QuickActionsSubmenu(IReadOnlyList<FileSystemItem> items) => Submenu(T("Rýchle akcie"), "\uE945", QuickActionItems(items));

    private static MenuItem? Submenu(string title, string glyph, IReadOnlyList<Control> entries)
    {
        if (entries.Count == 0) return null;
        var menu = Item(title, null, null, glyph);
        foreach (var entry in entries) menu.Items.Add(entry);
        return menu;
    }

    /// <summary>Sú všetky vybrané položky obrázky? Len podľa názvu a cesty (volá sa pri každej zmene výberu, na disk nesiaha).</summary>
    private static bool OffersQuickActions(IReadOnlyList<FileSystemItem> items) =>
        items.Count > 0 && items.All(i => !i.IsDirectory && ImageActions.Extensions.Contains(Path.GetExtension(i.Name))
            && IsRealFolderPath(i.FullPath) && !VirtualFolderProvider.IsInRecycleBin(i.FullPath));

    /// <summary>Položky ponuky Rýchle akcie pre vybrané súbory (pravý klik, panel náhľadu, lišta). Prázdne, ak to nie sú obrázky na disku.</summary>
    private IReadOnlyList<Control> QuickActionItems(IReadOnlyList<FileSystemItem> items)
    {
        if (!OffersQuickActions(items) || !items.All(IsRealFile)) return [];
        var paths = InDisplayOrder(items).Select(i => i.FullPath).ToList();
        var entries = new List<Control>();

        if (paths.All(p => ImageActions.Rotatable.Contains(Path.GetExtension(p))))
        {
            var left = Item(T("Otočiť doľava"), null, () => _ = RotateAsync(paths, clockwise: false), "\uE7AD");
            if (left.Icon is TextBlock icon)
            {
                icon.RenderTransformOrigin = new Point(0.5, 0.5);
                icon.RenderTransform = new ScaleTransform(-1, 1);
            }
            entries.Add(left);
            entries.Add(Item(T("Otočiť doprava"), null, () => _ = RotateAsync(paths, clockwise: true), "\uE7AD"));
            entries.Add(new Separator());
        }

        var toJpeg = paths.Where(p => !ImageActions.IsJpegName(p)).ToList();
        var toPng = paths.Where(p => !Path.GetExtension(p).Equals(".png", StringComparison.OrdinalIgnoreCase)).ToList();
        if (toJpeg.Count > 0) entries.Add(Item(T("Previesť na JPG"), null, () => _ = ConvertAsync(toJpeg, _ => true), "\uE91B"));
        if (toPng.Count > 0) entries.Add(Item(T("Previesť na PNG"), null, () => _ = ConvertAsync(toPng, _ => false), "\uE91B"));
        var resize = Item(T("Zmenšiť kópiu"), null, null, "\uE73F");
        foreach (var (title, side) in new[] { (T("Veľká (2048 px)"), 2048), (T("Stredná (1280 px)"), 1280), (T("Malá (640 px)"), 640) })
            resize.Items.Add(Item(title, null, () => _ = ConvertAsync(paths, KeepsJpeg, side)));
        entries.Add(resize);
        entries.Add(new Separator());
        entries.Add(Item(paths.Count == 1 ? T("Vytvoriť PDF") : F("Vytvoriť jedno PDF ({0})", ItemCount(paths.Count)), null, () => _ = CreatePdfAsync(paths), "\uEA90"));
        return entries;
    }

    /// <summary>„Rýchle akcie ▾" v paneli náhľadu: tá istá ponuka ako pri pravom kliknutí.</summary>
    private void OnPreviewActionsClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = PreviewActionsButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var entry in QuickActionItems(SelectedItems)) menu.Items.Add(entry);
        if (menu.Items.Count > 0) menu.IsOpen = true;
    }

    /// <summary>Zmenšená kópia ostane PNG, ak originál môže mať priehľadnosť; fotky (JPG, HEIC…) sú JPG.</summary>
    private static bool KeepsJpeg(string path) => Path.GetExtension(path).ToLowerInvariant() is not (".png" or ".gif" or ".bmp");

    /// <summary>Skutočný súbor na disku (nie v Koši ani vnútri archívu).</summary>
    private static bool IsRealFile(FileSystemItem item) =>
        IsRealFolderPath(item.FullPath) && !VirtualFolderProvider.IsInRecycleBin(item.FullPath) && File.Exists(item.FullPath);

    /// <summary>Poradie strán PDF ako v okne, nie podľa toho, v akom poradí používateľ klikal.</summary>
    private IReadOnlyList<FileSystemItem> InDisplayOrder(IReadOnlyList<FileSystemItem> items)
    {
        if (items.Count < 2) return items;
        var shown = _searchActive ? _searchResults.ToList() : _nav.Columns.FirstOrDefault(c => c.Items.Contains(items[0]))?.Items.ToList();
        return shown is null ? items : items.OrderBy(shown.IndexOf).ToList();
    }

    private async Task RotateAsync(IReadOnlyList<string> paths, bool clockwise)
    {
        if (paths.Any(p => InArchive(p, isFolder: false))) return;
        var done = new List<string>();
        await RunShellAsync(async () =>
        {
            foreach (var path in paths)
            {
                await ImageActions.RotateAsync(path, clockwise);
                done.Add(path);
            }
            return true;
        });
        _undo.Push(new Rotated(done, clockwise));
    }

    private Task ConvertAsync(IReadOnlyList<string> paths, Func<string, bool> jpeg, int? maxSide = null) =>
        CreateFilesAsync(maxSide is null ? T("Previesť") : T("Zmenšiť kópiu"), T("Prevádzajú sa obrázky…"), percent: true, async (created, progress, token) =>
        {
            for (var i = 0; i < paths.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                progress.Report((double)i / paths.Count);
                if (await ImageActions.ConvertAsync(paths[i], jpeg(paths[i]), maxSide, token) is { } copy) created.Add(copy);
            }
            if (created.Count == 0) throw new IOException(F("Obrázok je už menší ako {0} px, kópia sa nevytvorila.", maxSide));
        });

    private Task CreatePdfAsync(IReadOnlyList<string> paths) =>
        CreateFilesAsync(T("Vytvoriť PDF"), T("Vytvára sa PDF…"), percent: true, async (created, progress, token) =>
            created.Add(await ImageActions.CreatePdfAsync(paths, progress, token)));

    // ---------------------------------------------------------------- balenie

    /// <summary>„Komprimovať inak": 7z, TAR.GZ, TAR (ZIP má vlastnú položku). Null pri virtuálnych miestach.</summary>
    private MenuItem? PackSubmenu(IReadOnlyList<FileSystemItem> items) => Submenu(T("Komprimovať inak"), "\uF012", PackItems(items));

    /// <summary>Celá ponuka Archív pre lištu: Rozbaliť sem (jeden archív), ZIP, 7z, TAR.GZ, TAR. Prázdna, ak sa nedá nič.</summary>
    private IReadOnlyList<Control> ArchiveItems(IReadOnlyList<FileSystemItem> items)
    {
        var pack = PackItems(items);
        if (pack.Count == 0) return [];
        var entries = new List<Control>();
        if (items.Count == 1 && IsArchive(items[0]))
        {
            entries.Add(Item(T("Rozbaliť sem"), null, () => _ = ExtractArchiveAsync(items[0]), "\uE8B7"));
            entries.Add(new Separator());
        }
        entries.Add(Item(T("Komprimovať do ZIP"), null, () => _ = CompressAsync(items), "\uF012"));
        entries.AddRange(pack);
        return entries;
    }

    private IReadOnlyList<Control> PackItems(IReadOnlyList<FileSystemItem> items)
    {
        if (items.Count == 0 || items.Any(i => i.IsDevice || !IsRealFolderPath(i.FullPath) || Path.GetDirectoryName(i.FullPath) is null)) return [];
        return
        [
            Item(T("7z (najmenší, pomalší)"), null, () => _ = PackAsync(items, PackFormat.SevenZip)),
            Item(T("TAR.GZ (Linux, Mac)"), null, () => _ = PackAsync(items, PackFormat.TarGz)),
            Item(T("TAR (bez kompresie)"), null, () => _ = PackAsync(items, PackFormat.Tar)),
        ];
    }

    private Task PackAsync(IReadOnlyList<FileSystemItem> items, PackFormat format)
    {
        if (items.Any(i => InArchive(i.FullPath, isFolder: false))) return Task.CompletedTask;
        var paths = items.Select(i => i.FullPath).ToList();
        return CreateFilesAsync(T("Komprimovať"), T("Vytvára sa archív…"), percent: true, async (created, progress, token) =>
            created.Add(await ArchivePacker.PackAsync(paths, format, progress, token)));
    }

    /// <summary>
    /// Práca, ktorá vytvorí nové súbory: postup so Zrušiť, chyba v hlásení, zápis pre Späť a výber výsledku.
    /// Čo vzniklo pred chybou alebo zrušením, ostane a dá sa vrátiť.
    /// </summary>
    private async Task CreateFilesAsync(string verb, string text, bool percent, Func<List<string>, IProgress<double>, CancellationToken, Task> work)
    {
        var created = new List<string>();
        string? error = null;
        try
        {
            await ProgressDialog.RunAsync(this, text, percent, async (progress, token) =>
            {
                await work(created, progress, token);
                return true;
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or ArgumentException or NotSupportedException or InvalidOperationException)
        {
            error = ex.Message;
        }
        _undo.Push(new Created(created, verb));
        if (created.Count > 0) await SelectByNameAsync(Path.GetDirectoryName(created[^1])!, Path.GetFileName(created[^1]), rename: false);
        if (error is not null) ShowError(error);
    }

    // ---------------------------------------------------------------- rozbalenie

    private static bool IsArchive(FileSystemItem item) =>
        !item.IsDirectory && ArchiveFormats.IsArchive(item.Name) && File.Exists(item.FullPath);

    /// <summary>Rozbalí archív vedľa neho (mimo UI vlákna) a vyberie nový priečinok, ako Archive Utility na Macu.</summary>
    private async Task ExtractArchiveAsync(FileSystemItem item)
    {
        var skipped = 0;
        var folder = await WithPasswordAsync(item.Name, F("Rozbaľuje sa „{0}“…", item.Name),
            (password, token) => ZipExtractor.ExtractAsync(item.FullPath, password, n => skipped = n, token));
        if (folder is null) return;
        await SelectByNameAsync(Path.GetDirectoryName(item.FullPath)!, Path.GetFileName(folder), rename: false);
        if (skipped > 0) ShowError(F("Rozbalené. Vynechané odkazy, ktoré vedú mimo archívu alebo na priečinok: {0}", skipped));
    }

    /// <summary>Súbor vnútri archívu: dočasná kópia otvorená v jeho programe.</summary>
    private async Task OpenFromArchiveAsync(FileSystemItem item)
    {
        var temp = await WithPasswordAsync(item.Name, F("Rozbaľuje sa „{0}“…", item.Name),
            (password, token) => ZipFolderProvider.ExtractAsync(item.FullPath, Path.Combine(Path.GetTempPath(), "FinderForWindows", "zip"), null, password, token));
        if (temp is not null && await OpenFile(item with { FullPath = temp })) RecordFileOpened(item.FullPath, temp);
    }

    /// <summary>Rozbalenie s postupom; pri chránenom archíve sa spýta na heslo (aj opakovane). Null = zrušené alebo chyba.</summary>
    private async Task<string?> WithPasswordAsync(string name, string text, Func<string?, CancellationToken, Task<string>> work)
    {
        string? password = null;
        while (true)
        {
            try
            {
                return await ProgressDialog.RunAsync(this, text, percent: false, (_, token) => work(password, token));
            }
            catch (ArchivePasswordException ex) when (App.Options.ScreenshotPath is null)
            {
                password = PasswordDialog.Ask(this, name, ex.WrongPassword);
                if (password is null) return null;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException)
            {
                ShowError(F("„{0}“ sa nepodarilo rozbaliť: {1}", name, ex.Message));
                return null;
            }
        }
    }
}
