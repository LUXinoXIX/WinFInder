using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Finder.Core.Models;
using Finder.Core.Operations;
using Finder.Shell;
using Path = System.IO.Path;

namespace FinderApp;

/// <summary>
/// Doplnky kontextového menu: „Otvoriť v termináli" (Windows Terminal, PowerShell, príkazový riadok, aj ako správca)
/// a „Kopírovať do" / „Presunúť do" (naposledy použité ciele, obľúbené, vybrať priečinok). Kopírovanie a presun
/// cez IFileOperation ako pri vkladaní, s možnosťou Späť.
/// </summary>
public partial class MainWindow
{
    // ---------------------------------------------------------------- terminál

    /// <summary>Podmenu „Otvoriť v termináli" pre priečinok (pri súbore jeho priečinok). Null pre virtuálne miesta.</summary>
    private MenuItem? TerminalSubmenu(string folder)
    {
        if (!IsRealFolderPath(folder)) return null;
        var menu = Item(T("Otvoriť v termináli"), null, null, "\uE756");
        if (WindowsTerminal is { } wt)
            menu.Items.Add(Item("Windows Terminal", null, () => StartTerminal(folder, wt, $"-d \"{TerminalDir(folder)}\"", admin: false)));
        menu.Items.Add(Item("PowerShell", null, () => StartTerminal(folder, PowerShell, "-NoExit", admin: false)));
        menu.Items.Add(Item(T("Príkazový riadok"), null, () => StartTerminal(folder, "cmd.exe", null, admin: false)));
        menu.Items.Add(new Separator());
        // Ako správca: Windows spustí proces v System32, preto sa priečinok nastaví príkazom.
        menu.Items.Add(Item(T("PowerShell ako správca"), null, () => StartTerminal(folder, PowerShell,
            $"-NoExit -Command \"Set-Location -LiteralPath '{folder.Replace("'", "''")}'\"", admin: true), "\uE7EF"));
        menu.Items.Add(Item(T("Príkazový riadok ako správca"), null, () => StartTerminal(folder, "cmd.exe",
            $"/k cd /d \"{TerminalDir(folder)}\"", admin: true), "\uE7EF"));
        return menu;
    }

