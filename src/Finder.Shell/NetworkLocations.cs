using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Finder.Shell;

/// <summary>Sieťové umiestnenie z Prieskumníka („Pridať sieťové umiestnenie"): názov a cesta UNC bez písmena jednotky.</summary>
public sealed record NetworkLocation(string Name, string Path);

/// <summary>
/// Sieťové umiestnenia sú v %APPDATA%\Microsoft\Windows\Network Shortcuts: priečinok s desktop.ini a target.lnk
/// (alebo starší samotný .lnk). Číta sa len odkaz, server sa nekontaktuje (nedostupný server by inak zdržal panel).
/// Umiestnenia FTP a webové (http) Finder neotvára, preto sa vynechajú.
/// </summary>
public static class NetworkLocations
{
    public static string Folder => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Windows", "Network Shortcuts");

    /// <summary>Podpis priečinka (zmena = prestavať ľavý panel). Lacné: len názvy položiek.</summary>
    public static string Signature()
    {
        try
        {
            return Directory.Exists(Folder) ? string.Join("|", Directory.EnumerateFileSystemEntries(Folder).Order(StringComparer.OrdinalIgnoreCase)) : "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    public static IReadOnlyList<NetworkLocation> Read()
    {
        var shortcuts = new List<(string Name, string Lnk)>();
        try
        {
            if (!Directory.Exists(Folder)) return Array.Empty<NetworkLocation>();
            foreach (var dir in Directory.EnumerateDirectories(Folder))
            {
                var target = System.IO.Path.Combine(dir, "target.lnk");
                if (File.Exists(target)) shortcuts.Add((System.IO.Path.GetFileName(dir), target));
            }
            foreach (var lnk in Directory.EnumerateFiles(Folder, "*.lnk"))
                shortcuts.Add((System.IO.Path.GetFileNameWithoutExtension(lnk), lnk));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<NetworkLocation>();
        }
        if (shortcuts.Count == 0) return Array.Empty<NetworkLocation>();

        List<NetworkLocation> Resolve() => shortcuts
            .Select(s => Target(s.Lnk) is { } path && path.StartsWith(@"\\", StringComparison.Ordinal) ? new NetworkLocation(s.Name, path.TrimEnd('\\')) : null)
            .OfType<NetworkLocation>()
            .OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        // COM odkazov potrebuje STA; UI vlákno ním je (krátke – len čítanie súborov .lnk), inak vlákno shellu.
        return Thread.CurrentThread.GetApartmentState() == ApartmentState.STA ? Resolve() : ShellThread.Default.RunAsync(Resolve).GetAwaiter().GetResult();
    }

    private static string? Target(string lnkPath)
    {
        var link = (IShellLinkW)new ShellLinkCoClass();
        try
        {
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Load(lnkPath, 0);
            var buffer = new StringBuilder(1024);
            link.GetPath(buffer, buffer.Capacity, IntPtr.Zero, 0x4 /* SLGP_RAWPATH */);
            return buffer.Length == 0 ? null : buffer.ToString();
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            Marshal.ReleaseComObject(link);
        }
    }
}
