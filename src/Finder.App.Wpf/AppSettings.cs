using System.IO;
using System.Text.Json;
using Finder.Core.Tags;

namespace FinderApp;

/// <summary>Nastavenia a štítky v %LOCALAPPDATA%\FinderForWindows (JSON). V režime screenshotu sa nič neukladá.</summary>
public sealed class AppSettings
{
    /// <summary>Starší prepínač (modrý výber v paneli); nahradený <see cref="SidebarStyle"/>.</summary>
    public bool SidebarAccent { get; set; }

    /// <summary>Vzhľad ľavého panela: "gray" (sivý panel, sivý výber), "gray-blue" (sivý panel, modrý výber), "blue" (modrý panel).</summary>
    public string? SidebarStyle { get; set; }

    /// <summary>Vzhľad kariet: "plain", "dark" (tmavší pruh kariet), "accent" (modrý pásik na aktívnej karte), "both"; poloha pásika je v TabStripeBottom.</summary>
    public string? TabStyle { get; set; }

    public string EffectiveSidebarStyle => SidebarStyle ?? (SidebarAccent ? "gray-blue" : "blue");   // schválené: modrý panel
    /// <summary>Modrý pásik na aktívnej karte dole (true) alebo hore (false, null = predvolené hore).</summary>
    public bool? TabStripeBottom { get; set; }

    /// <summary>Štýl vzhľadu: "classic", "fluent", "hybrid", "compact" (Finder.Core.Appearance.AppearanceStyles). Null = Klasický.</summary>
    public string? AppearanceStyle { get; set; }

    /// <summary>Druhý riadok lišty s ďalšími funkciami je rozbalený (Ctrl+Shift+E).</summary>
    public bool MoreToolbar { get; set; }

    /// <summary>Jazyk aplikácie: null = podľa Windowsu, inak kód z <see cref="Loc.Languages"/>.</summary>
    public string? Language { get; set; }

    /// <summary>Štýl kariet bez polohy pásika; starší "both-bottom" sa číta ako "both".</summary>
    public string EffectiveTabStyle => TabStyle is "both-bottom" ? "both" : TabStyle ?? "both";   // schválené: tmavší pás + prúžok

    public bool EffectiveTabStripeBottom => TabStripeBottom ?? TabStyle == "both-bottom";

    /// <summary>Obľúbené v ľavom paneli (cesty v poradí). Null = predvolené (Nedávne, Plocha, Dokumenty, Stiahnuté).</summary>
    public List<string>? Favorites { get; set; }

    /// <summary>Naposledy použité ciele pre „Kopírovať do" a „Presunúť do".</summary>
    public List<string> RecentDestinations { get; set; } = new();

    /// <summary>Poradie položiek ostatných skupín panela (pc, net, rem, tags), ako ich používateľ potiahol.</summary>
    public Dictionary<string, List<string>> SidebarOrder { get; set; } = new();

    /// <summary>Radenie zapamätané pre priečinok (cesta malými písmenami → „Modified|desc"). Predvolené: Stiahnuté od najnovších, inak abeceda.</summary>
    public Dictionary<string, string> FolderSort { get; set; } = new();

    /// <summary>Zapisovať históriu otvárania (history.jsonl + Nedávne položky Windows). Popis formátu: docs/history-format.md.</summary>
    public bool RecordHistory { get; set; } = true;

    /// <summary>Finder otvára priečinky namiesto Prieskumníka (registre HKCU, pozri ExplorerIntegration).</summary>
    public bool ReplaceExplorer { get; set; }

    /// <summary>Zoskupenie položiek (GroupMode: Auto, None, Date, Kind, Size). Null = Auto.</summary>
    public string? GroupBy { get; set; }

    /// <summary>Zobrazenie Zoznam počíta veľkosti priečinkov (ako „Vypočítať všetky veľkosti" vo Finderi).</summary>
    public bool CalculateFolderSizes { get; set; }

    /// <summary>Možnosti zobrazenia (Ctrl+J) pre priečinok (cesta malými písmenami, „*" = predvolené).</summary>
    public Dictionary<string, ViewOptions> ViewOptions { get; set; } = new();

    /// <summary>Automaticky kontrolovať a sťahovať aktualizácie (Updater.cs). Inštaluje sa až po kliknutí.</summary>
    public bool AutoUpdate { get; set; } = true;

