namespace Finder.Shell;

/// <summary>Nedávne položky Windows: to isté, čo robí Prieskumník pri otvorení súboru alebo priečinka.</summary>
public static class RecentDocs
{
    private const uint SHARD_PATHW = 3;

    /// <summary>Zapíše cestu do Recent (mimo UI vlákna, chyby ignoruje). Nevolá sa pre virtuálne miesta.</summary>
    public static void Add(string path)
    {
        _ = ShellThread.Default.RunAsync(() =>
        {
            try { NativeMethods.SHAddToRecentDocs(SHARD_PATHW, path); }
            catch (Exception) { }
            return true;
        });
    }
}
