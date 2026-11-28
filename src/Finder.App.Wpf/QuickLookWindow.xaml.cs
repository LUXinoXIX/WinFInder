using System.Windows;
using System.Windows.Input;
using Finder.Core.Models;

namespace FinderApp;

/// <summary>Quick Look: veľký náhľad vybranej položky. Medzerník alebo Esc zavrie, šípky v hlavnom okne menia položku.</summary>
public partial class QuickLookWindow : Window
{
    private CancellationTokenSource? _cts;

    public QuickLookWindow()
    {
        InitializeComponent();
        // V Parallels (a niektorých ovládačoch) sa druhé okno s WindowChrome, zobrazené bez aktivácie,
        // vykreslilo čierne. Softvérové vykresľovanie je pre náhľad dosť rýchle a spoľahlivé.
        SourceInitialized += (_, _) =>
        {
            if (PresentationSource.FromVisual(this) is System.Windows.Interop.HwndSource source)
                source.CompositionTarget.RenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key is Key.Space or Key.Escape)
            {
                e.Handled = true;
                Close();
            }
        };
    }

    public FileSystemItem? Item { get; private set; }

    /// <summary>Otvorí položku v hlavnom okne (tlačidlo Otvoriť).</summary>
    public event EventHandler<FileSystemItem>? OpenRequested;

    public async void Show(FileSystemItem item, string details)
    {
        Item = item;
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        TitleText.Text = item.Name;
        Title = $"{item.Name} – Quick Look";
        OpenButton.Content = item.IsDirectory ? "Otvoriť priečinok" : "Otvoriť";
        PreviewImage.Source = null;
        TextHost.Visibility = Visibility.Collapsed;
        InfoPanel.Visibility = Visibility.Collapsed;
        LoadingText.Visibility = item.IsDirectory ? Visibility.Collapsed : Visibility.Visible;
        HandlerHost.Clear();
        HandlerHost.Visibility = Visibility.Collapsed;
        if (!IsVisible) Show();

        // PDF, Office, video…: skutočný náhľad cez preview handler Windows. Obrázky a text vlastným kódom (rýchlejšie),
        // súbory „len online" nie (handler by ich stiahol z OneDrive).
        if (!item.IsDirectory && UsePreviewHandler(item))
        {
            HandlerHost.Visibility = Visibility.Visible;
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);   // okno handlera už má rozmer
            if (await HandlerHost.ShowAsync(item.FullPath, token))
            {
                LoadingText.Visibility = Visibility.Collapsed;
                return;
            }
            if (token.IsCancellationRequested) return;
            HandlerHost.Visibility = Visibility.Collapsed;
        }

        var result = item.IsDirectory ? null : await PreviewLoader.LoadAsync(item, maxPixels: 1600, maxTextChars: 64 * 1024, token);
        if (token.IsCancellationRequested) return;
        LoadingText.Visibility = Visibility.Collapsed;

        if (result?.Text is { } text)
        {
            PreviewText.Text = text;
            TextHost.ScrollToTop();
            TextHost.Visibility = Visibility.Visible;
        }
        else if (result?.Image is { } image && (result.IsPhoto || !item.IsDirectory))
        {
            PreviewImage.Source = image;
            // Miniatúra zo Shellu (PDF, video…) nie je fotka: zobraziť aj údaje.
            if (!result.IsPhoto) ShowInfo(item, details, folder: false, keepImage: true);
        }
        else
        {
            ShowInfo(item, details, folder: item.IsDirectory, keepImage: false);
        }
    }

    private static bool UsePreviewHandler(FileSystemItem item)
    {
        if (item.Cloud == CloudState.OnlineOnly) return false;
        var ext = System.IO.Path.GetExtension(item.Name);
        // Webové stránky: vykreslená stránka (HTML preview handler Windows), nie zdrojový kód. Ak handler nie je, ukáže sa text.
        if (PreviewLoader.WebExtensions.Contains(ext)) return true;
        return !PreviewLoader.ImageExtensions.Contains(ext) && !PreviewLoader.TextExtensions.Contains(ext);
    }

    private void ShowInfo(FileSystemItem item, string details, bool folder, bool keepImage)
    {
        if (keepImage) return;
        FolderIcon.Visibility = folder ? Visibility.Visible : Visibility.Collapsed;
        InfoName.Text = item.Name;
        InfoDetails.Text = details;
        InfoPanel.Visibility = Visibility.Visible;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnOpenClick(object sender, RoutedEventArgs e)
    {
        if (Item is { } item) OpenRequested?.Invoke(this, item);
    }

    protected override void OnClosed(EventArgs e)
    {
        _cts?.Cancel();
        HandlerHost.Clear();
        base.OnClosed(e);
    }
}
