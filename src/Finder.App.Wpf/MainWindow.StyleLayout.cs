using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using Finder.Core.Appearance;

namespace FinderApp;

/// <summary>
/// Rozloženie podľa štýlu vzhľadu (Nastavenia › Vzhľad), krok 2:
/// Finder hybrid = karty pod hornou lištou a tlačidlá okna v lište; Fluent = pozadie Mica od Windowsu 11 22H2.
/// Farby a rozmery štýlu nastavuje App.ApplyAppearance.
/// </summary>
public partial class MainWindow
{
    private bool _tabsBelowToolbar;
    private bool _mica;
    private Color? _compositionBackground;

    /// <summary>Karty nad lištou (Windows) alebo pod ňou (Finder hybrid). Volá sa pri štarte aj po zmene štýlu.</summary>
    internal void ApplyStyleLayout()
    {
        var below = AppearanceStyles.Get(App.Settings.AppearanceStyle).TabsBelowToolbar;
        if (below == _tabsBelowToolbar) return;
        _tabsBelowToolbar = below;

        Grid.SetRow(ToolbarPanel, below ? 0 : 1);
        Grid.SetRow(TabBar, below ? 1 : 0);
        RootGrid.RowDefinitions[0].Height = new GridLength(below ? 48 : 40);
        RootGrid.RowDefinitions[1].Height = new GridLength(below ? 36 : 48);

        // Lišta je teraz v pásme titulku (WindowChrome.CaptionHeight = 40): jej ovládacie prvky musia dostať klik,
        // prázdne miesto lišty (bez pozadia, pod ním RootGrid) ostáva na posúvanie okna. Vlastnosť sa dedí.
        WindowChrome.SetIsHitTestVisibleInChrome(ToolbarPanel, below);

        // Tlačidlá okna (minimalizovať, maximalizovať, zavrieť) idú s horným riadkom.
        var from = below ? (Panel)TabBarDock : ToolbarPanel;
        var to = below ? (Panel)ToolbarPanel : TabBarDock;
        from.Children.Remove(CaptionButtons);
        to.Children.Insert(0, CaptionButtons);
        DockPanel.SetDock(CaptionButtons, Dock.Right);
        CaptionButtons.VerticalAlignment = below ? VerticalAlignment.Top : VerticalAlignment.Stretch;
        CaptionButtons.Margin = below ? new Thickness(6, 0, -8, 0) : new Thickness(0);   // lišta má okraj 8, tlačidlá k hrane okna
        CaptionSpacer.Visibility = below ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// Pozadie Mica (štýl Fluent): systém ho kreslí pod priehľadné časti okna (lišty, ľavý panel, karty, cestná lišta);
    /// obsah a náhľad ostávajú nepriehľadné. Len Windows 11 22H2+ (build 22621) a nie pri screenshote, inak tónovaná farba štýlu.
    /// </summary>
    private void ApplyBackdrop(IntPtr handle)
    {
        var want = AppearanceStyles.Get(App.Settings.AppearanceStyle).Mica
                   && App.Options.ScreenshotPath is null
                   && Environment.OSVersion.Version.Build >= 22621;
        if (!want && !_mica) return;

        var type = want ? 2 : 0;   // DWMSBT_MAINWINDOW (Mica) : DWMSBT_AUTO
        var ok = DwmSetWindowAttribute(handle, 38 /* DWMWA_SYSTEMBACKDROP_TYPE */, ref type, sizeof(int)) == 0;
        var mica = want && ok;
        if (mica == _mica) return;
        _mica = mica;

        // Pri skle cez celé okno (GlassFrameThickness -1) kreslí Windows aj vlastné tlačidlá okna pod našimi
        // (hlásené: zdvojené −, □, ✕). Bez WS_SYSMENU ich nekreslí; minimalizovať / maximalizovať ostáva (WS_MINIMIZEBOX…).
        var style = GetWindowLong(handle, GwlStyle);
        var newStyle = mica ? style & ~WsSysMenu : style | WsSysMenu;
        if (newStyle != style)
        {
            SetWindowLong(handle, GwlStyle, newStyle);
            SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0, SwpFrameChanged | SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoActivate);
        }

        if (WindowChrome.GetWindowChrome(this) is { } chrome)
            chrome.GlassFrameThickness = mica ? new Thickness(-1) : new Thickness(0, 0, 0, 1);
        if (HwndSource.FromHwnd(handle) is { CompositionTarget: { } target })
        {
            _compositionBackground ??= target.BackgroundColor;
            target.BackgroundColor = mica ? Colors.Transparent : _compositionBackground.Value;
        }

        foreach (var element in new FrameworkElement[] { this, RootBorder, RootGrid, PathBarBorder })
        {
            var property = element switch
            {
                Control => Control.BackgroundProperty,
                Border => Border.BackgroundProperty,
                _ => Panel.BackgroundProperty,
            };
            if (mica) element.SetValue(property, Brushes.Transparent);
            else element.SetResourceReference(property, "FinderToolbarBrush");
        }
        // Ľavý panel a pruh kariet priehľadné len v tomto okne (zdroje okna majú prednosť pred zdrojmi aplikácie).
        foreach (var key in new[] { "FinderSidebarPanelBrush", "FinderTabBarBrush" })
        {
            if (mica) Resources[key] = Brushes.Transparent;
            else Resources.Remove(key);
        }
    }

    private const int GwlStyle = -16;
    private const int WsSysMenu = 0x00080000;
    private const uint SwpNoSize = 0x0001, SwpNoMove = 0x0002, SwpNoZOrder = 0x0004, SwpNoActivate = 0x0010, SwpFrameChanged = 0x0020;

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
}
