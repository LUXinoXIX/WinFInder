namespace FinderApp;

/// <summary>
/// Parametre príkazového riadka (hlavne pre CI a automatické screenshoty):
///   --open &lt;priečinok&gt;     otvorí priečinok, ten je prvý stĺpec
///   --select &lt;cesta&gt;       vyberie položku; relatívna cesta vo vnútri otvoreného priečinka,
///                         napr. "Projekty\Finder pre Windows\logo.png" (otvorí stĺpce po ceste)
///   --theme light|dark   --no-address (vypne adresný riadok)   --view list|icons|gallery
///   --search &lt;text&gt; (spustí hľadanie)   --tabs &lt;počet&gt; (otvorí ďalšie karty)   --sidebar-accent (modrý výber v paneli)
///   --tag &lt;cesta&gt;=&lt;štítok&gt; (pridá štítok len v pamäti; dá sa opakovať)
///   --style classic|fluent|hybrid|compact (štýl vzhľadu)
///   --sidebar gray|gray-blue|blue   --tab-style plain|dark|accent|both   --sort-date (zoradiť podľa dátumu)
///   --favorite &lt;priečinok&gt; (pridá do Obľúbených, dá sa opakovať; relatívne k --open)
///   --about (otvorí dialóg O aplikácii, pre screenshot)
///   --licenses (otvorí texty licencií, pre screenshot)
///   --settings (otvorí Nastavenia, pre screenshot)
///   &lt;priečinok&gt; | /select,&lt;súbor&gt; (ako explorer.exe; spustenie namiesto Prieskumníka)
///   --quicklook (otvorí Quick Look na vybranej položke; screenshot je potom okno Quick Look z obrazovky)
///   --user-name &lt;meno&gt; (meno používateľa v ľavom paneli namiesto skutočného, pre anonymné screenshoty)
///   --demo-drives (ukážkové sieťové a vysúvateľné jednotky v paneli, len pre screenshoty)
///   --dual &lt;priečinok&gt; (dva panely, pravý otvorí tento priečinok; relatívne k --open)   --dual-select &lt;cesta&gt; (výber v pravom)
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
    public string? Search { get; init; }
    /// <summary>--info: okno Informácie pre vybranú položku (screenshot).</summary>
    public bool Info { get; init; }
    /// <summary>--context-menu "Podmenu": kontextové menu vybranej položky s otvoreným podmenu (screenshot).</summary>
    public string? ContextMenu { get; init; }

    /// <summary>--section-order "tags,places,favorites,cloud": poradie sekcií ľavého panela (screenshot).</summary>
    public string? SectionOrder { get; init; }
    /// <summary>--tooltip "text": ukáže tooltip položky bočného panela s týmto textom (screenshot).</summary>
    public string? ToolTipText { get; init; }
    /// <summary>--demo-root priečinok: kam ukazujú ukážkové disky (--demo-drives), keď sa otvára „Tento počítač".</summary>
    public string? DemoRoot { get; init; }
    /// <summary>--session "*C:\a|C:\b;D:\": okná a karty ako po reštarte (test obnovenia, zápis v SessionState.Parse).</summary>
    public string? Session { get; init; }
    /// <summary>--dialog-test: nájde dialóg súborov iného procesu, ukáže ponuku a prepne ho do priečinka Findra (test v CI).</summary>
    public bool DialogTest { get; init; }
    /// <summary>--image-test priečinok: test rýchlych akcií s obrázkami (CI, ImageTest).</summary>
    public string? ImageTest { get; init; }
    /// <summary>--icon-size N: veľkosť ikon v zobrazení Ikony (screenshot).</summary>
    public double? IconSize { get; init; }
    /// <summary>--group Kind|Size|Date|None (screenshot).</summary>
    public string? GroupBy { get; init; }
    /// <summary>--folder-sizes: počítať veľkosti priečinkov (screenshot).</summary>
    public bool FolderSizes { get; init; }
    /// <summary>--search-contents: hľadať aj v obsahu (screenshot).</summary>
    public bool SearchContents { get; init; }
    public int Tabs { get; init; } = 1;
    public string? Dual { get; init; }

    /// <summary>--more: rozbalený druhý riadok lišty (screenshot).</summary>
    public bool More { get; init; }

    /// <summary>--usage folders|files: okno „Čo zaberá miesto" pre otvorený priečinok (screenshot).</summary>
    public string? Usage { get; init; }

    /// <summary>--duplicates list|select|delete: okno Duplikáty pre otvorený priečinok, prípadne vybrať kópie alebo ich dať do Koša (test v CI).</summary>
    public string? Duplicates { get; init; }

    /// <summary>--compare priečinok: porovnať otvorený priečinok s daným; --compare-copy skopíruje chýbajúce (test v CI).</summary>
    public string? Compare { get; init; }
    public bool CompareCopy { get; init; }

    /// <summary>--workspaces "Účty=*C:\a|C:\b;Fotky=C:\c": uložené plochy (test a screenshot, zápis kariet v SessionState.Parse).</summary>
    public string? Workspaces { get; init; }

    /// <summary>--folder-styles "Projekty=#4F9BE8,★|Hudba=,🎵": farby a symboly priečinkov v otvorenom priečinku (screenshot).</summary>
    public string? FolderStyles { get; init; }

    /// <summary>--filter text: filter v otvorenom priečinku (screenshot).</summary>
    public string? Filter { get; init; }
    public string? DualSelect { get; init; }
    public bool SidebarAccent { get; init; }
    public string? SidebarStyle { get; init; }
    public string? TabStyle { get; init; }

    /// <summary>--style classic|fluent|hybrid|compact: štýl vzhľadu len pre toto spustenie (screenshoty).</summary>
    public string? Style { get; init; }

    /// <summary>--tab-stripe top|bottom: poloha modrého pásika na aktívnej karte.</summary>
    public string? TabStripe { get; init; }
    public bool SortByDate { get; init; }

    /// <summary>--sort-date-here: po výbere (--select) zoradí podľa dátumu len aktívny stĺpec (screenshot radenia per priečinok).</summary>
    public bool SortByDateHere { get; init; }

    /// <summary>--view-options: screenshot okienka Možnosti zobrazenia (Ctrl+J).</summary>
    public bool ViewOptionsShot { get; init; }
    public bool DemoDrives { get; init; }

    /// <summary>--user-name meno: zobrazené meno používateľa (ľavý panel, ponuka miest) namiesto Environment.UserName.</summary>
    public string? UserName { get; init; }

    /// <summary>Meno používateľa na zobrazenie (--user-name alebo skutočné).</summary>
    public string DisplayUserName => string.IsNullOrWhiteSpace(UserName) ? Environment.UserName : UserName;

    /// <summary>--remote-dialog connect|login|transfer: screenshot okna pripojenia, prihlásenia alebo prenosu.</summary>
    public string? RemoteDialog { get; init; }

    /// <summary>--sidebar-end: ľavý panel posunutý na koniec (screenshot Koša naspodku).</summary>
    public bool SidebarEnd { get; init; }
    public bool About { get; init; }
    public bool Licenses { get; init; }
    public bool QuickLook { get; init; }

    /// <summary>--send-keys "ctrl+L ctrl+T": pred screenshotom pošle skutočné stlačenia klávesov (SendInput) a zapíše výsledok do &lt;screenshot&gt;.keys.txt (test skratiek v CI).</summary>
    public string? SendKeys { get; init; }

    /// <summary>--lang sk|en|cs|de|hu|pl|uk|he|ar: jazyk len pre toto spustenie (screenshoty).</summary>
    public string? Language { get; init; }
    public bool Settings { get; init; }

    /// <summary>--update-demo 1.0.99: ukážka pripravenej aktualizácie (screenshot tlačidla a O aplikácii), nič sa nesťahuje.</summary>
    public string? UpdateDemo { get; init; }
    public IReadOnlyList<string> Favorites { get; init; } = Array.Empty<string>();
    public IReadOnlyList<(string Path, string Tag)> Tags { get; init; } = Array.Empty<(string, string)>();

    /// <summary>--shelf "a.txt|Fotky": položky v zásobníku súborov, relatívne k --open (screenshot).</summary>
    public IReadOnlyList<string> Shelf { get; init; } = Array.Empty<string>();

    /// <summary>--shelf-open: zásobník súborov otvorený (screenshot).</summary>
    public bool ShelfOpen { get; init; }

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
            SidebarAccent = args.Any(a => a.Equals("--sidebar-accent", StringComparison.OrdinalIgnoreCase)),
            Search = Get("--search"),
            Shelf = Get("--shelf")?.Split('|', StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>(),
            Info = args.Any(a => a.Equals("--info", StringComparison.OrdinalIgnoreCase)),
            ContextMenu = Get("--context-menu"),
            SectionOrder = Get("--section-order"),
            ToolTipText = Get("--tooltip"),
            DemoRoot = Get("--demo-root"),
            UserName = Get("--user-name"),
            Session = Get("--session"),
            ImageTest = Get("--image-test"),
            DialogTest = args.Any(a => a.Equals("--dialog-test", StringComparison.OrdinalIgnoreCase)),
            IconSize = double.TryParse(Get("--icon-size"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var iconSize) ? iconSize : null,
            GroupBy = Get("--group"),
            FolderSizes = args.Any(a => a.Equals("--folder-sizes", StringComparison.OrdinalIgnoreCase)),
            SearchContents = args.Any(a => a.Equals("--search-contents", StringComparison.OrdinalIgnoreCase)),
            SidebarStyle = Get("--sidebar")?.ToLowerInvariant(),
            TabStyle = Get("--tab-style")?.ToLowerInvariant(),
            Style = Get("--style")?.ToLowerInvariant(),
            TabStripe = Get("--tab-stripe")?.ToLowerInvariant(),
            SortByDate = args.Any(a => a.Equals("--sort-date", StringComparison.OrdinalIgnoreCase)),
            ViewOptionsShot = args.Any(a => a.Equals("--view-options", StringComparison.OrdinalIgnoreCase)),
            SortByDateHere = args.Any(a => a.Equals("--sort-date-here", StringComparison.OrdinalIgnoreCase)),
            Favorites = args.Select((a, i) => (a, i))
                .Where(p => p.a.Equals("--favorite", StringComparison.OrdinalIgnoreCase) && p.i + 1 < args.Length)
                .Select(p => args[p.i + 1]).ToList(),
            About = args.Any(a => a.Equals("--about", StringComparison.OrdinalIgnoreCase)),
            Licenses = args.Any(a => a.Equals("--licenses", StringComparison.OrdinalIgnoreCase)),
            SendKeys = Get("--send-keys"),
            Dual = Get("--dual"),
            ShelfOpen = args.Any(a => a.Equals("--shelf-open", StringComparison.OrdinalIgnoreCase)),
            More = args.Any(a => a.Equals("--more", StringComparison.OrdinalIgnoreCase)),
            DualSelect = Get("--dual-select"),
            Filter = Get("--filter"),
            Usage = Get("--usage")?.ToLowerInvariant(),
            Duplicates = Get("--duplicates")?.ToLowerInvariant(),
            Compare = Get("--compare"),
            Workspaces = Get("--workspaces"),
            FolderStyles = Get("--folder-styles"),
            CompareCopy = args.Any(a => a.Equals("--compare-copy", StringComparison.OrdinalIgnoreCase)),
            Language = Get("--lang")?.ToLowerInvariant(),
            QuickLook = args.Any(a => a.Equals("--quicklook", StringComparison.OrdinalIgnoreCase)),
            Settings = args.Any(a => a.Equals("--settings", StringComparison.OrdinalIgnoreCase)),
            UpdateDemo = Get("--update-demo"),
            RemoteDialog = Get("--remote-dialog"),
            DemoDrives = args.Any(a => a.Equals("--demo-drives", StringComparison.OrdinalIgnoreCase)),
            SidebarEnd = args.Any(a => a.Equals("--sidebar-end", StringComparison.OrdinalIgnoreCase)),
            Tabs = int.TryParse(Get("--tabs"), out var tabs) ? Math.Clamp(tabs, 1, 9) : 1,
            Tags = args.Select((a, i) => (a, i))
                .Where(p => p.a.Equals("--tag", StringComparison.OrdinalIgnoreCase) && p.i + 1 < args.Length && args[p.i + 1].Contains('='))
                .Select(p => args[p.i + 1].Split('=', 2))
                .Select(parts => (parts[0], parts[1]))
                .ToList(),
        };
    }
}
