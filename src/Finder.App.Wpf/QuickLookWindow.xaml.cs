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
        _mediaTimer.Tick += (_, _) => UpdateMediaTime();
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
        StopMedia();
        if (!IsVisible) Show();

        // Video a zvuk: prehrať (nie pri súboroch „len online", tie by sa sťahovali).
        if (!item.IsDirectory && item.Cloud != CloudState.OnlineOnly
            && PreviewLoader.MediaExtensions.Contains(System.IO.Path.GetExtension(item.Name)))
        {
            LoadingText.Visibility = Visibility.Collapsed;
            AudioGlyph.Visibility = PreviewLoader.AudioExtensions.Contains(System.IO.Path.GetExtension(item.Name))
                ? Visibility.Visible : Visibility.Collapsed;
            MediaHost.Visibility = Visibility.Visible;
            Player.Source = new Uri(item.FullPath);
            Player.Play();
            _playing = true;
            UpdatePlayGlyph();
            _mediaTimer.Start();
            return;
        }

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

    // ---------------------------------------------------------------- prehrávač

    private readonly System.Windows.Threading.DispatcherTimer _mediaTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool _playing;
    private bool _seeking;

    private void StopMedia()
    {
        _mediaTimer.Stop();
        if (Player.Source is not null)
        {
            Player.Stop();
            Player.Close();
            Player.Source = null;
        }
        _playing = false;
        MediaHost.Visibility = Visibility.Collapsed;
    }

    private void OnMediaOpened(object sender, RoutedEventArgs e)
    {
        MediaSeek.Maximum = Player.NaturalDuration.HasTimeSpan ? Player.NaturalDuration.TimeSpan.TotalSeconds : 1;
        // Zvuk bez obrazu: ostane ikonka; video: ikonka preč.
        if (Player.HasVideo) AudioGlyph.Visibility = Visibility.Collapsed;
        UpdateMediaTime();
    }

    private void OnMediaEnded(object sender, RoutedEventArgs e)
    {
        Player.Stop();
        _playing = false;
        UpdatePlayGlyph();
        UpdateMediaTime();
    }

    private void OnMediaFailed(object sender, ExceptionRoutedEventArgs e)
    {
        if (Item is not { } item) return;
        StopMedia();
        // Kodek chýba (napr. HEVC, MKV bez rozšírení): aspoň miniatúra a údaje.
        InfoName.Text = item.Name;
        InfoDetails.Text = "Toto video sa nedá prehrať (Windows nemá potrebný kodek). Otvorte ho v prehrávači.";
        FolderIcon.Visibility = Visibility.Collapsed;
        InfoPanel.Visibility = Visibility.Visible;
    }

    private void OnPlayClick(object sender, RoutedEventArgs e)
    {
        if (Player.Source is null) return;
        if (_playing) Player.Pause();
        else Player.Play();
        _playing = !_playing;
        UpdatePlayGlyph();
    }

    private void OnSeekChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_seeking || Player.Source is null) return;
        Player.Position = TimeSpan.FromSeconds(e.NewValue);
        UpdateMediaTime();
    }

    private void UpdatePlayGlyph() => PlayGlyph.Text = _playing ? "\uE769" : "\uE768";   // Pause / Play

    private void UpdateMediaTime()
    {
        var position = Player.Position;
        var total = Player.NaturalDuration.HasTimeSpan ? Player.NaturalDuration.TimeSpan : TimeSpan.Zero;
        MediaTime.Text = $"{Format(position)} / {Format(total)}";
        _seeking = true;
        MediaSeek.Value = Math.Min(position.TotalSeconds, MediaSeek.Maximum);
        _seeking = false;
    }

    private static string Format(TimeSpan time) =>
        time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");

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
        StopMedia();
        base.OnClosed(e);
    }
}
