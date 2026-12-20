using System.Globalization;
using System.IO;
using System.Windows.Data;
using Finder.Core.Models;
using Finder.Shell;

namespace FinderApp;

/// <summary>Formátovanie pre zobrazenie Zoznam (dátum, veľkosť, druh) – rovnaké texty ako náhľadový panel.</summary>
public static class Formats
{
    public static IValueConverter Date { get; } = new Converter(v => v is DateTimeOffset d ? MainWindow.FormatDate(d) : "");
    public static IValueConverter Size { get; } = new Converter(v => v is FileSystemItem { IsDirectory: false } i ? MainWindow.FormatSize(i.Size) : "–");

    /// <summary>Veľkosť v riadku stĺpca (štýl Kompaktný): len súbory, bez desatinných miest; priečinky a zariadenia nič.</summary>
    public static IValueConverter RowSize { get; } = new Converter(v => v is FileSystemItem { IsDirectory: false, IsDevice: false } i ? MainWindow.FormatSize(i.Size, decimals: false) : "");
    public static IValueConverter Kind { get; } = new Converter(v => v is FileSystemItem i
        ? i.Drive is { } drive ? drive switch
            {
                Finder.Core.Navigation.DriveGroup.Network => T("Sieťová jednotka"),
                Finder.Core.Navigation.DriveGroup.NetworkLocation => T("Sieťové umiestnenie"),
                Finder.Core.Navigation.DriveGroup.Removable => T("Vysúvateľné médium"),
                _ => T("Pevný disk"),
            }
        : i.IsDirectory ? T("Priečinok") : ShellInfo.GetTypeName(i.FullPath, false) ?? MainWindow.FallbackTypeName(i.Name)
        : "");

    /// <summary>Priečinok, v ktorom položka je (stĺpec Umiestnenie vo výsledkoch hľadania).</summary>
    public static IValueConverter Folder { get; } = new Converter(v => v is FileSystemItem i
        ? Path.GetFileName(Path.GetDirectoryName(i.FullPath)?.TrimEnd('\\') ?? "") is { Length: > 0 } name ? name : Path.GetDirectoryName(i.FullPath) ?? ""
        : "");

    /// <summary>„87 GB voľných z 512 GB" pod názvom disku v Tento počítač.</summary>
    public static IValueConverter SpaceText { get; } = new Converter(v => v is DriveSpace s
        ? F("{0} voľných z {1}", MainWindow.FormatSize(s.Free), MainWindow.FormatSize(s.Total))
        : "");

    /// <summary>Šírka obsadenej časti pásika (hodnota = DriveSpace, parameter = celá šírka pásika).</summary>
    public static IValueConverter SpaceBarWidth { get; } = new WidthConverter();

    private sealed class WidthConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is DriveSpace s && double.TryParse(parameter?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var width)
                ? Math.Max(s.UsedFraction > 0 ? 2 : 0, s.UsedFraction * width) : 0.0;
        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    /// <summary>
    /// Ikona disku v Tento počítač (ako vo Finderi: disk, sieťová jednotka, USB) alebo zariadenia v Sieti
    /// (Segoe Fluent Icons). Hodnota: položka alebo priamo <see cref="Finder.Core.Navigation.NetworkDevice"/>.
    /// </summary>
    public static IValueConverter DeviceGlyph { get; } = new Converter(v => v switch
    {
        Finder.Core.Models.FileSystemItem { Drive: { } drive } => drive switch
        {
            Finder.Core.Navigation.DriveGroup.Network or Finder.Core.Navigation.DriveGroup.NetworkLocation => "\uE8CE",     // sieťová jednotka / umiestnenie
            Finder.Core.Navigation.DriveGroup.Removable => "\uE88E",   // USB / karta / DVD
            _ => "\uEDA2",                                             // pevný disk
        },
        Finder.Core.Models.FileSystemItem { Device: { } device } => DeviceGlyphText(device),
        Finder.Core.Navigation.NetworkDevice device => DeviceGlyphText(device),
        _ => "\uE977",
    });

    private static string DeviceGlyphText(Finder.Core.Navigation.NetworkDevice device) => device switch
    {
        Finder.Core.Navigation.NetworkDevice.Mac => "\uE7F8",       // notebook
        Finder.Core.Navigation.NetworkDevice.Server => "\uEDA2",    // disk / NAS
        Finder.Core.Navigation.NetworkDevice.Printer => "\uE749",
        Finder.Core.Navigation.NetworkDevice.Media => "\uE7F4",     // TV
        Finder.Core.Navigation.NetworkDevice.Phone => "\uE8EA",
        _ => "\uE977",                                              // PC
    };

    private sealed class Converter : IValueConverter
    {
        private readonly Func<object?, string> _format;
        public Converter(Func<object?, string> format) => _format = format;
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => _format(value);
        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
