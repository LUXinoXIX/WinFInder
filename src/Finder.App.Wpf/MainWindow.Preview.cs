using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Finder.Core.Models;
using Finder.Shell;
using Path = System.IO.Path;

namespace FinderApp;

/// <summary>Náhľadový panel: skutočný náhľad súboru (obrázok, text, miniatúra zo Shellu), názov, typ a údaje.</summary>
public partial class MainWindow
{
    private CancellationTokenSource? _previewCts;

    private void UpdatePreview()
    {
        _previewCts?.Cancel();
        _previewCts = new CancellationTokenSource();
        var token = _previewCts.Token;

        if (ShowMultiPreview()) return;
        var item = CurrentItem;
        if (item is null)
        {
            PreviewContent.Visibility = Visibility.Collapsed;
            return;
        }

        PreviewContent.Visibility = Visibility.Visible;
        PreviewImage.Source = null;
        PreviewImage.Visibility = Visibility.Collapsed;
        PreviewText.Visibility = Visibility.Collapsed;
        PreviewFolderIcon.Visibility = item.IsDirectory ? Visibility.Visible : Visibility.Collapsed;
        PreviewFileIcon.Visibility = Visibility.Collapsed;

        PreviewName.Text = item.Name;
        PreviewRows.Children.Clear();

        if (item.IsDirectory)
        {
            var column = _nav.Columns.FirstOrDefault(c => SamePath(c.Path, item.FullPath));
            PreviewKind.Text = column is null ? T("Priečinok") : F("Priečinok · {0}", ItemCount(column.Items.Count));
        }
        else
        {
            var type = ShellInfo.GetTypeName(item.FullPath, isDirectory: false) ?? FallbackTypeName(item.Name);
            PreviewKind.Text = F("{0} · {1}", type, FormatSize(item.Size));
        }

        if (item.Created is { } created) AddPreviewRow(T("Vytvorené"), FormatDate(created));
        if (item.Modified.Year >= 1980) AddPreviewRow(T("Zmenené"), FormatDate(item.Modified));
        if (CloudText(item.Cloud) is { } cloud) AddPreviewRow("OneDrive", cloud.Text, cloud.Glyph, cloud.BrushKey);

        OpenButton.Content = T("Otvoriť");
        if (!item.IsDirectory) _ = LoadPreviewAsync(item, token);
        if (!item.IsDirectory && item.Cloud != CloudState.OnlineOnly && Path.IsPathRooted(item.FullPath)
            && !item.FullPath.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            _ = LoadPropertiesAsync(item, token);
    }

    /// <summary>Viac údajov ako vo Finderi: fotka (odfotené, fotoaparát, clona…), video a zvuk (dĺžka…), dokument (strany, autor).</summary>
    private async Task LoadPropertiesAsync(FileSystemItem item, CancellationToken token)
    {
        IReadOnlyList<(string Label, string Value)> properties;
        try
        {
            properties = await ShellProperties.GetAsync(item.FullPath, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (token.IsCancellationRequested) return;
        foreach (var row in PreviewRowsFrom(properties))
        {
            // Rozmery fotky pridáva aj načítanie obrázka: neopakovať.
            if (row.Label == "Rozmery" && HasPreviewRow(T("Rozmery"))) continue;
            AddPreviewRow(row.Label, row.Value);
        }
    }

    /// <summary>Šírka a výška videa spolu ako „Rozlíšenie"; ostatné ako sú.</summary>
    internal static IEnumerable<(string Label, string Value)> PreviewRowsFrom(IReadOnlyList<(string Label, string Value)> properties)
    {
        var width = properties.FirstOrDefault(p => p.Label == "Šírka videa").Value;
        var height = properties.FirstOrDefault(p => p.Label == "Výška videa").Value;
        foreach (var p in properties)
        {
            if (p.Label == "Šírka videa")
            {
                if (height is not null) yield return (T("Rozlíšenie"), F("{0} × {1}", Digits(width), Digits(height)));
                continue;
            }
            if (p.Label == "Výška videa") continue;
            yield return p;
        }

        static string Digits(string? text) => new((text ?? "").Where(char.IsDigit).ToArray());
    }

    private bool HasPreviewRow(string label) =>
        PreviewRows.Children.OfType<Border>().Any(b => b.Child is DockPanel { Children.Count: > 0 } d && d.Children[0] is TextBlock { Text: var t } && t == label);

    private async Task LoadPreviewAsync(FileSystemItem item, CancellationToken token)
    {
        var result = await PreviewLoader.LoadAsync(item, maxPixels: 480, maxTextChars: 1500, token);
        if (token.IsCancellationRequested) return;

        if (result?.Image is { } image)
        {
            PreviewImage.Source = image;
            PreviewImage.Visibility = Visibility.Visible;
            if (result.IsPhoto && !HasPreviewRow(T("Rozmery")))
                AddPreviewRow(T("Rozmery"), F("{0} × {1}", result.PixelWidth, result.PixelHeight), insertAt: item.Created is null ? 1 : 2);
        }
        else if (result?.Text is { } text)
        {
            PreviewText.Text = text;
            PreviewText.Visibility = Visibility.Visible;
        }
        else
        {
            PreviewFileIcon.Visibility = Visibility.Visible;
        }
    }

    private void AddPreviewRow(string label, string value, string? glyph = null, string? glyphBrushKey = null, int insertAt = -1)
    {
        var row = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 7, 0, 7) };
        row.SetResourceReference(Border.BorderBrushProperty, "FinderBorderBrush");
        if (PreviewRows.Children.Count == 0 || insertAt == 0) row.BorderThickness = new Thickness(0, 1, 0, 1);

        var grid = new DockPanel();
        var name = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        name.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        DockPanel.SetDock(name, Dock.Left);
        grid.Children.Add(name);

        var valuePanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        if (glyph is not null)
        {
            var icon = new TextBlock
            {
                Text = glyph,
                FontFamily = new FontFamily(GlyphFont),
                FontSize = 13,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            if (glyphBrushKey is not null) icon.SetResourceReference(TextBlock.ForegroundProperty, glyphBrushKey);
            valuePanel.Children.Add(icon);
        }
        valuePanel.Children.Add(new TextBlock { Text = value, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        grid.Children.Add(valuePanel);
        row.Child = grid;

        if (insertAt >= 0 && insertAt <= PreviewRows.Children.Count) PreviewRows.Children.Insert(insertAt, row);
        else PreviewRows.Children.Add(row);
    }

    private static (string Text, string Glyph, string BrushKey)? CloudText(CloudState state) => state switch
    {
        CloudState.OnlineOnly => (T("Iba online"), "", "FinderCloudBlueBrush"),
        CloudState.AvailableLocally => (T("Dostupné v zariadení"), "", "FinderCloudGreenBrush"),
        CloudState.AlwaysKeep => (T("Vždy v tomto zariadení"), "", "FinderCloudGreenBrush"),
        CloudState.Syncing => (T("Synchronizuje sa"), "", "FinderCloudBlueBrush"),
        _ => null,
    };

    internal static string FormatDate(DateTimeOffset value)
    {
        if (value.Year < 1980) return "–";   // neznámy dátum (počítač v sieti, disk)
        var local = value.ToLocalTime().DateTime;
        if (local.Date == DateTime.Today) return F("Dnes {0:H:mm}", local);
        if (local.Date == DateTime.Today.AddDays(-1)) return F("Včera {0:H:mm}", local);
        return local.ToString(T("d. MMMM yyyy"), Sk);   // formát dátumu je súčasť prekladu
    }

    internal static string FallbackTypeName(string name)
    {
        var ext = Path.GetExtension(name).TrimStart('.').ToUpperInvariant();
        return ext.Length > 0 ? F("Súbor {0}", ext) : T("Súbor");
    }
}