    private static bool IsRealFolderPath(string folder) =>
        Path.IsPathFullyQualified(folder) && !folder.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) && !folder.StartsWith("::");

    /// <summary>Bez koncového „\" (inak by v úvodzovkách escapoval úvodzovku); koreň disku ako „C:\.".</summary>
    private static string TerminalDir(string folder)
    {
        var trimmed = folder.TrimEnd('\\');
        return trimmed.EndsWith(':') ? trimmed + "\\." : trimmed;
    }

    private static string? WindowsTerminal
    {
        get
        {
            var alias = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "wt.exe");
            return File.Exists(alias) ? alias : null;
        }
    }

    /// <summary>PowerShell 7 (pwsh), ak je nainštalovaný, inak Windows PowerShell.</summary>
    private static string PowerShell
    {
        get
        {
            var pwsh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerShell", "7", "pwsh.exe");
            return File.Exists(pwsh) ? pwsh : "powershell.exe";
        }
    }

    private void StartTerminal(string folder, string program, string? arguments, bool admin)
    {
        _ = Task.Run(() =>
        {
            if (!Directory.Exists(folder))
            {
                Dispatcher.Invoke(() => ShowError(T("Tento priečinok sa nedá otvoriť v termináli.")));
                return;
            }
            // Ako pri otváraní súborov: ShellExecuteEx s povoleným UI (výzva UAC pri „ako správca").
            var error = ShellLaunch.Open(IntPtr.Zero, program, admin ? "runas" : null, arguments, folder);
            if (error is 0 or ShellLaunch.ErrorCancelled) return;   // 1223 = používateľ zrušil otázku UAC
            var message = new Win32Exception(error).Message;
            Dispatcher.Invoke(() => ShowError(message));
        });
    }

    // ---------------------------------------------------------------- Kopírovať do / Presunúť do

    /// <summary>Položky „Kopírovať do ›" a „Presunúť do ›" pre vybrané súbory a priečinky.</summary>
    private IEnumerable<MenuItem> CopyMoveSubmenus(IReadOnlyList<FileSystemItem> items)
    {
        if (items.Count == 0 || items.Any(i => !IsRealFolderPath(i.FullPath) && !Finder.Core.Remote.RemotePath.IsRemote(i.FullPath))) yield break;
        yield return DestinationSubmenu(T("Kopírovať do"), "\uF413", items, move: false);
        yield return DestinationSubmenu(T("Presunúť do"), "\uE8DE", items, move: true);
    }

    private MenuItem DestinationSubmenu(string header, string glyph, IReadOnlyList<FileSystemItem> items, bool move)
    {
        var menu = Item(header, null, null, glyph);
        var sources = items.Select(i => Path.GetDirectoryName(i.FullPath) ?? "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddTarget(string folder, string title, string? glyphText, string? tooltip = null)
        {
            var key = RecentDestinations.Normalize(folder);
            if (!seen.Add(key)) return;
            // Do priečinka, kde položky už sú, nemá presun zmysel; do seba samého ani kopírovanie.
            if (move && sources.Count == 1 && string.Equals(RecentDestinations.Normalize(sources[0]), key, StringComparison.OrdinalIgnoreCase)) return;
            if (items.Any(i => i.IsDirectory && string.Equals(RecentDestinations.Normalize(i.FullPath), key, StringComparison.OrdinalIgnoreCase))) return;
            var entry = Item(title, null, () => _ = CopyMoveToAsync(items, folder, move), glyphText);
            entry.ToolTip = tooltip ?? Finder.Core.Remote.RemotePath.Display(folder);
            menu.Items.Add(entry);
        }

        var recent = App.Settings.RecentDestinations;
        foreach (var folder in recent)
            AddTarget(folder, FavoriteLook(folder).Title, "\uE81C");
        var before = menu.Items.Count;
        if (before > 0) menu.Items.Add(new Separator());

        var recentFolder = KnownFolders.GetPath(KnownFolders.Recent);
        foreach (var folder in App.Settings.Favorites ?? DefaultFavorites())
        {
            if (!IsRealFolderPath(folder) || (recentFolder is not null && string.Equals(RecentDestinations.Normalize(recentFolder), RecentDestinations.Normalize(folder), StringComparison.OrdinalIgnoreCase)))
                continue;
            if (string.Equals(RecentDestinations.Normalize(folder), RecentDestinations.Normalize(Environment.GetFolderPath(Environment.SpecialFolder.Recent)), StringComparison.OrdinalIgnoreCase))
                continue;
            var (favGlyph, title) = FavoriteLook(folder);
            AddTarget(folder, title, favGlyph);
        }
        foreach (var server in SidebarServers()) AddTarget(server.Path, server.Title, server.Glyph);
        if (menu.Items.Count > 0 && menu.Items[^1] is not Separator) menu.Items.Add(new Separator());
        menu.Items.Add(Item(T("Vybrať priečinok…"), null, () => ChooseDestination(items, move), "\uE8DA"));
        return menu;
    }

    private void ChooseDestination(IReadOnlyList<FileSystemItem> items, bool move)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = move ? T("Presunúť do priečinka") : T("Kopírovať do priečinka"),
            InitialDirectory = App.Settings.RecentDestinations.Append(_nav.CurrentPath).FirstOrDefault(p => p is not null && IsRealFolderPath(p)),
        };
        if (dialog.ShowDialog(this) == true) _ = CopyMoveToAsync(items, dialog.FolderName, move);
    }

    private async Task CopyMoveToAsync(IReadOnlyList<FileSystemItem> items, string folder, bool move)
    {
        if (items.Any(i => InArchive(i.FullPath, i.IsDirectory)) || InArchive(folder, isFolder: true)) return;
        var paths = items.Select(i => i.FullPath).ToList();
        if (move) await MoveIntoAsync(paths, folder);
        else await CopyIntoAsync(paths, folder);
        App.Settings.RecentDestinations = RecentDestinations.Add(App.Settings.RecentDestinations, folder);
        App.Settings.Save();
    }
}

/// <summary>Screenshot kontextového menu (--context-menu): okno + menu + otvorené podmenu v jednom obrázku.</summary>
public partial class MainWindow
{
    private async Task SaveContextMenuScreenshotAsync(string submenuHeader, string path)
    {
        try
        {
            await RenderContextMenuAsync(submenuHeader, path);
        }
        finally
        {
            Application.Current.Shutdown();
        }
    }

    /// <summary>Screenshot tooltipu položky bočného panela (--tooltip), napr. cesta sieťovej jednotky.</summary>
    private async Task SaveToolTipScreenshotAsync(string text, string path)
    {
        try
        {
            await Task.Delay(2500);
            var button = Descendants(SidebarPanel).OfType<Button>().FirstOrDefault(b => Equals(b.ToolTip, text));
            if (button is null) return;
            var tip = new ToolTip { Content = text, PlacementTarget = button, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, HorizontalOffset = 40 };
            button.ToolTip = tip;
            tip.IsOpen = true;
            await Task.Delay(800);
            await ComposeScreenshotAsync(path, tip);
        }
        finally
        {
            Application.Current.Shutdown();
        }
    }

