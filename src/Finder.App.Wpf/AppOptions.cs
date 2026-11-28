namespace FinderApp;

/// <summary>
/// Parametre príkazového riadka (hlavne pre CI a automatické screenshoty):
///   --open &lt;priečinok&gt;   --select &lt;názov položky v poslednom stĺpci&gt;
///   --theme light|dark   --screenshot &lt;súbor.png&gt; (uloží okno do PNG a skončí)
/// </summary>
public sealed class AppOptions
{
    public string? StartPath { get; init; }
    public string? SelectName { get; init; }
    public string? ScreenshotPath { get; init; }
    public string? Theme { get; init; }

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
            SelectName = Get("--select"),
            ScreenshotPath = Get("--screenshot"),
            Theme = Get("--theme")?.ToLowerInvariant(),
        };
    }
}
