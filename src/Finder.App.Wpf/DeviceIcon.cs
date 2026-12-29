using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Finder.Core.Models;
using Finder.Core.Navigation;

namespace FinderApp;

/// <summary>
/// Ikona disku alebo zariadenia. Disky sú vektorové kresby (DrawingImage z App.xaml, ostré pri každej veľkosti a DPI),
/// ostatné zariadenia symbol písma vykreslený priamo vo veľkej veľkosti (nie zväčšený malý text, ten bol rozmazaný).
/// </summary>
public sealed class DeviceIcon : Decorator
{
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(
        nameof(Item), typeof(object), typeof(DeviceIcon), new PropertyMetadata(null, (d, _) => ((DeviceIcon)d).Refresh()));

    /// <summary>Položka; ak nie je nastavená, použije sa DataContext.</summary>
    public object? Item { get => GetValue(ItemProperty); set => SetValue(ItemProperty, value); }

    public DeviceIcon()
    {
        DataContextChanged += (_, _) => Refresh();
        SnapsToDevicePixels = false;
    }

    /// <summary>Kľúč kresby disku (alebo distribúcie WSL) v App.xaml, inak null.</summary>
    public static string? DriveImageKey(object? item) => item is FileSystemItem { Drive: { } drive } ? drive switch
    {
        DriveGroup.Network or DriveGroup.NetworkLocation => "DriveNetworkImage",
        DriveGroup.Removable => "DriveRemovableImage",
        _ => "DriveFixedImage",
    } : item is FileSystemItem { Device: NetworkDevice.Linux } ? "LinuxImage" : null;

    private void Refresh()
    {
        var item = Item ?? DataContext;
        if (DriveImageKey(item) is { } key && Application.Current?.TryFindResource(key) is ImageSource image)
        {
            Child = new Image { Source = image, Stretch = Stretch.Uniform };
            return;
        }
        var text = new TextBlock
        {
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 64,
            Text = (string)Formats.DeviceGlyph.Convert(item, typeof(string), null, System.Globalization.CultureInfo.InvariantCulture),
        };
        text.SetResourceReference(TextBlock.ForegroundProperty, "FinderAccentBrush");
        TextOptions.SetTextFormattingMode(text, TextFormattingMode.Ideal);
        Child = new Viewbox { Child = text, Stretch = Stretch.Uniform };
    }
}