    /// <summary>Po spustení obnoviť okná a karty z minula (ako Finder).</summary>
    public bool RestoreWindows { get; set; } = true;

    /// <summary>Okná a karty pri poslednom zatvorení (pozri <see cref="Finder.Core.Tabs.SessionState"/>).</summary>
    public List<Finder.Core.Tabs.WindowSession> Session { get; set; } = new();

    /// <summary>Hľadať názvy cez program Everything, ak práve beží.</summary>
    public bool UseEverything { get; set; } = true;

    /// <summary>Prepínanie dialógov Otvoriť / Uložiť ako iných aplikácií na priečinky z Findra (Ctrl+G, tlačidlo pri dialógu).</summary>
    public bool DialogSwitch { get; set; } = true;

    /// <summary>Cloudové priečinky skryté v ľavom paneli (cesty); v Nastaveniach sa dajú znova zobraziť.</summary>
    public List<string> HiddenCloud { get; set; } = new();

    /// <summary>Uložené servery SFTP / FTPS / FTP v ľavom paneli (sekcia Sieť). Heslá sú v Správcovi poverení Windowsu.</summary>
    public List<RemoteServer> Servers { get; set; } = new();

    /// <summary>Odtlačky serverov, ktorým používateľ dôveruje (adresa bez mena → odtlačok kľúča alebo certifikátu).</summary>
    public Dictionary<string, string> ServerFingerprints { get; set; } = new();

    /// <summary>Uložené hľadania (inteligentné priečinky) v ľavom paneli pod Obľúbenými.</summary>
    public List<SavedSearch> SavedSearches { get; set; } = new();

    /// <summary>Farby a symboly priečinkov (cesta → vzhľad).</summary>
    public Dictionary<string, Finder.Core.Appearance.FolderStyle> FolderStyles { get; set; } = new();

    /// <summary>Plochy: uložené skupiny kariet (druhý riadok lišty).</summary>
    public List<Finder.Core.Tabs.Workspace> Workspaces { get; set; } = new();

    /// <summary>Zásobník súborov (cesty), aby prežil reštart.</summary>
    public List<Finder.Core.Operations.ShelfItem> Shelf { get; set; } = new();

    /// <summary>Zbalené sekcie ľavého panela (Obľúbené, Cloud, Miesta, Štítky).</summary>
    public List<string> CollapsedSections { get; set; } = new();

    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FinderForWindows");
    private static string SettingsFile => Path.Combine(Folder, "settings.json");
    private static string TagsFile => Path.Combine(Folder, "tags.json");

    private static bool ReadOnly => App.Options.ScreenshotPath is not null;

    public static AppSettings Load()
    {
        if (ReadOnly) return new AppSettings();
        try
        {
            return File.Exists(SettingsFile) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsFile)) ?? new() : new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new AppSettings();
        }
    }

    public void Save()
    {
        if (ReadOnly) return;
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(SettingsFile, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            TaskbarJumpList.Schedule();   // obľúbené sa mohli zmeniť
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    public static TagStore LoadTags()
    {
        if (ReadOnly) return new TagStore();
        try
        {
            return File.Exists(TagsFile) ? TagStore.Deserialize(File.ReadAllText(TagsFile)) : new TagStore();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new TagStore();
        }
    }

    public static void SaveTags(TagStore store)
    {
        if (ReadOnly) return;
        try
        {
            Directory.CreateDirectory(Folder);
            var temp = TagsFile + ".tmp";
            File.WriteAllText(temp, store.Serialize());
            File.Move(temp, TagsFile, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>Uložené hľadanie (ako inteligentný priečinok vo Finderi): text, rozsah, názov/obsah, druh, obdobie.</summary>
public sealed class SavedSearch
{
    public string Name { get; set; } = "";
    public string Text { get; set; } = "";
    /// <summary>Priečinok, v ktorom sa hľadá. Null = celý používateľský priečinok.</summary>
    public string? Root { get; set; }
    public bool Contents { get; set; }
    public string? Kind { get; set; }
    public string? Modified { get; set; }
}

/// <summary>Možnosti zobrazenia (ako Cmd+J vo Finderi): veľkosť ikon v zobrazení Ikony a veľkosť písma zoznamov.</summary>
public sealed class ViewOptions
{
    public double IconSize { get; set; } = 64;
    public double TextSize { get; set; } = 13;
}
