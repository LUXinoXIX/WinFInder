using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using Finder.Core.Updates;

namespace FinderApp;

/// <summary>
/// Automatické aktualizácie (docs/handoff.md, časť „Aktualizácie"): 60 s po štarte a potom každé 4 h stiahne
/// <c>latest.json</c> z GitHub Release <c>latest-build</c>; ak je novšia verzia, stiahne inštalátor na pozadí
/// a v lište ukáže „Aktualizovať". Klik: Finder uloží okná, spustí inštalátor ticho a skončí; inštalátor ho spustí znova.
/// Adresa sa do programu dostane len pri zostavení v CI (<c>-p:UpdateFeed=…</c>); lokálne zostavenie sa neaktualizuje.
/// Prenosný .exe (bez inštalátora) dostane len odkaz na stiahnutie. Chyby len do error.log, nikdy nie hlásenie.
/// </summary>
internal static class Updater
{
    public enum Status { Off, Idle, Checking, UpToDate, Downloading, Ready, Available, Failed }

    public static Status State { get; private set; } = Status.Off;

    /// <summary>Nová verzia (pri Downloading, Ready, Available).</summary>
    public static string? NewVersion { get; private set; }

    public static double Progress { get; private set; }

    /// <summary>Zmena stavu (vždy na UI vlákne).</summary>
    public static event Action? Changed;

    public static string CurrentVersion { get; } =
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";

    /// <summary>Adresa vydaní z CI (AssemblyMetadata „UpdateFeed"), null = lokálne zostavenie.</summary>
    public static string? Feed { get; } = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == "UpdateFeed" && !string.IsNullOrWhiteSpace(a.Value))?.Value;

    /// <summary>Nainštalované cez inštalátor (dá sa aktualizovať samo); inak len odkaz na stiahnutie.</summary>
    public static bool IsInstalled { get; } = UpdateInstaller.IsInstalled(Environment.ProcessPath, File.Exists);

    /// <summary>Aktualizácie majú zmysel (verzia z CI, nie screenshot). Pri ukážke (--update-demo) vždy.</summary>
    public static bool IsAvailable => _demo || (Feed is not null && App.Options.ScreenshotPath is null);

    private static string Folder => Path.Combine(SettingsDialog.LocalFolder, "Updates");

    private static readonly HttpClient Http = CreateHttp();
    private static DispatcherTimer? _timer;
    private static string? _setupPath;
    private static bool _demo;

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"FinderForWindows/{CurrentVersion}");
        return http;
    }

    /// <summary>Spustí plánovanú kontrolu (ak je zapnutá v Nastaveniach). Volá sa raz pri štarte.</summary>
    public static void Start()
    {
        if (App.Options.UpdateDemo is { } demo)
        {
            _demo = true;
            NewVersion = demo;
            State = Status.Ready;
            return;
        }
        if (!IsAvailable) return;
        State = Status.Idle;
        Schedule();
    }

    /// <summary>Zapnutie / vypnutie automatickej kontroly v Nastaveniach.</summary>
    public static void Schedule()
    {
        if (!IsAvailable || _demo) return;
        _timer?.Stop();
        _timer = null;
        if (!App.Settings.AutoUpdate) return;
        // Prvá kontrola o 60 s (štart a obnovenie okien majú prednosť), potom každé 4 hodiny.
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        _timer.Tick += async (_, _) =>
        {
            _timer.Interval = TimeSpan.FromHours(4);
            await CheckAsync();
        };
        _timer.Start();
    }

    /// <summary>Skontroluje a prípadne stiahne novú verziu. <paramref name="manual"/> = tlačidlo „Skontrolovať aktualizácie".</summary>
    public static async Task CheckAsync(bool manual = false)
    {
        if (!IsAvailable || _demo || Feed is null) return;
        if (State is Status.Checking or Status.Downloading) return;
        if (State == Status.Ready && _setupPath is not null && File.Exists(_setupPath)) return;
        var cancellation = CancellationToken.None;
        var client = new UpdateClient(Http, Feed);
        try
        {
            SetState(Status.Checking);
            var manifest = await client.CheckAsync(CurrentVersion, cancellation);
            if (manifest is null)
            {
                SetState(manual ? Status.UpToDate : Status.Idle);
                return;
            }
            NewVersion = UpdateVersion.Display(manifest.Version);
            if (!IsInstalled)
            {
                SetState(Status.Available);
                return;
            }
            Progress = 0;
            SetState(Status.Downloading);
            var progress = new Progress<double>(p =>
            {
                Progress = p;
                Changed?.Invoke();
            });
            _setupPath = await Task.Run(() => client.DownloadAsync(manifest, Folder, progress, cancellation), cancellation);
            SetState(Status.Ready);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException
                                       or InvalidDataException or TaskCanceledException or OperationCanceledException)
        {
            App.LogError(new InvalidOperationException("Aktualizácia: " + ex.Message, ex));
            SetState(manual ? Status.Failed : Status.Idle);
        }
    }

    /// <summary>
    /// Nainštaluje pripravenú verziu: uloží okná a karty, spustí inštalátor ticho a ukončí Finder.
    /// Prenosná verzia otvorí stránku na stiahnutie.
    /// </summary>
    public static void Install()
    {
        if (_demo) return;
        if (State == Status.Available && Feed is not null)
        {
            Open(UpdateClient.ReleasePage(Feed));
            return;
        }
        if (State != Status.Ready || _setupPath is null || !File.Exists(_setupPath)) return;
        try
        {
            MainWindow.SaveSession(final: true);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_setupPath, UpdateInstaller.Arguments)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(_setupPath)!,
            });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            App.LogError(new InvalidOperationException("Aktualizácia: inštalátor sa nespustil: " + ex.Message, ex));
            SetState(Status.Failed);
            return;
        }
        Application.Current.Shutdown();
    }

    /// <summary>Text stavu pre O aplikácii.</summary>
    public static string StatusText => State switch
    {
        Status.Checking => T("Hľadám aktualizácie…"),
        Status.UpToDate => T("Máte najnovšiu verziu."),
        Status.Downloading => F("Sťahujem verziu {0}… {1:0} %", NewVersion, Progress * 100),
        Status.Ready => F("Verzia {0} je pripravená na inštaláciu.", NewVersion),
        Status.Available => F("Je k dispozícii verzia {0}.", NewVersion),
        Status.Failed => T("Aktualizácie sa nepodarilo skontrolovať. Skúste to neskôr."),
        _ => "",
    };

    private static void SetState(Status state)
    {
        State = state;
        Changed?.Invoke();
    }

    private static void Open(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            App.LogError(ex);
        }
    }
}
