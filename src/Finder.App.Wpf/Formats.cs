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
    public static IValueConverter Kind { get; } = new Converter(v => v is FileSystemItem i
        ? i.IsDirectory ? T("Priečinok") : ShellInfo.GetTypeName(i.FullPath, false) ?? MainWindow.FallbackTypeName(i.Name)
        : "");

    /// <summary>Priečinok, v ktorom položka je (stĺpec Umiestnenie vo výsledkoch hľadania).</summary>
    public static IValueConverter Folder { get; } = new Converter(v => v is FileSystemItem i
        ? Path.GetFileName(Path.GetDirectoryName(i.FullPath)?.TrimEnd('\\') ?? "") is { Length: > 0 } name ? name : Path.GetDirectoryName(i.FullPath) ?? ""
        : "");

    /// <summary>Ikona zariadenia v Sieti (Segoe Fluent Icons).</summary>
    public static IValueConverter DeviceGlyph { get; } = new Converter(v => v switch
    {
        Finder.Core.Navigation.NetworkDevice.Mac => "\uE7F8",       // notebook
        Finder.Core.Navigation.NetworkDevice.Server => "\uEDA2",    // disk / NAS
        Finder.Core.Navigation.NetworkDevice.Printer => "\uE749",
        Finder.Core.Navigation.NetworkDevice.Media => "\uE7F4",     // TV
        Finder.Core.Navigation.NetworkDevice.Phone => "\uE8EA",
        _ => "\uE977",                                              // PC
    });

    private sealed class Converter : IValueConverter
    {
        private readonly Func<object?, string> _format;
        public Converter(Func<object?, string> format) => _format = format;
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => _format(value);
        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
