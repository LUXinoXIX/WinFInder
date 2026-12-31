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
        if (Loc.IsRightToLeft) FlowDirection = FlowDirection.RightToLeft;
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
            if (e.Key is Key.Space or Key.Escape || (e.Key == Key.W && Keyboard.Modifiers == ModifierKeys.Control))
            {
                e.Handled = true;
                if (e.Key == Key.Escape && _fullScreen) ToggleFullScreen();
                else Close();
            }
            else if (HandleKey(e.Key)) e.Handled = true;
            else if (Owner is MainWindow main && main.TryWindowCommand(e)) e.Handled = true;   // Ctrl+T, Ctrl+N aj z Quick Look
        };
    }

    public FileSystemItem? Item { get; private set; }

    // ---------------------------------------------------------------- viac položiek (← → ako vo Finderi)

    private IReadOnlyList<FileSystemItem> _set = Array.Empty<FileSystemItem>();
    private int _setIndex;
    private Func<FileSystemItem, string>? _details;

    /// <summary>Quick Look má viac vybraných položiek: šípky ← → medzi nimi listujú.</summary>
    public bool HasSet => _set.Count > 1;

    /// <summary>Zobrazí výber viacerých položiek, začne položkou <paramref name="index"/>.</summary>
    public void ShowSet(IReadOnlyList<FileSystemItem> items, int index, Func<FileSystemItem, string> details)
    {
        _set = items;
        _details = details;
        _setIndex = Math.Clamp(index, 0, Math.Max(0, items.Count - 1));
        SetNavigation.Visibility = HasSet ? Visibility.Visible : Visibility.Collapsed;
        if (items.Count > 0) ShowCurrent();
    }

    /// <summary>Jedna položka (výber v hlavnom okne).</summary>
    public void ShowSingle(FileSystemItem item, string details)
    {
        _set = Array.Empty<FileSystemItem>();
        SetNavigation.Visibility = Visibility.Collapsed;
        Show(item, details);
    }

    public bool ContainsInSet(FileSystemItem item) => _set.Contains(item);

    public void Step(int delta)
    {
        if (!HasSet) return;
        _setIndex = (_setIndex + delta + _set.Count) % _set.Count;
        ShowCurrent();
    }

    private void ShowCurrent()
    {
        var item = _set[_setIndex];
        SetCounter.Text = F("{0} z {1}", _setIndex + 1, _set.Count);
        Show(item, _details?.Invoke(item) ?? "");
    }

    /// <summary>Klávesy, ktoré Quick Look spracuje sám (aj keď ich pošle hlavné okno).</summary>
    public bool HandleKey(Key key)
    {
        switch (key)
        {
            case Key.Left when HasSet:
                Step(-1);
                return true;
            case Key.Right when HasSet:
                Step(1);
                return true;
            case Key.F:
                ToggleFullScreen();
                return true;
            case Key.R when RotateButton.Visibility == Visibility.Visible:
                Rotate();
                return true;
        }
        return false;
    }

    private void OnPreviousClick(object sender, RoutedEventArgs e) => Step(-1);
    private void OnNextClick(object sender, RoutedEventArgs e) => Step(1);

    // ---------------------------------------------------------------- celá obrazovka, otočenie

    private bool _fullScreen;
    private Rect _normalBounds;

    private void OnFullScreenClick(object sender, RoutedEventArgs e) => ToggleFullScreen();

    /// <summary>Celá obrazovka monitora, na ktorom okno je (ako Quick Look na Macu). Esc / F späť.</summary>
    private void ToggleFullScreen()
    {
        _fullScreen = !_fullScreen;
        if (_fullScreen)
        {
            _normalBounds = new Rect(Left, Top, Width, Height);
            WindowState = WindowState.Maximized;
            Topmost = true;
        }
        else
        {
            Topmost = false;
            WindowState = WindowState.Normal;
            Left = _normalBounds.Left;
            Top = _normalBounds.Top;
            Width = _normalBounds.Width;
            Height = _normalBounds.Height;
        }
        FullScreenGlyph.Text = _fullScreen ? "\uE73F" : "\uE740";   // BackToWindow / FullScreen
        FullScreenButton.ToolTip = _fullScreen ? T("Zmenšiť (Esc)") : T("Celá obrazovka (F)");
    }

    private void OnRotateClick(object sender, RoutedEventArgs e) => Rotate();

    /// <summary>Otočí obrázok v náhľade o 90° doľava. Súbor sa nemení.</summary>
    private void Rotate() => ImageRotation.Angle = (ImageRotation.Angle + 270) % 360;

    /// <summary>Otvorí položku v hlavnom okne (tlačidlo Otvoriť).</summary>
    public event EventHandler<FileSystemItem>? OpenRequested;

    public async void Show(FileSystemItem item, string details)
    {
        // „Iba online": obsah sa kvôli náhľadu nesťahuje (rozhodnutie používateľa), povedať prečo je len ikona.
        if (!item.IsDirectory && item.Cloud == CloudState.OnlineOnly)
            details += "\n" + T("Iba online v OneDrive. Náhľad sa zobrazí po stiahnutí (Otvoriť).");
        var remote = Finder.Core.Remote.RemotePath.IsRemote(item.FullPath);
        if (remote && !item.IsDirectory) details += "\n" + T("Súbor je na serveri. Náhľad sa nesťahuje, súbor sa stiahne pri otvorení.");
        Item = item;
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        TitleText.Text = item.Name;
        Title = $"{item.Name} – Quick Look";
        OpenButton.Content = item.IsDirectory ? T("Otvoriť priečinok") : T("Otvoriť");
        PreviewImage.Source = null;
        ImageRotation.Angle = 0;
        RotateButton.Visibility = Visibility.Collapsed;
        TextHost.Visibility = Visibility.Collapsed;
        InfoPanel.Visibility = Visibility.Collapsed;
        LoadingText.Visibility = item.IsDirectory ? Visibility.Collapsed : Visibility.Visible;
        HandlerHost.Clear();
        HandlerHost.Visibility = Visibility.Collapsed;
        StopMedia();
        if (!IsVisible) Show();

        // Video a zvuk: prehrať (nie pri súboroch „len online", tie by sa sťahovali).
        if (!item.IsDirectory && !remote && item.Cloud != CloudState.OnlineOnly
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
        if (!item.IsDirectory && !remote && UsePreviewHandler(item))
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
            if (result.IsPhoto) RotateButton.Visibility = Visibility.Visible;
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
        InfoDetails.Text = T("Toto video sa nedá prehrať (Windows nemá potrebný kodek). Otvorte ho v prehrávači.");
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
        FolderIcon.Item = item;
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
