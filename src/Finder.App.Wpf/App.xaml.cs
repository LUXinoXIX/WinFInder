using System.Windows;
using Finder.Core.Appearance;
using Microsoft.Win32;

namespace FinderApp;

public partial class App : Application
{
    public static bool IsDark { get; private set; }
    public static AppOptions Options { get; private set; } = new();
    public static AppSettings Settings { get; private set; } = new();
    public static Finder.Core.Tags.TagStore Tags { get; private set; } = new();

    /// <summary>Farby a symboly priečinkov (pravý klik na priečinok).</summary>
    public static Finder.Core.Appearance.FolderStyles FolderStyles { get; private set; } = new();
    /// <summary>Zásobník súborov, spoločný pre všetky okná (MainWindow.Shelf.cs).</summary>
    public static Finder.Core.Operations.FileShelf Shelf { get; private set; } = new();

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
        SessionEnding += (_, _) => FinderApp.MainWindow.SaveSession(final: true);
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
        if (Options.Style is { } appearance) Settings.AppearanceStyle = AppearanceStyles.Get(appearance).Id;
        if (Options.GroupBy is { } group) Settings.GroupBy = group;
        if (Options.FolderSizes) Settings.CalculateFolderSizes = true;
        if (Options.IconSize is { } iconSize) Settings.ViewOptions["*"] = new ViewOptions { IconSize = iconSize };
        Tags = AppSettings.LoadTags();
        FolderStyles = new(Settings.FolderStyles);
        FolderStyles.Changed += (_, _) =>
        {
            Settings.FolderStyles = new(FolderStyles.Items);
            Settings.Save();
        };
        Shelf = new Finder.Core.Operations.FileShelf(Options.Shelf.Count > 0
            ? Options.Shelf.Select(p => System.IO.Path.GetFullPath(p, System.IO.Path.GetFullPath(Options.StartPath ?? ".")))
                .Select(p => new Finder.Core.Operations.ShelfItem(p, System.IO.Directory.Exists(p)))
            : Settings.Shelf);
        Shelf.Changed += (_, _) =>
        {
            Settings.Shelf = Shelf.Items.ToList();
            Settings.Save();
        };
        if (Options.ScreenshotPath is null)
        {
            SingleInstance.Listen(args => Dispatcher.BeginInvoke(() =>
            {
                // Nové okno vedľa naposledy aktívneho okna Findra.
                var from = Windows.OfType<MainWindow>().FirstOrDefault(w => w.IsActive) ?? Windows.OfType<MainWindow>().LastOrDefault();
                FinderApp.MainWindow.OpenFromOtherInstance(args, from);
            }));
            KeepExplorerIntegration();
            Exit += (_, _) => RemoteFiles.CleanUp();
            _ = System.Threading.Tasks.Task.Run(RemoteFiles.DeleteOld);
            TaskbarJumpList.Schedule();   // ponuka ikony na paneli úloh: Pripnuté, Často používané
            DialogSwitcher.Apply();       // Ctrl+G a tlačidlo pri dialógoch Otvoriť / Uložiť ako iných aplikácií
        }
        Updater.Start();                  // aktualizácie z GitHub Release: prvá kontrola o 60 s, potom každé 4 h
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