    private async Task RenderContextMenuAsync(string submenuHeader, string path)
    {
        await Task.Delay(2500);
        if (submenuHeader.StartsWith("tool:", StringComparison.Ordinal))
        {
            // --context-menu "tool:Plochy": ponuka tlačidla druhého riadka lišty (s --more).
            if (_moreButtons.FirstOrDefault(b => b.Tool.Name == submenuHeader[5..]).Button is not { } tool) return;
            tool.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await Task.Delay(800);
            if (_toolMenu is not null) await ComposeScreenshotAsync(path, _toolMenu);
            return;
        }
        if (submenuHeader.StartsWith("sidebar:", StringComparison.Ordinal))
        {
            // --context-menu "sidebar:USB disk (E:)": kontextové menu položky ľavého panela.
            var title = submenuHeader[8..];
            var entry = Descendants(SidebarPanel).OfType<Button>().FirstOrDefault(b =>
                b.ContextMenu is not null && Descendants(b).OfType<TextBlock>().Any(t => t.Text.Contains(title, StringComparison.Ordinal)));
            if (entry?.ContextMenu is not { } entryMenu) return;
            entryMenu.PlacementTarget = entry;
            entryMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            entryMenu.HorizontalOffset = 60;
            entryMenu.IsOpen = true;
            await Task.Delay(800);
            await ComposeScreenshotAsync(path, entryMenu);
            return;
        }
        var items = SelectedItems;
        if (items.Count == 0) return;
        var menu = items.Count > 1 ? BuildMultiMenu(items) : BuildItemMenu(items[0], Path.GetDirectoryName(items[0].FullPath) ?? "");
        menu.PlacementTarget = RootGrid;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Relative;
        menu.HorizontalOffset = 560;
        menu.VerticalOffset = 120;
        menu.IsOpen = true;
        await Task.Delay(800);
        var parent = menu.Items.OfType<MenuItem>().FirstOrDefault(m => Equals(m.Header, T(submenuHeader)) || Equals(m.Header, submenuHeader));
        System.Windows.Controls.Primitives.Popup? popup = null;
        if (parent is not null)
        {
            parent.IsSubmenuOpen = true;
            await Task.Delay(800);
            popup = parent.Template.FindName("PART_Popup", parent) as System.Windows.Controls.Primitives.Popup;
        }

        await ComposeScreenshotAsync(path, menu, popup?.Child as FrameworkElement);
        menu.IsOpen = false;
    }

    /// <summary>Okno a nad ním vyskakovacie prvky (menu, podmenu, tooltip) do jedného obrázka.</summary>
    private async Task ComposeScreenshotAsync(string path, params FrameworkElement?[] overlays)
    {
        const double scale = 2.0;
        var size = new Size(RootBorder.Width, RootBorder.Height);
        System.Windows.Media.Imaging.RenderTargetBitmap Render(FrameworkElement element)
        {
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
                Math.Max(1, (int)Math.Ceiling(element.ActualWidth * scale)), Math.Max(1, (int)Math.Ceiling(element.ActualHeight * scale)),
                96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(element);
            return bitmap;
        }
        Point Offset(FrameworkElement element)
        {
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX;
            var a = element.PointToScreen(new Point(0, 0));
            var b = RootGrid.PointToScreen(new Point(0, 0));
            // Sprava doľava je bod (0, 0) prvku vpravo hore.
            var x = Loc.IsRightToLeft ? size.Width + (a.X - b.X) / dpi - element.ActualWidth : (a.X - b.X) / dpi;
            return new Point(x, (a.Y - b.Y) / dpi);
        }

        var visual = new System.Windows.Media.DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            // Obsah okna sa pri RTL vykreslí zrkadlovo, treba ho prevrátiť späť (ako v SaveScreenshotAsync); ponuka nie.
            System.Windows.Media.Imaging.BitmapSource back = Render(RootGrid);
            if (Loc.IsRightToLeft) back = new System.Windows.Media.Imaging.TransformedBitmap(back, new System.Windows.Media.ScaleTransform(-1, 1));
            dc.DrawImage(back, new Rect(size));
            foreach (var overlay in overlays)
                if (overlay is { IsVisible: true, ActualWidth: > 0 })
                    dc.DrawImage(Render(overlay), new Rect(Offset(overlay), new Size(overlay.ActualWidth, overlay.ActualHeight)));
        }
        var result = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(size.Width * scale), (int)(size.Height * scale),
            96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
        result.Render(visual);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(result));
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await using var stream = File.Create(full);
        encoder.Save(stream);
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }
}
