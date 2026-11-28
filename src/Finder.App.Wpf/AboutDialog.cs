using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FinderApp;

/// <summary>Malé okno „O aplikácii" (ikonka vpravo dole v cestnej lište).</summary>
internal static class AboutDialog
{
    public static void Show(Window owner)
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "";
        var panel = new StackPanel { Margin = new Thickness(28, 24, 28, 20), HorizontalAlignment = HorizontalAlignment.Center };
        panel.Children.Add(new Image
        {
            Source = new BitmapImage(new Uri("pack://application:,,,/Assets/AppIcon.png")),
            Width = 72,
            Height = 72,
            Margin = new Thickness(0, 0, 0, 12),
        });
        panel.Children.Add(Text("Finder pre Windows", 17, FontWeights.SemiBold));
        if (version.Length > 0) panel.Children.Add(Text($"Verzia {version}", 12, FontWeights.Normal, secondary: true));
        panel.Children.Add(Text("Autori", 12, FontWeights.SemiBold, secondary: true, top: 16));
        panel.Children.Add(Text("viaimagia.com & Claude & Gemini", 14, FontWeights.Normal));

        var close = new Button
        {
            Content = "Zavrieť",
            MinWidth = 96,
            Margin = new Thickness(0, 20, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            IsDefault = true,
            IsCancel = true,
            Style = (Style)owner.FindResource("OutlineButton"),
        };
        panel.Children.Add(close);

        var dialog = new Window
        {
            Title = "O aplikácii",
            Owner = owner,
            Content = panel,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            FontFamily = owner.FontFamily,
            Icon = owner.Icon,
        };
        dialog.SetResourceReference(Control.BackgroundProperty, "FinderContentBrush");
        dialog.SetResourceReference(Control.ForegroundProperty, "FinderTextBrush");
        close.Click += (_, _) => dialog.Close();
        dialog.ShowDialog();
    }

    private static TextBlock Text(string text, double size, FontWeight weight, bool secondary = false, double top = 2)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = weight,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, top, 0, 0),
        };
        if (secondary) block.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        return block;
    }
}
