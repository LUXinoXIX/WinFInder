using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Finder.Shell;

namespace FinderApp;

/// <summary>
/// Nastavenia (dialóg v okne, rovnako ako O aplikácii): Finder namiesto Prieskumníka, história otvárania.
/// Zmena registrov je len pre aktuálneho používateľa a dá sa vrátiť tu, alebo skriptom „Vrátiť Prieskumníka.cmd".
/// </summary>
internal static class SettingsDialog
{
    public const string Tag = "settings";

    public static string LocalFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FinderForWindows");

    /// <param name="reveal">Ukáže súbor vo Finderi (záchranný skript).</param>
    public static void Show(Grid host, Action<string> reveal)
    {
        if (AboutDialog.IsOpen(host)) return;

        var overlay = new Grid { Tag = Tag, Background = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0)), Focusable = true };
        Grid.SetRowSpan(overlay, Math.Max(1, host.RowDefinitions.Count));
        Grid.SetColumnSpan(overlay, Math.Max(1, host.ColumnDefinitions.Count));
        Panel.SetZIndex(overlay, 1000);

        var card = new Border
        {
            Width = 440,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Effect = new DropShadowEffect { BlurRadius = 32, ShadowDepth = 8, Opacity = 0.3, Color = Colors.Black },
        };
        card.SetResourceReference(Border.BackgroundProperty, "FinderContentBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "FinderBorderBrush");
        card.MouseDown += (_, e) => e.Handled = true;
        var panel = new StackPanel { Margin = new Thickness(24, 22, 24, 20) };
        card.Child = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        if (host.ActualHeight > 0) card.MaxHeight = Math.Max(320, host.ActualHeight - 40);

        panel.Children.Add(Text(T("Nastavenia"), 17, FontWeights.SemiBold));

        // ---- Finder namiesto Prieskumníka
        var exe = Environment.ProcessPath ?? "";
        var replace = new CheckBox
        {
            Content = T("Otvárať priečinky vo Finderi namiesto Prieskumníka"),
            IsChecked = SafeIsEnabled(exe),
            Margin = new Thickness(0, 18, 0, 0),
            FontSize = 14,
        };
        replace.SetResourceReference(Control.ForegroundProperty, "FinderTextBrush");
        panel.Children.Add(replace);
        panel.Children.Add(Wrap(Text(
            T("Dvojklik na priečinok alebo disk (aj na ploche), Win+E a otvorenie priečinka z iných programov. Mení sa len pre vás, nie pre celý systém; panel úloh a plocha ostávajú. Vypnutím sa vráti Prieskumník."),
            12, FontWeights.Normal, secondary: true, top: 4, left: 22)));
        var status = Wrap(Text("", 12, FontWeights.Normal, secondary: true, top: 6, left: 22));
        status.Visibility = Visibility.Collapsed;
        panel.Children.Add(status);

        var rescue = new TextBlock { Margin = new Thickness(22, 6, 0, 0), FontSize = 12, TextWrapping = TextWrapping.Wrap };
        var rescueLink = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(T("Uložiť záchranný skript „Vrátiť Prieskumníka.cmd“")));
        rescueLink.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "FinderAccentBrush");
        rescueLink.Click += (_, _) =>
        {
            try
            {
                reveal(ExplorerIntegration.WriteRestoreScript(LocalFolder));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ShowStatus(status, F("Skript sa nepodarilo uložiť: {0}", ex.Message));
            }
        };
        rescue.Inlines.Add(rescueLink);
        panel.Children.Add(rescue);

        replace.Click += (_, _) =>
        {
            try
            {
                if (replace.IsChecked == true)
                {
                    ExplorerIntegration.Enable(exe);
                    ExplorerIntegration.WriteRestoreScript(LocalFolder);   // záchrana je pripravená vždy, keď je zapnuté
                    App.Settings.ReplaceExplorer = true;
                    ShowStatus(status, T("Zapnuté. Ak by niečo nefungovalo, spustite „Vrátiť Prieskumníka.cmd“ v %LOCALAPPDATA%\\FinderForWindows."));
                }
                else
                {
                    ExplorerIntegration.Disable();
                    App.Settings.ReplaceExplorer = false;
                    ShowStatus(status, T("Vypnuté. Priečinky sa znova otvárajú v Prieskumníkovi."));
                }
                App.Settings.Save();
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                replace.IsChecked = SafeIsEnabled(exe);
                ShowStatus(status, F("Nepodarilo sa zmeniť: {0}", ex.Message));
            }
        };

        var divider = new Border { Height = 1, Margin = new Thickness(0, 16, 0, 14) };
        divider.SetResourceReference(Border.BackgroundProperty, "FinderBorderBrush");
        panel.Children.Add(divider);

        // ---- Jazyk
        panel.Children.Add(Text(T("Jazyk"), 14, FontWeights.SemiBold));
        var language = new ComboBox { Margin = new Thickness(0, 8, 0, 0), FontSize = 13, MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Left };
        var windowsLanguage = Loc.NativeName(Loc.Resolve(null, System.Globalization.CultureInfo.CurrentUICulture));
        language.Items.Add(new ComboBoxItem { Content = F("Podľa Windowsu ({0})", windowsLanguage), Tag = "" });
        foreach (var code in Loc.Languages) language.Items.Add(new ComboBoxItem { Content = Loc.NativeName(code), Tag = code });
        language.SelectedIndex = App.Settings.Language is { } chosen && Loc.Languages.Contains(chosen) ? 1 + Loc.Languages.ToList().IndexOf(chosen) : 0;
        panel.Children.Add(language);
        var languageNote = Wrap(Text(T("Jazyk sa zmení po reštarte aplikácie."), 12, FontWeights.Normal, secondary: true, top: 4));
        languageNote.Visibility = Visibility.Collapsed;
        panel.Children.Add(languageNote);
        language.SelectionChanged += (_, _) =>
        {
            if (language.SelectedItem is not ComboBoxItem { Tag: string code }) return;
            App.Settings.Language = code.Length == 0 ? null : code;
            App.Settings.Save();
            languageNote.Visibility = Visibility.Visible;
        };

        var divider3 = new Border { Height = 1, Margin = new Thickness(0, 16, 0, 14) };
        divider3.SetResourceReference(Border.BackgroundProperty, "FinderBorderBrush");
        panel.Children.Add(divider3);

        // ---- Štýl vzhľadu (Finder.Core.Appearance): prepne sa hneď vo všetkých oknách
        panel.Children.Add(Text(T("Vzhľad"), 14, FontWeights.SemiBold));
        var appearance = new ComboBox { Margin = new Thickness(0, 8, 0, 0), FontSize = 13, MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Left };
        (string Title, string Id)[] looks =
        [
            (T("Klasický"), "classic"),
            (T("Fluent Mica"), "fluent"),
            (T("Finder hybrid"), "hybrid"),
            (T("Kompaktný"), "compact"),
        ];
        foreach (var l in looks) appearance.Items.Add(new ComboBoxItem { Content = l.Title, Tag = l.Id });
        var currentLook = Finder.Core.Appearance.AppearanceStyles.Get(App.Settings.AppearanceStyle).Id;
        appearance.SelectedIndex = Math.Max(0, Array.FindIndex(looks, l => l.Id == currentLook));
        panel.Children.Add(appearance);
        panel.Children.Add(Wrap(Text(
            T("Farby, výška riadkov a zaoblenia. Svetlá a tmavá téma sa prepína zvlášť."),
            12, FontWeights.Normal, secondary: true, top: 4)));
        appearance.SelectionChanged += (_, _) =>
        {
            if (appearance.SelectedItem is not ComboBoxItem { Tag: string id }) return;
            App.SetAppearanceStyle(id);
            App.Settings.Save();
            MainWindow.RefreshAppearanceEverywhere();
        };

        var dividerLook = new Border { Height = 1, Margin = new Thickness(0, 16, 0, 14) };
        dividerLook.SetResourceReference(Border.BackgroundProperty, "FinderBorderBrush");
        panel.Children.Add(dividerLook);

        // ---- Karty
        panel.Children.Add(Text(T("Karty"), 14, FontWeights.SemiBold));
        var tabStyle = new ComboBox { Margin = new Thickness(0, 8, 0, 0), FontSize = 13, MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Left };
        (string Title, string Style)[] styles =
        [
            (T("Bez zvýraznenia"), "plain"),
            (T("Tmavší pruh kariet"), "dark"),
            (T("Modrý pásik na aktívnej karte"), "accent"),
            (T("Tmavší pruh a modrý pásik"), "both"),
        ];
        foreach (var s in styles) tabStyle.Items.Add(new ComboBoxItem { Content = s.Title, Tag = s.Style });
        tabStyle.SelectedIndex = Math.Max(0, Array.FindIndex(styles, s => s.Style == App.Settings.EffectiveTabStyle));
        panel.Children.Add(tabStyle);
        var stripeBottom = new CheckBox
        {
            Content = T("Modrý pásik dole na karte (namiesto hore)"),
            IsChecked = App.Settings.EffectiveTabStripeBottom,
            Margin = new Thickness(0, 10, 0, 0),
            FontSize = 14,
        };
        stripeBottom.SetResourceReference(Control.ForegroundProperty, "FinderTextBrush");
        void UpdateStripeEnabled() => stripeBottom.IsEnabled = App.Settings.EffectiveTabStyle is "accent" or "both";
        UpdateStripeEnabled();
        panel.Children.Add(stripeBottom);
        var restore = new CheckBox
        {
            Content = T("Po spustení obnoviť okná a karty"),
            IsChecked = App.Settings.RestoreWindows,
            Margin = new Thickness(0, 10, 0, 0),
            FontSize = 14,
        };
        restore.SetResourceReference(Control.ForegroundProperty, "FinderTextBrush");
        restore.Click += (_, _) =>
        {
            App.Settings.RestoreWindows = restore.IsChecked == true;
            App.Settings.Save();
        };
        panel.Children.Add(restore);
        tabStyle.SelectionChanged += (_, _) =>
        {
            if (tabStyle.SelectedItem is not ComboBoxItem { Tag: string style }) return;
            App.Settings.TabStyle = style;
            App.Settings.Save();
            UpdateStripeEnabled();
            MainWindow.RefreshAppearanceEverywhere();
        };
        stripeBottom.Click += (_, _) =>
        {
            App.Settings.TabStripeBottom = stripeBottom.IsChecked == true;
            App.Settings.Save();
            MainWindow.RefreshAppearanceEverywhere();
        };

        var divider2 = new Border { Height = 1, Margin = new Thickness(0, 16, 0, 14) };
        divider2.SetResourceReference(Border.BackgroundProperty, "FinderBorderBrush");
        panel.Children.Add(divider2);

        // ---- História
        var history = new CheckBox { Content = T("Zapisovať históriu otvárania"), IsChecked = App.Settings.RecordHistory, FontSize = 14 };
        history.SetResourceReference(Control.ForegroundProperty, "FinderTextBrush");
        history.Click += (_, _) =>
        {
            App.Settings.RecordHistory = history.IsChecked == true;
            App.Settings.Save();
        };
        panel.Children.Add(history);
        panel.Children.Add(Wrap(Text(T("Pre iné aplikácie: history.jsonl v %LOCALAPPDATA%\\FinderForWindows a Nedávne položky Windows."),
            12, FontWeights.Normal, secondary: true, top: 4, left: 22)));

        // ---- Cloud v ľavom paneli: zaškrtnuté = zobrazené (skryté cez pravý klik sa tu dajú vrátiť)
        if (MainWindow.DetectedClouds.Count > 0)
        {
            panel.Children.Add(Text(T("Cloud v ľavom paneli"), 14, FontWeights.SemiBold, top: 14));
            foreach (var cloud in MainWindow.DetectedClouds)
            {
                var show = new CheckBox
                {
                    Content = cloud.Title,
                    ToolTip = cloud.Path,
                    IsChecked = !App.Settings.HiddenCloud.Contains(cloud.Path, StringComparer.OrdinalIgnoreCase),
                    FontSize = 14,
                    Margin = new Thickness(0, 6, 0, 0),
                };
                show.SetResourceReference(Control.ForegroundProperty, "FinderTextBrush");
                show.Click += (_, _) => MainWindow.SetCloudHidden(cloud.Path, show.IsChecked != true);
                panel.Children.Add(show);
            }
        }

        // ---- Dialógy Otvoriť / Uložiť ako v iných aplikáciách
        var dialogs = new CheckBox { Content = T("Prepínať dialógy Otvoriť / Uložiť ako na priečinky z Findra"), IsChecked = App.Settings.DialogSwitch, FontSize = 14, Margin = new Thickness(0, 12, 0, 0) };
        dialogs.SetResourceReference(Control.ForegroundProperty, "FinderTextBrush");
        dialogs.Click += (_, _) =>
        {
            App.Settings.DialogSwitch = dialogs.IsChecked == true;
            App.Settings.Save();
            DialogSwitcher.Apply();
        };
        panel.Children.Add(dialogs);
        panel.Children.Add(Wrap(Text(T("V dialógu Ctrl+G prejde do priečinka otvoreného vo Finderi; tlačidlo Findra pri dialógu ponúkne otvorené karty, pripnuté a často používané priečinky."),
            12, FontWeights.Normal, secondary: true, top: 4, left: 22)));

        // ---- Everything (EverythingSearch.cs)
        var everything = new CheckBox { Content = T("Hľadať názvy cez program Everything, ak je spustený"), IsChecked = App.Settings.UseEverything, FontSize = 14, Margin = new Thickness(0, 12, 0, 0) };
        everything.SetResourceReference(Control.ForegroundProperty, "FinderTextBrush");
        everything.Click += (_, _) =>
        {
            App.Settings.UseEverything = everything.IsChecked == true;
            App.Settings.Save();
        };
        panel.Children.Add(everything);
        panel.Children.Add(Wrap(Text(Finder.Shell.EverythingSearch.IsRunning
                ? T("Everything beží, výsledky sú okamžité aj na celom disku.")
                : T("Everything teraz nebeží, Finder prehľadáva priečinky sám. Je to bezplatný program z voidtools.com."),
            12, FontWeights.Normal, secondary: true, top: 4, left: 22)));

        // ---- Aktualizácie (Updater.cs): kontrola a stiahnutie na pozadí, inštalácia až po kliknutí
        if (Updater.IsAvailable)
        {
            var updates = new CheckBox { Content = T("Automaticky kontrolovať a sťahovať aktualizácie"), IsChecked = App.Settings.AutoUpdate, FontSize = 14, Margin = new Thickness(0, 12, 0, 0) };
            updates.SetResourceReference(Control.ForegroundProperty, "FinderTextBrush");
            updates.Click += (_, _) =>
            {
                App.Settings.AutoUpdate = updates.IsChecked == true;
                App.Settings.Save();
                Updater.Schedule();
            };
            panel.Children.Add(updates);
            panel.Children.Add(Wrap(Text(T("Nová verzia sa stiahne z GitHubu na pozadí; nainštaluje sa až po kliknutí na Aktualizovať. O vás sa nikam nič neposiela."),
                12, FontWeights.Normal, secondary: true, top: 4, left: 22)));
        }

        var close = new Button
        {
            Content = T("Hotovo"),
            MinWidth = 96,
            Margin = new Thickness(0, 20, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            Style = (Style)host.FindResource("AccentButton"),
        };
        panel.Children.Add(close);

        overlay.Children.Add(card);
        close.Click += (_, _) => host.Children.Remove(overlay);
        overlay.MouseDown += (_, _) => host.Children.Remove(overlay);
        host.Children.Add(overlay);
        overlay.Dispatcher.BeginInvoke(() => close.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    private static bool SafeIsEnabled(string exe)
    {
        try { return exe.Length > 0 && ExplorerIntegration.IsEnabled(exe); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { return false; }
    }

    private static void ShowStatus(TextBlock status, string text)
    {
        status.Text = text;
        status.Visibility = Visibility.Visible;
    }

    private static TextBlock Wrap(TextBlock block)
    {
        block.TextWrapping = TextWrapping.Wrap;
        return block;
    }

    private static TextBlock Text(string text, double size, FontWeight weight, bool secondary = false, double top = 0, double left = 0)
    {
        var block = new TextBlock { Text = text, FontSize = size, FontWeight = weight, Margin = new Thickness(left, top, 0, 0) };
        block.SetResourceReference(TextBlock.ForegroundProperty, secondary ? "FinderTextSecondaryBrush" : "FinderTextBrush");
        return block;
    }
}
