namespace Finder.Core.Integration;

/// <summary>Jedna hodnota v registroch (HKEY_CURRENT_USER). <see cref="Name"/> "" = predvolená hodnota kľúča.</summary>
public sealed record RegistryValue(string Key, string Name, string Value);

/// <summary>
/// „Finder namiesto Prieskumníka" – len pre aktuálneho používateľa (HKCU), nič systémové:
/// predvolené sloveso priečinkov a diskov (dvojklik na ploche, „Otvoriť priečinok" z iných programov) a Win+E.
/// Vypnutie zmaže presne tieto kľúče a vráti pôvodné predvolené sloveso. explorer.exe (panel úloh, plocha) beží ďalej.
/// </summary>
public static class ExplorerReplacement
{
    public const string Verb = "FinderForWindows";
    public const string BackupKey = @"Software\FinderForWindows\ExplorerBackup";

    /// <summary>Win+E otvára tento objekt („Spúšťač Prieskumníka"); jeho príkaz sa dá prekryť v HKCU.</summary>
    public const string WinEKey = @"Software\Classes\CLSID\{52205fd8-5dfb-447d-801a-d0b52f2e83e1}\shell\opennewwindow";

    public static readonly string[] ShellKeys = { @"Software\Classes\Directory\shell", @"Software\Classes\Drive\shell" };

    /// <summary>Kľúče, ktoré Finder vytvára (pri vypnutí sa zmažú celé).</summary>
    public static IEnumerable<string> OwnedKeys() => ShellKeys.Select(k => $@"{k}\{Verb}").Append(WinEKey);

    /// <summary>Hodnoty, ktoré sa zapíšu. <paramref name="exe"/> = plná cesta k FinderForWindows.exe.</summary>
    public static IReadOnlyList<RegistryValue> Values(string exe)
    {
        var command = $"\"{exe}\" \"%1\"";
        var list = new List<RegistryValue>();
        foreach (var key in ShellKeys)
        {
            list.Add(new RegistryValue(key, "", Verb));   // predvolené sloveso
            list.Add(new RegistryValue($@"{key}\{Verb}", "", T("Otvoriť vo Finderi")));
            list.Add(new RegistryValue($@"{key}\{Verb}\command", "", command));
        }
        list.Add(new RegistryValue($@"{WinEKey}\command", "", $"\"{exe}\""));
        list.Add(new RegistryValue($@"{WinEKey}\command", "DelegateExecute", ""));
        return list;
    }

    /// <summary>Je zapnuté s touto cestou k programu? (Po presune programu alebo po aktualizácii Windows treba zapísať znova.)</summary>
    public static bool IsApplied(Func<string, string, string?> read, string exe) =>
        Values(exe).All(v => read(v.Key, v.Name) == v.Value);

    /// <summary>
    /// Skript „Vrátiť Prieskumníka.cmd": funguje aj bez Findra (napr. keď sa program zmazal alebo nejde spustiť).
    /// Pôvodné predvolené sloveso vráti, ak ho Finder pri zapnutí zálohoval.
    /// </summary>
    public static string RestoreScript()
    {
        var lines = new List<string>
        {
            "@echo off",
            "rem Vrati Prieskumnika (File Explorer) ako predvoleneho spravcu suborov, len pre tohto pouzivatela.",
            "rem Bez diakritiky: cmd cita subor v kodovej stranke konzoly.",
        };
        foreach (var key in OwnedKeys()) lines.Add($"reg delete \"HKCU\\{key}\" /f >nul 2>&1");
        for (var i = 0; i < ShellKeys.Length; i++)
        {
            var key = ShellKeys[i];
            var backup = $"Default{i}";
            // Predvolené sloveso: ak je naše, vrátiť zálohu (alebo zmazať, ak predtým nebolo nič).
            lines.Add($"reg query \"HKCU\\{key}\" /ve 2>nul | find /i \"{Verb}\" >nul && (");
            lines.Add($"  for /f \"skip=2 tokens=2,*\" %%a in ('reg query \"HKCU\\{BackupKey}\" /v {backup} 2^>nul') do reg add \"HKCU\\{key}\" /ve /d \"%%b\" /f >nul");
            lines.Add($"  reg query \"HKCU\\{BackupKey}\" /v {backup} >nul 2>&1 || reg delete \"HKCU\\{key}\" /ve /f >nul 2>&1");
            lines.Add(")");
        }
        lines.Add($"reg delete \"HKCU\\{BackupKey}\" /f >nul 2>&1");
        lines.Add("echo Prieskumnik je znova predvoleny. Zmena plati hned, niekedy az po odhlaseni.");
        lines.Add("pause");
        return string.Join("\r\n", lines) + "\r\n";
    }
}
