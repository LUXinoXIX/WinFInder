using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace FinderApp;

/// <summary>
/// „O aplikácii" ako dialóg priamo v okne (ako ContentDialog vo Windows 11): stmavené pozadie a karta v strede.
/// Nie je to samostatné okno – to sa pri niektorých grafických ovládačoch (Parallels) občas vykreslilo prázdne.
/// Zavrie sa tlačidlom, klávesom Esc alebo klikom mimo karty.
/// </summary>
internal static class AboutDialog
{
    public static void Show(Grid host)
    {
        if (IsOpen(host)) return;

        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "";
        var overlay = new Grid { Tag = "about", Background = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0)), Focusable = true };
        Grid.SetRowSpan(overlay, Math.Max(1, host.RowDefinitions.Count));
        Grid.SetColumnSpan(overlay, Math.Max(1, host.ColumnDefinitions.Count));
        Panel.SetZIndex(overlay, 1000);

        var card = new Border
        {
            Width = 380,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Effect = new DropShadowEffect { BlurRadius = 32, ShadowDepth = 8, Opacity = 0.3, Color = Colors.Black },
        };
        card.SetResourceReference(Border.BackgroundProperty, "FinderContentBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "FinderBorderBrush");
        card.MouseDown += (_, e) => e.Handled = true;   // klik na kartu ju nezavrie

        var panel = new StackPanel { Margin = new Thickness(24, 22, 24, 20) };
        card.Child = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        if (host.ActualHeight > 0) card.MaxHeight = Math.Max(320, host.ActualHeight - 40);

        // Hlavička: ikona vľavo, názov a verzia vpravo (kompaktne).
        var header = new DockPanel { LastChildFill = true };
        var icon = new Image
        {
            Source = Load("pack://application:,,,/Assets/AppIcon.png"),
            Width = 56,
            Height = 56,
            Margin = new Thickness(0, 0, 14, 0),
        };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        DockPanel.SetDock(icon, Dock.Left);
        header.Children.Add(icon);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(Text("Finder pre Windows", 17, FontWeights.SemiBold, center: false));
        if (version.Length > 0) titles.Children.Add(Text(F("Verzia {0}", version), 12, FontWeights.Normal, secondary: true, center: false));
        header.Children.Add(titles);
        panel.Children.Add(header);
        if (Updater.IsAvailable) AddUpdates(panel, host);

        panel.Children.Add(Text(T("Autori"), 11, FontWeights.SemiBold, secondary: true, top: 18, center: false));
        panel.Children.Add(Text("viaimagia.com & Claude & Gemini", 14, FontWeights.Normal, center: false));
        AddLegal(panel, host);

        var divider = new Border { Height = 1, Margin = new Thickness(0, 16, 0, 14) };
        divider.SetResourceReference(Border.BackgroundProperty, "FinderBorderBrush");
        panel.Children.Add(divider);

        // Podpora: QR kód Buy me a coffee.
        var support = new DockPanel();
        var qrFrame = new Border
        {
            Background = Brushes.White,   // QR musí mať biely okraj aj v tmavom režime
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(6),
            Child = new Image { Source = Load("pack://application:,,,/Assets/BuyMeACoffee.png"), Width = 112, Height = 112 },
        };
        qrFrame.Cursor = Cursors.Hand;
        qrFrame.ToolTip = SupportLink;
        qrFrame.MouseLeftButtonUp += (_, _) => OpenSupport();
        DockPanel.SetDock(qrFrame, Dock.Left);
        support.Children.Add(qrFrame);
        var supportText = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
        supportText.Children.Add(Text(T("Páči sa vám aplikácia?"), 14, FontWeights.SemiBold, center: false));
        var hint = Text(T("Podporte vývoj kávou – naskenujte QR kód alebo kliknite:"), 12, FontWeights.Normal, secondary: true, top: 4, center: false);
        hint.TextWrapping = TextWrapping.Wrap;
        supportText.Children.Add(hint);
        var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(SupportLink.Replace("https://", "")))
        {
            NavigateUri = new Uri(SupportLink),
            ToolTip = T("Otvoriť v prehliadači"),
        };
        link.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "FinderAccentBrush");
        link.RequestNavigate += (_, e) =>
        {
            OpenSupport();
            e.Handled = true;
        };
        supportText.Children.Add(new TextBlock(link) { FontSize = 12, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
        support.Children.Add(supportText);
        panel.Children.Add(support);

        var close = new Button
        {
            Content = T("Zavrieť"),
            MinWidth = 96,
            Margin = new Thickness(0, 20, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            Style = (Style)host.FindResource("AccentButton"),
        };
        panel.Children.Add(close);

        overlay.Children.Add(card);
        void Close()
        {
            host.Children.Remove(overlay);
        }
        close.Click += (_, _) => Close();
        overlay.MouseDown += (_, _) => Close();
        host.Children.Add(overlay);
        overlay.Dispatcher.BeginInvoke(() => close.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>
    /// Licencia, nezávislosť od Apple a Microsoftu, ochranné známky a knižnice pod LGPL (tá vyžaduje zmienku všade,
    /// kde program ukazuje autorské práva). Celé texty otvorí odkaz Licencie.
    /// </summary>
    private static void AddLegal(StackPanel panel, Grid host)
    {
        panel.Children.Add(Text(T("Licencia a nezávislosť"), 11, FontWeights.SemiBold, secondary: true, top: 14, center: false));
        void Paragraph(string text, double top)
        {
            var block = Text(text, 12, FontWeights.Normal, top: top, center: false);
            block.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(block);
        }
        Paragraph(T("Nezávislý open source program pod licenciou MIT, poskytovaný bez záruky."), 2);
        Paragraph(T("Nie je prepojený so spoločnosťami Apple a Microsoft ani s nikým iným a nikto z nich ho nevytvoril, nepodporuje, nesponzoruje ani neschválil."), 6);
        var marks = Text(T("Finder, Mac a macOS sú ochranné známky spoločnosti Apple Inc. Windows je ochranná známka skupiny spoločností Microsoft. Ostatné názvy patria ich vlastníkom."), 11, FontWeights.Normal, secondary: true, top: 6, center: false);
        marks.TextWrapping = TextWrapping.Wrap;
        panel.Children.Add(marks);
        var libraries = Text(T("Obsahuje knižnice libheif a libde265 (© Struktur AG, Dirk Farin) pod licenciou GNU LGPL 3 a ďalšie knižnice."), 11, FontWeights.Normal, secondary: true, top: 6, center: false);
        libraries.TextWrapping = TextWrapping.Wrap;
        panel.Children.Add(libraries);

        var links = new TextBlock { FontSize = 12, Margin = new Thickness(0, 6, 0, 0) };
        void Link(string text, Action open)
        {
            var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(text));
            link.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "FinderAccentBrush");
            link.Click += (_, _) => open();
            if (links.Inlines.Count > 0) links.Inlines.Add(new System.Windows.Documents.Run("   "));
            links.Inlines.Add(link);
        }
        Link(T("Licencie"), () => LicensesDialog.Show(host));
        Link(T("Zdrojový kód"), () => OpenLink(SourceLink));
        panel.Children.Add(links);
    }

    /// <summary>Stav aktualizácie a tlačidlo „Skontrolovať aktualizácie" / „Nainštalovať" (Updater.cs).</summary>
    private static void AddUpdates(StackPanel panel, Grid host)
    {
        var status = Text("", 12, FontWeights.Normal, secondary: true, top: 12, center: false);
        status.TextWrapping = TextWrapping.Wrap;
        var button = new Button
        {
            MinWidth = 96,
            Margin = new Thickness(0, 8, 0, 0),
            Padding = new Thickness(12, 4, 12, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        var auto = Text(T("Automatické aktualizácie sú vypnuté v Nastaveniach."), 11, FontWeights.Normal, secondary: true, top: 6, center: false);
        auto.TextWrapping = TextWrapping.Wrap;
        void Refresh()
        {
            var state = Updater.State;
            status.Text = Updater.StatusText;
            status.Visibility = status.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            var ready = state is Updater.Status.Ready or Updater.Status.Available;
            button.Content = state switch
            {
                Updater.Status.Ready => T("Nainštalovať a reštartovať"),
                Updater.Status.Available => T("Stiahnuť"),
                _ => T("Skontrolovať aktualizácie"),
            };
            button.Style = (Style)host.FindResource(ready ? "AccentButton" : "OutlineButton");
            button.IsEnabled = state is not (Updater.Status.Checking or Updater.Status.Downloading);
            auto.Visibility = !App.Settings.AutoUpdate && !ready ? Visibility.Visible : Visibility.Collapsed;
        }
        button.Click += async (_, _) =>
        {
            if (Updater.State is Updater.Status.Ready or Updater.Status.Available) Updater.Install();
            else await Updater.CheckAsync(manual: true);
        };
        void OnChanged() => panel.Dispatcher.BeginInvoke(Refresh);
        Updater.Changed += OnChanged;
        panel.Unloaded += (_, _) => Updater.Changed -= OnChanged;
        Refresh();
        panel.Children.Add(status);
        panel.Children.Add(button);
        panel.Children.Add(auto);
    }

    private const string SupportLink = "https://buymeacoffee.com/viaimagia.com";
    private const string SourceLink = "https://github.com/LUXinoXIX/WinFInder";

    private static void OpenSupport() => OpenLink(SupportLink);

    private static void OpenLink(string address)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(address) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
        }
    }

    /// <summary>Je otvorený dialóg v okne (O aplikácii alebo Nastavenia)?</summary>
    public static bool IsOpen(Grid host) => host.Children.OfType<Grid>().Any(IsDialog);

    private static bool IsDialog(Grid g) => g.Tag as string is "about" or SettingsDialog.Tag;

    public static void Close(Grid host)
    {
        foreach (var overlay in host.Children.OfType<Grid>().Where(IsDialog).ToList()) host.Children.Remove(overlay);
    }

    private static BitmapImage Load(string uri)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri(uri);
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static TextBlock Text(string text, double size, FontWeight weight, bool secondary = false, double top = 2, bool center = true)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = weight,
            HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            Margin = new Thickness(0, top, 0, 0),
        };
        block.SetResourceReference(TextBlock.ForegroundProperty, secondary ? "FinderTextSecondaryBrush" : "FinderTextBrush");
        return block;
    }
}
