using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Media;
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
    }

    private void Refresh()
    {
        var item = (Item ?? DataContext) as FileSystemItem;
        _path = item is { IsDirectory: true, IsDevice: false } ? item.FullPath : null;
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
        dc.DrawGeometry(Fill, null, Back);
        if (IsFull)
        {
            dc.DrawGeometry(BackShade, null, Back);   // zadná strana o odtieň tmavšia, nech je predná vidieť
            dc.DrawGeometry(PaperBrush, PaperPen, Paper);
            dc.DrawGeometry(Fill, FrontEdge, Front);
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
