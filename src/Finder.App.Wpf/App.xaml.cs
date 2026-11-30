using System.Windows;
using Microsoft.Win32;

namespace FinderApp;

public partial class App : Application
{
    public static bool IsDark { get; private set; }
    public static AppOptions Options { get; private set; } = new();
    public static AppSettings Settings { get; private set; } = new();
    public static Finder.Core.Tags.TagStore Tags { get; private set; } = new();

    /// <summary>Priečinok alebo súbor z príkazového riadka (spustenie namiesto Prieskumníka). Null = nič.</summary>
    public static Finder.Core.Integration.LaunchRequest? Launch { get; private set; }

    /// <summary>
    /// Finder namiesto Prieskumníka: po presune programu opraví cestu v registroch. Ak ich používateľ zmazal
    /// (skript „Vrátiť Prieskumníka.cmd"), nastavenie sa vypne – nikdy sa samo nezapne znova.
    /// </summary>
    private static void KeepExplorerIntegration()
    {
        if (!Settings.ReplaceExplorer || Environment.ProcessPath is not { } exe) return;
        try
        {
            if (!Finder.Shell.ExplorerIntegration.IsAnyPresent())
            {
                Settings.ReplaceExplorer = false;
                Settings.Save();
            }
            else if (!Finder.Shell.ExplorerIntegration.IsEnabled(exe))
            {
                Finder.Shell.ExplorerIntegration.Enable(exe);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            LogError(ex);
        }
    }

    /// <summary>
    /// --explorer-on / --explorer-off / --write-restore-script &lt;priečinok&gt;: volá inštalátor (Inno Setup) a odkazy
    /// v ponuke Štart. Nič sa nezobrazí. Vráti kód ukončenia, alebo null, ak to nie je príkaz inštalátora.
    /// </summary>
    private static int? RunSetupCommand(string[] args)
    {
        bool Has(string name) => args.Any(a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
        try
        {
            var appData = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FinderForWindows");
            if (Has("--write-restore-script"))
            {
                var index = Array.FindIndex(args, a => a.Equals("--write-restore-script", StringComparison.OrdinalIgnoreCase));
                var folder = index + 1 < args.Length ? args[index + 1] : appData;
                Finder.Shell.ExplorerIntegration.WriteRestoreScript(folder);
                return 0;
            }
            if (Has("--explorer-on") && Environment.ProcessPath is { } exe)
            {
                Finder.Shell.ExplorerIntegration.Enable(exe);
                Finder.Shell.ExplorerIntegration.WriteRestoreScript(appData);
                var settings = AppSettings.Load();
                settings.ReplaceExplorer = true;
                settings.Save();
                return 0;
            }
            if (Has("--explorer-off"))
            {
                Finder.Shell.ExplorerIntegration.Disable();
                var settings = AppSettings.Load();
                settings.ReplaceExplorer = false;
                settings.Save();
                return 0;
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            LogError(ex);
            return 1;
        }
        return null;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        Options = AppOptions.Parse(e.Args);
        // Príkazy pre inštalátor (bez okna): zapnúť / vypnúť Finder namiesto Prieskumníka, uložiť záchranný skript.
        Loc.SetLanguage(Loc.Resolve(null, System.Globalization.CultureInfo.CurrentUICulture), System.Globalization.CultureInfo.CurrentCulture);
        if (RunSetupCommand(e.Args) is { } exitCode)
        {
            Environment.Exit(exitCode);
            return;
        }
        Launch = Finder.Core.Integration.LaunchRequest.Parse(e.Args, System.IO.File.Exists);
        // Jedna inštancia: ďalšie spustenie (dvojklik na priečinok, Win+E) otvorí kartu v bežiacom Finderi.
        if (Options.ScreenshotPath is null && !SingleInstance.TryBecomePrimary(e.Args))
        {
            Environment.Exit(0);
            return;
        }
        DispatcherUnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => LogError(args.ExceptionObject as Exception);
        Settings = AppSettings.Load();
        ApplyLanguage(Options.Language ?? Settings.Language);
        if (Options.SidebarAccent) Settings.SidebarStyle = "gray-blue";
        if (Options.SidebarStyle is { } sidebar) Settings.SidebarStyle = sidebar;
        if (Options.TabStyle is { } tabs)
        {
            Settings.TabStyle = tabs == "both-bottom" ? "both" : tabs;
            if (tabs == "both-bottom") Settings.TabStripeBottom = true;
        }
        if (Options.TabStripe is { } stripe) Settings.TabStripeBottom = stripe == "bottom";
        if (Options.GroupBy is { } group) Settings.GroupBy = group;
        if (Options.FolderSizes) Settings.CalculateFolderSizes = true;
        if (Options.IconSize is { } iconSize) Settings.ViewOptions["*"] = new ViewOptions { IconSize = iconSize };
        Tags = AppSettings.LoadTags();
        if (Options.ScreenshotPath is null)
        {
            SingleInstance.Listen(args => Dispatcher.BeginInvoke(() =>
            {
                // Nové okno vedľa naposledy aktívneho okna Findra.
                var from = Windows.OfType<MainWindow>().FirstOrDefault(w => w.IsActive) ?? Windows.OfType<MainWindow>().LastOrDefault();
                FinderApp.MainWindow.OpenFromOtherInstance(args, from);
            }));
            KeepExplorerIntegration();
        }
        // Sieť doplní počítače aj zo zdieľaných priečinkov v Obľúbených (\\Mac\Home → \\Mac).
        Finder.Shell.VirtualFolderProvider.KnownUncPaths = () => Settings.Favorites?.ToArray() ?? Array.Empty<string>();
        foreach (var (path, tag) in Options.Tags) Tags.Toggle(System.IO.Path.GetFullPath(path, System.IO.Path.GetFullPath(Options.StartPath ?? ".")), tag);
        Tags.Changed += (_, _) => AppSettings.SaveTags(Tags);
        // Štítky aj pri súbore (prúd NTFS), aby prežili presun mimo aplikácie. V režime screenshotu nie.
        if (Options.ScreenshotPath is null)
            Tags.ItemTagsChanged += (_, path) =>
            {
                var names = Tags.NamesOf(path);
                _ = Task.Run(() => Finder.Shell.TagStreams.Write(path, names));
            };
        SetTheme(Options.Theme switch
        {
            "dark" => true,
            "light" => false,
            _ => IsSystemDark(),
        });
        base.OnStartup(e);
    }

    private static string ErrorLog => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FinderForWindows", "error.log");

    /// <summary>
    /// Neočakávaná chyba na UI vlákne: zapíše sa do error.log, používateľ dostane hlásenie a aplikácia beží ďalej
    /// (namiesto tichého pádu). V režime screenshotu sa chyba len vypíše.
    /// </summary>
    private void OnUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        LogError(e.Exception);
        e.Handled = true;
        if (Options.ScreenshotPath is not null) return;
        MessageBox.Show(F("Nastala neočakávaná chyba:\n{0}\n\nPodrobnosti sú v súbore {1}", e.Exception.Message, ErrorLog),
            "Finder", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private static void LogError(Exception? ex)
    {
        if (ex is null) return;
        Console.Error.WriteLine(ex);
        try
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ErrorLog)!);
            System.IO.File.AppendAllText(ErrorLog, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (Exception logEx) when (logEx is System.IO.IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Prepne farebnú tému výmenou slovníka so štetcami (DynamicResource ich okamžite prekreslí).</summary>
    public static void SetTheme(bool dark)
    {
        IsDark = dark;
        var dictionary = new ResourceDictionary
        {
            Source = new Uri(dark ? "Themes/Dark.xaml" : "Themes/Light.xaml", UriKind.Relative),
        };
        var merged = Current.Resources.MergedDictionaries;
        merged.Clear();
        merged.Add(dictionary);
        ApplyAppearance();
    }

    /// <summary>
    /// Voliteľný vzhľad: ľavý panel (sivý / sivý s modrým výberom / modrý s tmavšími modrými ikonami a výberom)
    /// a pruh kariet (tmavší). Kľúče sa nastavia nad slovníkom témy, takže fungujú vo svetlej aj tmavej.
    /// </summary>
    /// <summary>
    /// Jazyk aplikácie ("auto"/null = podľa Windowsu). Hebrejčina a arabčina zrkadlia všetky okná (sprava doľava).
    /// Volá sa raz pri štarte pred vytvorením okien; zmena v Nastaveniach platí po reštarte.
    /// </summary>
    /// <summary>Šípky (Segoe Fluent Icons), ktoré pri písaní sprava doľava ukazujú opačne: späť, dopredu, ‹ › (tlačidlo prehrať ostáva).</summary>
    private static readonly Dictionary<char, char> MirroredGlyphs = new()
    {
        ['\uE72B'] = '\uE72A', ['\uE72A'] = '\uE72B',   // späť ↔ dopredu
        ['\uE76B'] = '\uE76C', ['\uE76C'] = '\uE76B',   // ‹ ↔ ›
    };

    /// <summary>Koľko šípok sa otočilo (kontrola v CI).</summary>
    internal static int MirroredGlyphCount;

    private static void ApplyLanguage(string? setting)
    {
        var ui = System.Globalization.CultureInfo.CurrentUICulture;
        Loc.SetLanguage(Loc.Resolve(setting, ui), System.Globalization.CultureInfo.CurrentCulture);
        System.Threading.Thread.CurrentThread.CurrentUICulture = Loc.Culture;
        if (!Loc.IsRightToLeft) return;
        // Zrkadlené okno: obrázky, video a ikony súborov sa nesmú prevrátiť; šípky (späť, ďalej, ›) áno.
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.Image), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, _) => ((FrameworkElement)sender).FlowDirection = FlowDirection.LeftToRight));
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.MediaElement), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, _) => ((FrameworkElement)sender).FlowDirection = FlowDirection.LeftToRight));
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.TextBlock), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, _) =>
            {
                // Symboly písma sa pri písaní sprava doľava nezrkadlia: vymeniť za opačnú šípku.
                if (sender is System.Windows.Controls.TextBlock { Text: [var glyph] } block
                    && MirroredGlyphs.TryGetValue(glyph, out var mirrored)
                    && !System.Windows.Data.BindingOperations.IsDataBound(block, System.Windows.Controls.TextBlock.TextProperty))
                {
                    block.Text = mirrored.ToString();
                    MirroredGlyphCount++;
                }
            }));
        // Každé okno sprava doľava: hlavné okná si to nastavia v konštruktore (bez preblikávania), ostatné pri načítaní.
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, _) => ((Window)sender).FlowDirection = FlowDirection.RightToLeft));
    }

    public static void ApplyAppearance()
    {
        var theme = Current.Resources.MergedDictionaries[0];
        var sidebar = Settings.EffectiveSidebarStyle;
        Current.Resources["FinderSidebarPanelBrush"] = theme[sidebar == "blue" ? "FinderSidebarBlueBrush" : "FinderSidebarBrush"];
        Current.Resources["FinderSidebarSelectionBrush"] = theme[sidebar switch
        {
            "blue" => "FinderSidebarBlueSelectionBrush",
            "gray-blue" => "FinderSelectionActiveBrush",
            _ => "FinderSelectionInactiveBrush",
        }];
        Current.Resources["FinderSidebarIconBrush"] = theme[sidebar == "blue" ? "FinderSidebarBlueIconBrush" : "FinderAccentBrush"];
        var tabs = Settings.EffectiveTabStyle;
        Current.Resources["FinderTabBarBrush"] = theme[tabs is "dark" or "both" ? "FinderTitleBarDarkBrush" : "FinderTitleBarBrush"];
    }

    private static bool IsSystemDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
        }
        catch
        {
            return false;
        }
    }
}
