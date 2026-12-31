using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Finder.Core.Navigation;
using Finder.Shell;

namespace FinderApp;

/// <summary>
/// Ľavý panel: vysunutie USB disku / karty / DVD (tlačidlo ⏏ ako vo Finderi a položka „Vysunúť" v kontextovom menu),
/// pripojenie sieťovej jednotky (systémový dialóg) a jej odpojenie. Pred vysunutím či odpojením Finder z jednotky
/// odíde vo všetkých oknách a kartách, aby ju sám nedržal otvorenú.
/// </summary>
public partial class MainWindow
{
    private const string EjectGlyph = "\u23CF";

    /// <summary>Koreň jednotky s písmenom (E:\, T:\), aj pri ukážkových jednotkách v CI (tie majú koreň v tooltipe).</summary>
    private static string? DriveLetterRoot(SidebarDrive drive)
    {
        foreach (var candidate in new[] { drive.Path, drive.ToolTip })
            if (candidate is { Length: >= 2 } c && char.IsLetter(c[0]) && c[1] == ':' && c.TrimEnd('\\').Length == 2) return c[..2] + "\\";
        // Ukážková sieťová jednotka v CI: písmeno len v názve „nav_objednavky (T:)".
        return Regex.Match(drive.Title, @"\(([A-Za-z]):\)") is { Success: true } m ? m.Groups[1].Value + ":\\" : null;
    }

    private Button EjectButton(string toolTip, Action action)
    {
        var button = new Button
        {
            Style = (Style)FindResource("FlatButton"),
            Content = new TextBlock { Text = EjectGlyph, FontFamily = new FontFamily("Segoe UI Symbol"), FontSize = 12 },
            ToolTip = toolTip,
            Width = 22,
            Height = 22,
            Padding = new Thickness(0),
            Margin = new Thickness(4, 0, -6, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        button.SetResourceReference(Control.ForegroundProperty, "FinderSidebarIconBrush");
        AutomationPropertiesHelper.SetName(button, toolTip);
        button.Click += (_, e) =>
        {
            e.Handled = true;   // neotvárať jednotku (klik patrí len tlačidlu)
            action();
        };
        return button;
    }

    private static void ShowTrailingOnHover(Button entry)
    {
        if (entry.Content is not DockPanel { Children.Count: > 1 } panel || panel.Children[0] is not FrameworkElement trailing) return;
        trailing.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding(nameof(IsMouseOver))
        {
            Source = entry,
            Converter = new BooleanToVisibilityConverter(),
        });
    }

    /// <summary>Položka menu s ikonou ⏏ (Segoe Fluent Icons ju nemá, preto Segoe UI Symbol).</summary>
    private static MenuItem EjectItem(Action action)
    {
        var item = Item(T("Vysunúť"), null, action);
        item.Icon = new TextBlock { Text = EjectGlyph, FontFamily = new FontFamily("Segoe UI Symbol"), FontSize = 13 };
        return item;
    }

    /// <summary>Kontextové menu jednotky v ľavom paneli.</summary>
    private void AddDriveMenu(Button button, string path, string? root, bool network)
    {
        var menu = new ContextMenu();
        menu.Items.Add(Item(T("Otvoriť na novej karte"), null, () => NewTab(path), "\uE8A7"));
        menu.Items.Add(Item(T("Vlastnosti"), "Alt+Enter", () => ShellOperations.ShowProperties(Hwnd, root ?? path), "\uE946"));
        menu.Items.Add(new Separator());
        if (!network && root is not null)
            menu.Items.Add(EjectItem(() => _ = EjectDriveAsync(root)));
        if (network && root is not null)
            menu.Items.Add(Item(T("Odpojiť sieťovú jednotku"), null, () => _ = DisconnectDriveAsync(root), "\uE8CD"));
        if (network) menu.Items.Add(Item(T("Pripojiť sieťovú jednotku…"), null, ConnectNetworkDrive, "\uE8CE"));
        if (network) menu.Items.Add(ConnectItem());
        button.ContextMenu = menu;
    }

    /// <summary>„Tento počítač" a „Sieť": pripojenie sieťovej jednotky.</summary>
    private void AddPlaceMenu(Button? button)
    {
        if (button?.DataContext is not string path) return;
        var menu = new ContextMenu();
        menu.Items.Add(Item(T("Otvoriť na novej karte"), null, () => NewTab(path), "\uE8A7"));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(T("Pripojiť sieťovú jednotku…"), null, ConnectNetworkDrive, "\uE8CE"));
        menu.Items.Add(ConnectItem());
        button.ContextMenu = menu;
    }

