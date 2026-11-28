using System.Windows;
using Microsoft.Win32;

namespace FinderApp;

public partial class App : Application
{
    public static bool IsDark { get; private set; }
    public static AppOptions Options { get; private set; } = new();
    public static AppSettings Settings { get; private set; } = new();
    public static Finder.Core.Tags.TagStore Tags { get; private set; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        Options = AppOptions.Parse(e.Args);
        Settings = AppSettings.Load();
        if (Options.SidebarAccent) Settings.SidebarStyle = "gray-blue";
        if (Options.SidebarStyle is { } sidebar) Settings.SidebarStyle = sidebar;
        if (Options.TabStyle is { } tabs) Settings.TabStyle = tabs;
        Tags = AppSettings.LoadTags();
        foreach (var (path, tag) in Options.Tags) Tags.Toggle(System.IO.Path.GetFullPath(path, System.IO.Path.GetFullPath(Options.StartPath ?? ".")), tag);
        Tags.Changed += (_, _) => AppSettings.SaveTags(Tags);
        SetTheme(Options.Theme switch
        {
            "dark" => true,
            "light" => false,
            _ => IsSystemDark(),
        });
        base.OnStartup(e);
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
