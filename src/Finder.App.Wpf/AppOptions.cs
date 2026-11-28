namespace FinderApp;

/// <summary>
/// Parametre príkazového riadka (hlavne pre CI a automatické screenshoty):
///   --open &lt;priečinok&gt;     otvorí priečinok, ten je prvý stĺpec
///   --select &lt;cesta&gt;       vyberie položku; relatívna cesta vo vnútri otvoreného priečinka,
///                         napr. "Projekty\Finder pre Windows\logo.png" (otvorí stĺpce po ceste)
///   --theme light|dark   --no-address (vypne adresný riadok)   --view list|icons|gallery
///   --screenshot &lt;súbor.png&gt; (uloží okno do PNG a skončí)
/// </summary>
public sealed class AppOptions
{
    public string? StartPath { get; init; }
    public string? SelectPath { get; init; }
    public string? ScreenshotPath { get; init; }
    public string? Theme { get; init; }
    public bool NoAddressBar { get; init; }
    public string? View { get; init; }

    public static AppOptions Parse(string[] args)
    {
        string? Get(string name)
        {
            for (var i = 0; i < args.Length - 1; i++)
                if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }

        return new AppOptions
        {
            StartPath = Get("--open"),
            SelectPath = Get("--select"),
            ScreenshotPath = Get("--screenshot"),
            Theme = Get("--theme")?.ToLowerInvariant(),
            View = Get("--view")?.ToLowerInvariant(),
            NoAddressBar = args.Any(a => a.Equals("--no-address", StringComparison.OrdinalIgnoreCase)),
        };
    }
}
