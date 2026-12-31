using System.IO;
using Microsoft.Win32;

namespace Finder.Shell;

/// <summary>
/// Nainštalované distribúcie WSL (Ubuntu, Debian, docker-desktop…) z registra aktuálneho používateľa, rovnako ako
/// Linux v Prieskumníkovi. Číta sa len register: otvorenie <c>\\wsl.localhost\Ubuntu</c> alebo wsl.exe by distribúciu spustilo.
/// </summary>
public static class WslDistros
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Lxss";
    private const int Installed = 1;   // State: 1 = nainštalovaná, 3 = inštaluje sa, 4 = odinštalúva sa

    /// <summary>Názvy distribúcií abecedne; prázdne, ak WSL nie je nainštalované.</summary>
    public static IReadOnlyList<string> Names()
    {
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(Key);
            if (root is null) return Array.Empty<string>();
            var names = new List<string>();
            foreach (var id in root.GetSubKeyNames())
            {
                using var distro = root.OpenSubKey(id);
                if (distro?.GetValue("DistributionName") is not string { Length: > 0 } name) continue;
                if (distro.GetValue("State") is int state && state != Installed) continue;
                names.Add(name);
            }
            return names.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return Array.Empty<string>();
        }
    }
}
