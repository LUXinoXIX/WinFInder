using System.Runtime.InteropServices;
using Finder.Core.Integration;
using Microsoft.Win32;

namespace Finder.Shell;

/// <summary>
/// Zapne / vypne „Finder namiesto Prieskumníka" v registroch aktuálneho používateľa (HKCU). Nič systémové, bez správcu.
/// Pri zapnutí zálohuje pôvodné predvolené sloveso, vypnutie ho vráti. Záchrana bez Findra: „Vrátiť Prieskumníka.cmd".
/// </summary>
public static class ExplorerIntegration
{
    public static bool IsEnabled(string exe) => ExplorerReplacement.IsApplied(Read, exe);

    /// <summary>Niečo z nastavenia je v registroch (aj so starou cestou k programu)?</summary>
    public static bool IsAnyPresent()
    {
        foreach (var key in ExplorerReplacement.OwnedKeys())
        {
            using var k = Registry.CurrentUser.OpenSubKey(key);
            if (k is not null) return true;
        }
        return false;
    }

    public static void Enable(string exe)
    {
        using (var backup = Registry.CurrentUser.CreateSubKey(ExplorerReplacement.BackupKey))
        {
            for (var i = 0; i < ExplorerReplacement.ShellKeys.Length; i++)
            {
                var name = $"Default{i}";
                if (backup.GetValue(name) is not null) continue;   // záloha z prvého zapnutia sa neprepisuje
                if (Read(ExplorerReplacement.ShellKeys[i], "") is { Length: > 0 } previous && previous != ExplorerReplacement.Verb)
                    backup.SetValue(name, previous);
            }
        }
        foreach (var value in ExplorerReplacement.Values(exe))
        {
            using var key = Registry.CurrentUser.CreateSubKey(value.Key);
            key.SetValue(value.Name, value.Value);
        }
        Notify();
    }

    public static void Disable()
    {
        foreach (var key in ExplorerReplacement.OwnedKeys())
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false); }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
        }
        using var backup = Registry.CurrentUser.OpenSubKey(ExplorerReplacement.BackupKey);
        for (var i = 0; i < ExplorerReplacement.ShellKeys.Length; i++)
        {
            using var shell = Registry.CurrentUser.OpenSubKey(ExplorerReplacement.ShellKeys[i], writable: true);
            if (shell is null || shell.GetValue(null) as string != ExplorerReplacement.Verb) continue;
            if (backup?.GetValue($"Default{i}") is string previous) shell.SetValue(null, previous);
            else shell.DeleteValue("", throwOnMissingValue: false);
        }
        backup?.Close();
        Registry.CurrentUser.DeleteSubKeyTree(ExplorerReplacement.BackupKey, throwOnMissingSubKey: false);
        Notify();
    }

    /// <summary>Uloží záchranný skript do priečinka (napr. %LOCALAPPDATA%\FinderForWindows). Vráti jeho cestu.</summary>
    public static string WriteRestoreScript(string folder)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "Vrátiť Prieskumníka.cmd");
        File.WriteAllText(path, ExplorerReplacement.RestoreScript(), System.Text.Encoding.ASCII);
        return path;
    }

    private static string? Read(string key, string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(key);
        return k?.GetValue(name) as string;
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    /// <summary>SHCNE_ASSOCCHANGED: Prieskumník si hneď prečíta nové priradenia.</summary>
    private static void Notify() => SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
}
