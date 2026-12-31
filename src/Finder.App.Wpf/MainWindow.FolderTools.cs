using System.IO;
using System.Windows;
using Finder.Core.Models;
using Finder.Core.Operations;
using Finder.Shell;

namespace FinderApp;

/// <summary>Duplikáty a Porovnať priečinky: otvorenie okien a operácie so súbormi, ktoré si z nich používateľ vyžiada.</summary>
public partial class MainWindow
{
    private void RevealFromTool(FileSystemItem item)
    {
        RevealInFolder(item);
        Activate();
    }

    private DuplicatesWindow? ShowDuplicates(string? folder = null)
    {
        if ((folder ?? DiskUsageTarget) is not { } path || (folder is null && InArchive(path, isFolder: true))) return null;
        var window = new DuplicatesWindow(this, path, RevealFromTool, paths => DeleteAsync(paths.Select(p =>
            new FileSystemItem(Path.GetFileName(p), p, false, 0, DateTimeOffset.MinValue)).ToList()));
        window.Show();
        return window;
    }

    /// <summary>Dva vybrané priečinky, inak priečinky v dvoch paneloch, inak otvorený priečinok a druhý sa vyberie v dialógu.</summary>
    private void ShowCompare()
    {
        string? left, right = null;
        if (SelectedItems is [{ IsDirectory: true } a, { IsDirectory: true } b]) (left, right) = (a.FullPath, b.FullPath);
        else if (_tab.Right is { } pane) (left, right) = (_tab.Left.Nav.CurrentPath, pane.Nav.CurrentPath);
        else left = DiskUsageTarget;
        if (left is null || !IsRealFolderPath(left)) (left, right) = (DiskUsageTarget, null);   // v jednom paneli je server alebo virtuálne miesto
        if (left is null) return;
        if (right is null || !IsRealFolderPath(right) || SamePath(left, right))
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = F("S čím porovnať „{0}“", Path.GetFileName(left.TrimEnd('\\'))) };
            if (dialog.ShowDialog(this) != true) return;
            right = dialog.FolderName;
        }
        ShowCompare(left, right);
    }

    private CompareWindow? ShowCompare(string left, string right)
    {
        if (SamePath(left, right) || InArchive(left, isFolder: true) || InArchive(right, isFolder: true)) return null;
        var window = new CompareWindow(this, left, right, RevealFromTool, CopyAcrossAsync);
        window.Show();
        return window;
    }

    /// <summary>Kópia do viacerých priečinkov naraz: jeden postup, jedna otázka Windowsu na prepísanie, jedno Späť (vráti nové položky).</summary>
    private async Task CopyAcrossAsync(IReadOnlyList<(string Path, string Folder, string Name)> items)
    {
        var added = await Task.Run(() => items.Select(i => Path.Combine(i.Folder, i.Name)).Where(p => !Path.Exists(p)).ToList());
        await RunShellAsync(() => ShellOperations.CopyAsAsync(Hwnd, items));
        var created = await Task.Run(() => added.Where(Path.Exists).ToList());
        if (created.Count > 0) _undo.Push(new Created(created, T("Kopírovať")));
    }
}
