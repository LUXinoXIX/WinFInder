using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Finder.Core.Appearance;
using Finder.Core.Models;

namespace FinderApp;

/// <summary>
/// Žltý priečinok ako vo Finderi: plný priečinok má medzi zadnou a prednou stranou vykukujúci list papiera, prázdny nie.
/// Či je priečinok prázdny, sa zisťuje na pozadí (prvá položka stačí) a pamätá sa; sieťové cesty sa nezisťujú
/// (kreslia sa ako plné), aby výpis nečakal na sieť. Obsah z OneDrive sa nesťahuje – stačí výpis priečinka.
/// </summary>
public sealed class FolderShape : FrameworkElement
{
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(
        nameof(Item), typeof(object), typeof(FolderShape), new PropertyMetadata(null, (d, _) => ((FolderShape)d).Refresh()));

    public static readonly DependencyProperty IsFullProperty = DependencyProperty.Register(
        nameof(IsFull), typeof(bool), typeof(FolderShape), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(FolderShape), new FrameworkPropertyMetadata(Brushes.Goldenrod, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Položka; ak nie je nastavená, použije sa DataContext.</summary>
    public object? Item { get => GetValue(ItemProperty); set => SetValue(ItemProperty, value); }
    public bool IsFull { get => (bool)GetValue(IsFullProperty); set => SetValue(IsFullProperty, value); }
    public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }

    // Rovnaký rámec 16 × 15 ako FolderGeometry (App.xaml).
    private static readonly Geometry Back = Freeze(Geometry.Parse(
        "M1.5,1 L6,1 L7.5,2.5 L14.5,2.5 A1.5,1.5 0 0 1 16,4 L16,12.5 A1.5,1.5 0 0 1 14.5,14 L1.5,14 A1.5,1.5 0 0 1 0,12.5 L0,2.5 A1.5,1.5 0 0 1 1.5,1 Z"));
    private static readonly Geometry Paper = Freeze(Geometry.Parse("M2.2,3.6 H13.8 V9 H2.2 Z"));
    private static readonly Geometry Front = Freeze(Geometry.Parse(
        "M1.3,5.4 H14.7 A1.3,1.3 0 0 1 16,6.7 L16,12.5 A1.5,1.5 0 0 1 14.5,14 L1.5,14 A1.5,1.5 0 0 1 0,12.5 L0,6.7 A1.3,1.3 0 0 1 1.3,5.4 Z"));
    private static readonly Brush PaperBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFC, 0xFC, 0xFC)));
    private static readonly Pen PaperPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x55, 0x80, 0x80, 0x80)), 0.25));
    private static readonly Brush BackShade = Freeze(new SolidColorBrush(Color.FromArgb(0x26, 0x00, 0x00, 0x00)));
    private static readonly Pen FrontEdge = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), 0.35));

    private static readonly ConcurrentDictionary<string, (bool Full, long Tick)> Known = new(StringComparer.OrdinalIgnoreCase);
    private string? _path;

    public FolderShape()
    {
        SetResourceReference(FillProperty, "FinderFolderBrush");
        DataContextChanged += (_, _) => Refresh();
        Loaded += (_, _) =>
        {
            App.FolderStyles.Changed -= OnStylesChanged;
            App.FolderStyles.Changed += OnStylesChanged;
            UpdateStyle();
        };
        Unloaded += (_, _) => App.FolderStyles.Changed -= OnStylesChanged;
    }

    // ---- vlastná farba a symbol priečinka (App.FolderStyles)

    private FolderStyle? _style;
    private Brush? _color;
    private Geometry? _symbol;
    private bool _preview;

    private void OnStylesChanged(object? sender, EventArgs e) => UpdateStyle();

    /// <summary>Vzorka v ponuke: pevná farba bez priečinka na disku.</summary>
    internal void Preview(FolderStyle style)
    {
        _preview = true;
        Apply(style);
    }

    private void UpdateStyle()
    {
        if (!_preview) Apply(_path is null ? null : App.FolderStyles.Get(_path));
    }

    private void Apply(FolderStyle? style)
    {
        if (Equals(style, _style)) return;
        _style = style;
        _color = null;
        _symbol = null;
        if (style?.Color is { } color)
        {
            try
            {
                _color = Freeze(new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)));
            }
            catch (FormatException)
            {
                // poškodené nastavenie: ostane pôvodná farba
            }
        }
        if (style?.Symbol is { Length: > 0 } symbol)
        {
            // Obrys znaku (WPF farebné emoji nevie), zmenšený do prednej strany priečinka.
            var text = new FormattedText(symbol, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI Emoji, Segoe UI Symbol"), 10, Brushes.Black, 1);
            var outline = text.BuildGeometry(new Point(0, 0));
            var box = outline.Bounds;
            if (!box.IsEmpty && box.Width > 0 && box.Height > 0)
            {
                var fit = Math.Min(10.5 / box.Width, 7.4 / box.Height);
                var place = new TransformGroup();
                place.Children.Add(new TranslateTransform(-(box.X + box.Width / 2), -(box.Y + box.Height / 2)));
                place.Children.Add(new ScaleTransform(fit, fit));
                _symbol = Freeze(Geometry.Combine(outline, Geometry.Empty, GeometryCombineMode.Union, place));
            }
        }
        InvalidateVisual();
    }

    /// <summary>Tmavší odtieň priečinka, aby symbol pôsobil ako vyrazený.</summary>
    private static Brush Darker(Brush fill)
    {
        var color = fill is SolidColorBrush solid ? solid.Color : Colors.Gray;
        return Freeze(new SolidColorBrush(Color.FromRgb((byte)(color.R * 0.5), (byte)(color.G * 0.5), (byte)(color.B * 0.5))));
    }

    private void Refresh()
    {
        var item = (Item ?? DataContext) as FileSystemItem;
        _path = item is { IsDirectory: true, IsDevice: false } ? item.FullPath : null;
        UpdateStyle();
        if (_path is null)
        {
            IsFull = false;
            return;
        }
        // Pamäť platí 20 s: po pridaní / zmazaní súborov sa ikona pri ďalšom výpise opraví sama.
        if (Known.TryGetValue(_path, out var known) && Environment.TickCount64 - known.Tick < 20_000)
        {
            IsFull = known.Full;
            return;
        }
        if (IsRemote(_path))
        {
            IsFull = true;   // sieť: nezisťovať (pomalé), papier je bežnejší
            return;
        }
        IsFull = known.Tick != 0 && known.Full;   // kým sa nezistí, ostane posledný známy stav (bez blikania)
        var path = _path;
        _ = Task.Run(() => HasEntries(path)).ContinueWith(t =>
        {
            Known[path] = (t.Result, Environment.TickCount64);
            if (_path == path) IsFull = t.Result;
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private static bool HasEntries(string path)
    {
        try
        {
            // Skryté a systémové (desktop.ini, Thumbs.db) sa nerátajú, ako vo Finderi a vo výpise stĺpca.
            var options = new EnumerationOptions { AttributesToSkip = FileAttributes.Hidden | FileAttributes.System, IgnoreInaccessible = true };
            // Rovnako ako výpis: súbory začínajúce bodkou (.gitkeep, .DS_Store) sú skryté.
            return new DirectoryInfo(path).EnumerateFileSystemInfos("*", options).Any(e => !e.Name.StartsWith('.'));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        {
            return true;   // nedá sa zistiť (priečinok v ZIP, bez prístupu): kresliť ako plný, prázdny by klamal
        }
    }

    private static bool IsRemote(string path)
    {
        if (path.StartsWith(@"\\", StringComparison.Ordinal)) return true;
        if (path.Length < 2 || path[1] != ':') return true;   // virtuálne miesta, ZIP a pod.
        try
        {
            return new DriveInfo(path[..1]).DriveType == DriveType.Network;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        var scale = Math.Min(w / 16, h / 15);
        dc.PushTransform(new TranslateTransform((w - 16 * scale) / 2, (h - 15 * scale) / 2 - 1 * scale + 0.5 * scale));
        dc.PushTransform(new ScaleTransform(scale, scale));
        var fill = _color ?? Fill;
        dc.DrawGeometry(fill, null, Back);
        if (IsFull)
        {
            dc.DrawGeometry(BackShade, null, Back);   // zadná strana o odtieň tmavšia, nech je predná vidieť
            dc.DrawGeometry(PaperBrush, PaperPen, Paper);
            dc.DrawGeometry(fill, FrontEdge, Front);
        }
        if (_symbol is not null)
        {
            dc.PushTransform(new TranslateTransform(8, 9.8));
            // Okno sprava doľava je zrkadlené, znak nesmie byť.
            if (FlowDirection == FlowDirection.RightToLeft) dc.PushTransform(new ScaleTransform(-1, 1));
            dc.DrawGeometry(Darker(fill), null, _symbol);
            if (FlowDirection == FlowDirection.RightToLeft) dc.Pop();
            dc.Pop();
        }
        dc.Pop();
        dc.Pop();
    }

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
