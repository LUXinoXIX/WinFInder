using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace FinderApp;

/// <summary>
/// Licencia programu a použitých knižníc, dialóg v okne otvorený z „O aplikácii". Texty sú vložené priamo v .exe
/// (Finder.App.Wpf.csproj), aby ich mal aj prenosný súbor bez inštalátora – licencie MIT, BSD a LGPL to vyžadujú.
/// </summary>
internal static class LicensesDialog
{
    /// <summary>Označenie textového poľa: MainWindow v ňom nechá klávesy na posúvanie a kopírovanie.</summary>
    public const string TextTag = "licenses-text";

    private static readonly string[] Resources = { "LICENSE", "THIRD-PARTY-NOTICES.md", "LGPL-3.0.txt", "GPL-3.0.txt", "dotnet-THIRD-PARTY-NOTICES.txt" };

    public static void Show(Grid host)
    {
        AboutDialog.Close(host);

        // Rovnaké označenie ako O aplikácii: platí preň IsOpen, Close aj Esc.
        var overlay = new Grid { Tag = "about", Background = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0)), Focusable = true };
        Grid.SetRowSpan(overlay, Math.Max(1, host.RowDefinitions.Count));
        Grid.SetColumnSpan(overlay, Math.Max(1, host.ColumnDefinitions.Count));
        Panel.SetZIndex(overlay, 1000);

        var card = new Border
        {
            Width = 680,
            MaxHeight = 620,
            Margin = new Thickness(20),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Effect = new DropShadowEffect { BlurRadius = 32, ShadowDepth = 8, Opacity = 0.3, Color = Colors.Black },
        };
        card.SetResourceReference(Border.BackgroundProperty, "FinderContentBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "FinderBorderBrush");
        card.MouseDown += (_, e) => e.Handled = true;

        var panel = new DockPanel { Margin = new Thickness(24, 22, 24, 20) };
        card.Child = panel;

        var title = new TextBlock { Text = T("Licencie"), FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) };
        title.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextBrush");
        DockPanel.SetDock(title, Dock.Top);
        panel.Children.Add(title);

        var close = new Button
        {
            Content = T("Zavrieť"),
            MinWidth = 96,
            Margin = new Thickness(0, 16, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            Style = (Style)host.FindResource("AccentButton"),
        };
        DockPanel.SetDock(close, Dock.Bottom);
        panel.Children.Add(close);

        var text = new TextBox
        {
            Tag = TextTag,
            Text = LoadTexts(),
            IsReadOnly = true,
            IsUndoEnabled = false,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 12,
            Padding = new Thickness(8),
            BorderThickness = new Thickness(1),
            FlowDirection = FlowDirection.LeftToRight,   // texty licencií sú po anglicky aj v hebrejčine a arabčine
        };
        text.SetResourceReference(Control.BackgroundProperty, "FinderContentBrush");
        text.SetResourceReference(Control.ForegroundProperty, "FinderTextBrush");
        text.SetResourceReference(Control.BorderBrushProperty, "FinderBorderBrush");
        panel.Children.Add(text);

        overlay.Children.Add(card);
        close.Click += (_, _) => host.Children.Remove(overlay);
        overlay.MouseDown += (_, _) => host.Children.Remove(overlay);
        host.Children.Add(overlay);
        overlay.Dispatcher.BeginInvoke(() => text.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    private static string LoadTexts()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var parts = new List<string>();
        foreach (var name in Resources)
        {
            using var stream = assembly.GetManifestResourceStream("licenses/" + name)
                ?? throw new InvalidOperationException($"V programe chýba text licencie {name}.");
            using var reader = new StreamReader(stream);
            parts.Add(reader.ReadToEnd().Trim());
        }
        return string.Join("\n\n" + new string('=', 72) + "\n\n", parts);
    }
}