    /// <summary>Systémový dialóg „Pripojiť sieťovú jednotku" (ako v Prieskumníkovi); potom sa obnoví panel.</summary>
    private void ConnectNetworkDrive()
    {
        if (App.Options.DemoDrives) return;
        if (DriveActions.ShowConnectDialog(Hwnd)) RebuildSidebarEverywhere();
    }

    private async Task EjectDriveAsync(string root)
    {
        if (App.Options.DemoDrives) return;
        await LeaveDriveEverywhereAsync(root);
        var hwnd = Hwnd;
        try
        {
            // Hlásenie „Hardvér možno bezpečne odstrániť" alebo „Zariadenie sa používa" ukáže Windows sám.
            await ShellThread.Default.RunAsync(() =>
            {
                DriveActions.Eject(hwnd, root);
                return true;
            });
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            App.LogError(ex);
            MessageBox.Show(this, F("Jednotku {0} sa nepodarilo vysunúť.\n\n{1}", root, ex.Message), AppTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        await Task.Delay(800);
        RebuildSidebarEverywhere();
    }

    private async Task DisconnectDriveAsync(string root)
    {
        if (App.Options.DemoDrives) return;
        await LeaveDriveEverywhereAsync(root);
        var error = await Task.Run(() => DriveActions.Disconnect(root));
        if (error is DriveActions.ErrorOpenFiles or DriveActions.ErrorDeviceInUse)
        {
            var answer = MessageBox.Show(this,
                F("Na jednotke {0} sú otvorené súbory alebo ju používa iný program.\n\nOdpojiť ju aj tak? Neuložené zmeny v týchto súboroch sa môžu stratiť.", root),
                AppTitle, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes) return;
            error = await Task.Run(() => DriveActions.Disconnect(root, force: true));
        }
        if (error != 0)
        {
            var ex = new Win32Exception(error);
            App.LogError(new InvalidOperationException($"WNetCancelConnection2 „{root}“ zlyhalo ({error})", ex));
            MessageBox.Show(this, F("Jednotku {0} sa nepodarilo odpojiť.\n\n{1}", root, ex.Message), AppTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        RebuildSidebarEverywhere();
    }

    /// <summary>Karty a okná otvorené na jednotke prejdú do domovského priečinka (Finder ju inak drží a vysunutie zlyhá).</summary>
    private static async Task LeaveDriveEverywhereAsync(string root)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var tasks = new List<Task>();
        foreach (var window in Application.Current.Windows.OfType<MainWindow>())
        {
            if (window._searchActive) window.EndSearch(restoreFocus: false);
            foreach (var pane in window._tabs.Tabs.SelectMany(t => t.Panes))
            {
                if (pane.Nav.CurrentPath is not { } current || !IsSameOrInside(current, root)) continue;
                if (ReferenceEquals(pane, window._tab.Active)) window.Navigate(() => pane.Nav.OpenAsync(home));
                else tasks.Add(RunAsync(() => pane.Nav.OpenAsync(home)));
            }
        }
        await Task.WhenAll(tasks);
        await Task.Delay(300);   // sledovanie zmien starých stĺpcov sa zatvorí
    }

    private static void RebuildSidebarEverywhere()
    {
        foreach (var window in Application.Current.Windows.OfType<MainWindow>()) window.BuildSidebar();
    }
}