    internal static void LogError(Exception? ex)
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
        // Štýl vzhľadu: vlastné farby ako ďalší slovník nad témou (posledný zlúčený slovník má prednosť).
        var style = AppearanceStyles.Get(Settings.AppearanceStyle);
        if (style.HasOverlay)
        {
            var name = char.ToUpperInvariant(style.Id[0]) + style.Id[1..];
            merged.Add(new ResourceDictionary
            {
                Source = new Uri($"Themes/Styles/{name}.{(dark ? "Dark" : "Light")}.xaml", UriKind.Relative),
            });
        }
        ApplyAppearance();
    }

    /// <summary>Prepne štýl vzhľadu (Klasický, Fluent Mica, Finder hybrid, Kompaktný) za behu.</summary>
    public static void SetAppearanceStyle(string? id)
    {
        Settings.AppearanceStyle = AppearanceStyles.Get(id).Id;
        SetTheme(IsDark);
    }

    /// <summary>
    /// Voliteľný vzhľad: ľavý panel (sivý / sivý s modrým výberom / modrý s tmavšími modrými ikonami a výberom)
    /// a pruh kariet (tmavší). Kľúče sa nastavia nad slovníkom témy, takže fungujú vo svetlej aj tmavej.
    /// </summary>
    /// <summary>
    /// Jazyk aplikácie ("auto"/null = podľa Windowsu). Hebrejčina a arabčina zrkadlia všetky okná (sprava doľava).
    /// Volá sa raz pri štarte pred vytvorením okien; zmena v Nastaveniach platí po reštarte.
    /// </summary>
    private static void ApplyLanguage(string? setting)
    {
        var ui = System.Globalization.CultureInfo.CurrentUICulture;
        Loc.SetLanguage(Loc.Resolve(setting, ui), System.Globalization.CultureInfo.CurrentCulture);
        System.Threading.Thread.CurrentThread.CurrentUICulture = Loc.Culture;
        // Sprava doľava: každé okno si nastaví FlowDirection v konštruktore; šípky vyberá Glyphs
        // (symboly písma sa nezrkadlia), obrázky WPF pri zrkadlení neprevracia.
    }

    public static void ApplyAppearance()
    {
        var merged = Current.Resources.MergedDictionaries;
        var theme = merged[0];
        var overlay = merged.Count > 1 ? merged[^1] : null;
        // Kľúč zo slovníka štýlu, inak z témy. Štýl s vlastným panelom / pruhom kariet má prednosť pred voľbami nižšie.
        object Res(string key) => overlay is not null && overlay.Contains(key) ? overlay[key] : theme[key];
        object Pick(string fixedKey, string fallbackKey) => overlay is not null && overlay.Contains(fixedKey) ? overlay[fixedKey] : Res(fallbackKey);

        var sidebar = Settings.EffectiveSidebarStyle;
        Current.Resources["FinderSidebarPanelBrush"] = Pick("FinderSidebarPanelBrush", sidebar == "blue" ? "FinderSidebarBlueBrush" : "FinderSidebarBrush");
        Current.Resources["FinderSidebarSelectionBrush"] = Pick("FinderSidebarSelectionBrush", sidebar switch
        {
            "blue" => "FinderSidebarBlueSelectionBrush",
            "gray-blue" => "FinderSelectionActiveBrush",
            _ => "FinderSelectionInactiveBrush",
        });
        Current.Resources["FinderSidebarIconBrush"] = Pick("FinderSidebarIconBrush", sidebar == "blue" ? "FinderSidebarBlueIconBrush" : "FinderAccentBrush");
        var tabs = Settings.EffectiveTabStyle;
        Current.Resources["FinderTabBarBrush"] = Pick("FinderTabBarBrush", tabs is "dark" or "both" ? "FinderTitleBarDarkBrush" : "FinderTitleBarBrush");
        ApplyMetrics(AppearanceStyles.Get(Settings.AppearanceStyle));
    }

    /// <summary>Rozmery štýlu (Finder.Core.Appearance) ako zdroje pre DynamicResource v App.xaml a MainWindow.xaml.</summary>
    private static void ApplyMetrics(AppearanceStyle style)
    {
        var r = Current.Resources;
        r["FinderRowHeight"] = style.RowHeight;
        r["FinderListRowHeight"] = style.ListRowHeight;
        r["FinderSidebarRowHeight"] = style.SidebarRowHeight;
        r["FinderControlRadius"] = new CornerRadius(style.ControlRadius);
        r["FinderRowRadius"] = new CornerRadius(style.RowRadius);
        r["FinderFieldRadius"] = new CornerRadius(style.FieldRadius);
        r["FinderFieldRadiusSmall"] = new CornerRadius(Math.Min(style.FieldRadius, style.ControlRadius + 2));
        r["FinderSelectionPillOpacity"] = style.SelectionPill ? 1.0 : 0.0;
        var floating = style.SidebarInset > 0;
        r["FinderSidebarMargin"] = floating ? new Thickness(style.SidebarInset, 0, style.SidebarInset, style.SidebarInset) : new Thickness(0);
        r["FinderSidebarCornerRadius"] = new CornerRadius(style.SidebarRadius);
        // Priliehajúci panel má čiaru hore; plávajúci a panel na spoločnom pozadí (Fluent) nie.
        r["FinderSidebarBorderThickness"] = floating || style.ContentRadius > 0 ? new Thickness(0) : new Thickness(0, 1, 0, 0);
        r["FinderContentCornerRadius"] = new CornerRadius(style.ContentRadius, 0, 0, 0);
        r["FinderColumnHeaderVisibility"] = style.ColumnHeaders ? Visibility.Visible : Visibility.Collapsed;
        r["FinderRowDetailsVisibility"] = style.RowDetails ? Visibility.Visible : Visibility.Collapsed;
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
