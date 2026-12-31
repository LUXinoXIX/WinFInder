# Finder pre Windows – handoff

Stav k 28. 11. 2026. Dokument zhŕňa zadanie, rozhodnutia v dizajne a návrh technológie, aby sa dalo na projekte pokračovať bez ďalšieho vysvetľovania.

Dizajn (statické obrazovky): https://claude.ai/artifact/3VhbEztLBWwHtS6g7ATBa5
Artboardy: **Svetlá téma**, **Tmavá téma**, **Kontextové menu**.

---

## 1. Zadanie

Natívna aplikácia pre Windows, ktorá spoľahlivo nahradí Prieskumníka (File Explorer).
- **Správanie** presne ako macOS Finder (stĺpcové zobrazenie, Quick Look, štítky, cestná lišta).
- **Vzhľad** v štýle Windows 11 (Fluent, Mica, Segoe UI), nie v štýle Findera.
- Existujúce riešenia (napr. Files) sú podľa zadávateľa príliš „windowsácke" v správaní.
- Požiadavky: stabilita, kvalita, natívne riešenie, kontextové menu s pôvodnými funkciami Windows.

---

## 2. Dizajn – popis

### 2.1 Rozloženie okna (1200 × 760 v návrhu)
Zhora nadol:
1. **Titulný riadok (40 px):** karty (tabs) vľavo, tlačidlá minimalizovať / maximalizovať / zavrieť vpravo.
2. **Horná lišta (48 px):** zľava
   - šípky Späť, Dopredu a **Hore** (nadradený priečinok),
   - **adresný riadok**: klikateľné breadcrumby s tlačidlom obnoviť, pružná šírka, vyplní všetko voľné miesto,
   - prepínač zobrazení: Ikony / Zoznam / **Stĺpce** (predvolené) / Galéria,
   - Zoradiť ▾, Štítky ▾, Zdieľať,
   - prepínač **Adresný riadok** (zapnutý = zvýraznený; po vypnutí sa na jeho mieste zobrazí **názov aktuálneho priečinka**, tučne, 15 px / 600, so skrátením pri dlhom názve; artboard „Adresný riadok vypnutý"),
   - ikonka **Zobraziť skryté položky** (oko),
   - **Hľadať**: úzke pole (160 px), len lupa a text „Hľadať".
   Všetky ikonky a tlačidlá sú pritlačené k vyhľadávaniu, adresný riadok sa naťahuje podľa šírky okna.
3. **Telo:** ľavý panel (200 px) + oblasť stĺpcov.
4. **Dolná cestná lišta (36 px):** pozri 2.5.

### 2.2 Ľavý panel
Jemne bledší než ostatné plochy (svetlá #F9F9F9, tmavá #292929). Sekcie:
- **Obľúbené:** Nedávne, Plocha, Dokumenty, Stiahnuté
- **Cloud:** OneDrive
- **Miesta:** **meno používateľa** (ikonka domčeka, domovský adresár `C:\Users\<meno>`; v ukážke JANA, v aplikácii meno prihláseného používateľa, ako vo Finderi), **Tento počítač**, pod ním odsadené pevné disky (napr. Windows (C:), Dáta (D:)). Disky sa zobrazujú automaticky podľa pripojených zariadení.
- **Štítky:** farebné bodky (Dôležité, Práca, Hotové)

Položka aktívneho priečinka: jemné podfarbenie + 3 px akcentová čiarka vľavo.

### 2.3 Stĺpcové zobrazenie (Miller columns)
- Každý stĺpec 230 px, riadok 30 px, ikona priečinka/súboru + názov + šípka › pri priečinkoch.
- Výber v aktívnom stĺpci: akcentové podfarbenie + 3 px čiarka vľavo. V neaktívnych stĺpcoch neutrálna sivá (cesta k výberu ostáva viditeľná).
- **Posledný stĺpec = náhľadový panel:** veľký náhľad, názov, typ a veľkosť, riadky Vytvorené / Zmenené / Rozmery / Štítky, tlačidlá **Otvoriť** a **Quick Look · Medzerník**.

### 2.3.1 Stavové ikonky OneDrive
Pri súboroch a priečinkoch v cloude sa na pravom okraji riadka zobrazuje malá stavová ikonka (14 px). Ikonky nahrádzajú šípku › len pri súboroch, pri priečinkoch môže byť šípka aj ikonka.

| Stav | Ikonka | Farba (svetlá / tmavá) |
|---|---|---|
| Iba online (nie je v zariadení) | obrys oblaku | #0067C0 / #60CDFF |
| Dostupné v zariadení | zelený obrys kruhu s fajkou | #107C10 / #6CCB5F |
| Vždy uchovať v zariadení | plný zelený kruh s fajkou | #107C10 / #6CCB5F |
| Synchronizuje sa | dve kruhové šípky | #0067C0 / #60CDFF |

- V ukážke: Špecifikácia.docx = iba online, Architektúra.pdf = dostupné, logo.png = vždy v zariadení, Poznámky.md = synchronizuje sa.
- **Ľavý panel:** pri položke OneDrive je celkový stav synchronizácie (zelená fajka).
- **Náhľadový panel:** riadok „OneDrive" so stavom a ikonkou (napr. „Vždy v tomto zariadení").
- **Kontextové menu:** položka **OneDrive ›** (podmenu zatiaľ nenavrhnuté, očakáva sa Vždy uchovať v tomto zariadení, Uvoľniť miesto, Zobraziť online).
- Každá ikonka má textový popis pre čítačky obrazovky.
- Zatiaľ nenavrhnuté: chyba synchronizácie, pozastavená synchronizácia, zdieľané položky, priebeh sťahovania.

### 2.4 Karty
Vo Finder štýle, v titulnom riadku, tlačidlo + na novú kartu.

### 2.5 Dolná cestná lišta
- Každá časť cesty je **klikateľné tlačidlo** s ikonou (disk, priečinky, súbor) a medzi nimi ›.
- Hover = jemné podfarbenie, kliknutie otvorí daný priečinok.
- Aktuálna položka je tučne.
- Vpravo súhrn: „1 z 6 vybratá · 142 GB voľných".

### 2.6 Kontextové menu (pravý klik na súbor)
Vzhľad Windows 11 (priesvitné pozadie, zaoblenie 8 px, tieň), obsah podľa Findera.
- **Horný rad ikon:** Vystrihnúť, Kopírovať, Premenovať, Zdieľať, Zmazať (bez popiskov, tooltip pri podržaní). **Vložiť** sa v rade objaví len keď je v schránke obsah a klik je na priečinok alebo prázdne miesto.
- Otvoriť (Enter) · Otvoriť v aplikácii › · **Quick Look (Medzerník)**
- Informácie (Alt+Enter) · Duplikovať (Ctrl+D) · Komprimovať do ZIP · Vytvoriť odkaz
- **Odoslať na ›** s podzoznamom ako v pôvodnom Windowse: Komprimovaný priečinok, **Plocha (vytvoriť odkaz)**, Dokumenty, Príjemca pošty. Zdrojom je priečinok `SendTo`, takže sa dá rozšíriť. Podzoznam sa otvára doľava, ak vpravo nie je miesto.
- Štítky (rad farebných bodiek)
- Kopírovať ako cestu (Ctrl+Shift+C) · **Zobraziť ďalšie možnosti** (Shift+F10)

### 2.6.1 Zobraziť ďalšie možnosti – rozhodnutie
Odporúčanie: **pôvodné funkcie Windowsu v novom dizajne.** Aplikácia vypýta položky tretích strán (7-Zip, Git, OneDrive, antivírus) cez shell rozšírenia (`IContextMenu` a `IExplorerCommand`) a vykreslí ich vo vlastnom menu. Po kliknutí ich spustí cez `InvokeCommand`. Natívne Windows menu by bolo len záchranná sieť pre položky, ktoré sa nepodarí preniesť. Návrh obrazovky s rozbaleným menu zatiaľ nie je hotový.

### 2.7 Farby a typografia

| Prvok | Svetlá | Tmavá |
|---|---|---|
| Titulný riadok | #E9EEF4 | #181818 |
| Horná a dolná lišta (Mica) | #F3F3F3 | #202020 |
| Ľavý panel | #F9F9F9 | #292929 |
| Obsah stĺpcov | #FFFFFF | #1C1C1C |
| Akcent | #0067C0 | #60CDFF |
| Výber (aktívny stĺpec) | #CCE4F7 | #0C3B5E |
| Výber (neaktívny stĺpec) | #E6E6E6 | #FFFFFF17 |
| Text | #1A1A1A | #F2F2F2 |
| Sekundárny text | #5D5D5D | #A0A0A0 |

- Písmo: **Segoe UI Variable**, základ 13 px, nadpis ľavého panela 11 px / 600.
- Zaoblenia: tlačidlá 4 px, polia 6 px, okno a menu 8 px.
- Polia (hľadanie, adresa): jemný okraj a výraznejší spodný okraj ako vo Fluent.

### 2.7.1 Zatiaľ nenavrhnuté
Menu pre pravý klik na prázdne miesto · rozbalené „Zobraziť ďalšie možnosti" · tmavá verzia menu · okno Quick Look · vysúvanie diskov a ukazovateľ obsadeného miesta · zobrazenia Ikony / Zoznam / Galéria · nastavenia.

---

## 3. Technológia – návrh

### 3.1 Princíp spoľahlivej náhrady
Prieskumník je zároveň správca súborov aj hostiteľ shellu (panel úloh, plocha, Štart). **`explorer.exe` zostáva spustený**, nahrádza sa len okno so súbormi. Žiadny zásah do shellu, vždy zostáva cesta späť.

### 3.2 Odporúčaný stack
**C# (.NET 10 LTS) + WinUI (Windows App SDK 2.x) + malá natívna C++ časť na shell interop.**

Dôvody:
- Dizajn je Windows 11 Fluent, WinUI ho dáva natívne (Mica, TabView, BreadcrumbBar, NavigationView, TitleBar, tmavá téma).
- Windows App SDK 2.0 vyšlo ako stabilné 29. 4. 2026 a od vtedy dostáva pravidelné opravy; najnovšie vydanie, ktoré som našiel, je 2.4.0 z 13. 8. 2026. Stav overiť pri štarte projektu.
- Referenčný príklad v rovnakej technológii: **Files** (C# približne 98 %, C++ približne 1,5 %). Licenciu (podľa mojich vedomostí MIT) a prípadné znovupoužitie kódu overiť pred akýmkoľvek forkom.
- Interop cez **CsWin32** (generované P/Invoke) a knižnicu **Vanara** (obaly shell COM rozhraní). Natívne C++ len tam, kde to treba (hostiteľ shell rozšírení).

Alternatívy (zamietnuté alebo záloha):
| Možnosť | Verdikt |
|---|---|
| **WPF** | Veľmi stabilné a zrelé, rýchle. Záloha, ak by WinUI prekážalo (Fluent vzhľad treba dokresliť). |
| **C++/WinRT + WinUI** | Najvyšší výkon, najvyššia cena vývoja. Zvážiť len pre kritické moduly. |
| Electron / Tauri / Qt | Nie sú natívne, nesedia na zadanie. |

### 3.3 Architektúra (vrstvy)
1. **UI (WinUI):** okno, karty, stĺpce (vlastný virtualizovaný ovládací prvok), náhľad, menu.
2. **Core (čisté .NET, bez UI):** model priečinkov, výber, história, štítky, vyhľadávanie. Dobre testovateľné.
3. **Shell vrstva:** `IShellItem` / `IShellFolder`, `IKnownFolder`, `IContextMenu` + `IExplorerCommand`, `IFileOperation`, `IShellItemImageFactory` / `IThumbnailCache`, `IPreviewHandler`, OLE drag and drop.
4. **Pomocný proces (out-of-proc):** hostí cudzie shell rozšírenia, aby ich pád nezhodil aplikáciu. Pri páde sa reštartuje.

### 3.4 Čo treba vyriešiť cez Shell API (nie len `System.IO`)
- **Virtuálne miesta:** Tento počítač, Sieť, Kôš, knižnice, OneDrive, MTP zariadenia (telefóny). Bežné cesty môžu ísť rýchlou cestou (`FindFirstFileEx` s veľkým načítaním / `NtQueryDirectoryFile`), virtuálne cez Shell.
- **Operácie so súbormi** výhradne cez `IFileOperation`: rovnaké potvrdenia, konflikty, Kôš, dlhé cesty, vrátenie späť.
- **Kontextové menu:** hostiť `IContextMenu` (aj `IContextMenu3`) a `IExplorerCommand`, prečítať `HMENU`, vykresliť vo vlastnom UI. Položky tretích strán fungujú po kliknutí cez `InvokeCommand`.
- **Drag and drop:** OLE (`IDataObject`, `IDropTarget`), formáty `CFSTR_SHELLIDLIST`, virtuálne súbory (`FILEDESCRIPTOR` / `FILECONTENTS`), drop descriptions.
- **Živé aktualizácie:** `SHChangeNotifyRegister` a `ReadDirectoryChangesW`.
- **Cloud súbory (OneDrive) a stavové ikonky:** stav súboru sa dá odvodiť z atribútov súboru (recall on data access = iba online, pinned / unpinned = vždy uchovať / uvoľniť miesto) a stav synchronizácie z Cloud Files API a z vlastností poskytovateľa. Presný zdroj stavu „synchronizuje sa" a chyby treba overiť v prototype. Ikonky treba vykresliť vo vlastnom UI, nie spoliehať sa na overlay ikony Prieskumníka. Aplikácia nikdy nesmie automaticky stiahnuť obsah len kvôli náhľadu alebo ikonke. Akcie (vždy uchovať, uvoľniť miesto) sa dajú spúšťať cez položky OneDrive v shell menu, alebo nastavením atribútov.
- **Náhľady a ikony:** `IShellItemImageFactory` s vlastnou LRU cache. **Quick Look:** natívne náhľady pre obrázky, PDF, text, video, ostatné cez `IPreviewHandler`.
- **Vyhľadávanie:** fáza 1 Windows Search (index), fáza 2 vlastný index nad USN žurnálom (rýchlosť ako Everything).

### 3.5 Nahradenie Prieskumníka (fáza na konci)
- Zaregistrovať aplikáciu ako obsluhu `Directory` / `Drive` / `Folder` (príkaz otvoriť) cez registre. Aplikácie, ktoré volajú `explorer.exe /select,<cesta>` („Zobraziť v priečinku"), treba riešiť osobitne.
- **Win+E** je samostatný problém (rezervovaná skratka); riešenie treba overiť prototypom, nie predpokladať.
- Windows aktualizácie môžu asociácie vrátiť. Potrebné je automatické obnovenie nastavenia a v nastaveniach jedno tlačidlo **Vrátiť Prieskumníka**.
- **Inštalácia:** zapisovanie do registrov a registrácia COM je jednoduchšia pri **nebalenej** aplikácii s inštalátorom (MSI / WiX). MSIX dáva čisté aktualizácie, ale obmedzuje tieto zásahy. Odporúčanie: nebalená aplikácia + inštalátor. Files používa balíčkovanie, takže to treba vyhodnotiť v prototype.

### 3.6 Výkon a stabilita
- Virtualizovaný zoznam, asynchrónne načítanie po dávkach, zrušiteľné operácie, inkrementálne zoradenie.
- Žiadna práca so súbormi na UI vlákne.
- Izolácia cudzieho kódu (shell rozšírenia, náhľady) do pomocného procesu.
- Zbieranie pádov (dump + voliteľné odoslanie), automatický reštart.
- **Záťažový test:** priečinok s 1 000 000 súborov, odpojený sieťový disk, OneDrive offline, dlhé cesty, junctions, MTP telefón, uzamknutý BitLocker disk, vysunutie USB počas operácie.

### 3.7 Podporované systémy
Primárne **Windows 11**. Windows 10 voliteľne (Windows App SDK je spätne kompatibilné od verzie 1809, ale podporu poskytuje len pre systémy v podpore).

---

## 4. Plán

| Fáza | Obsah | Výstup |
|---|---|---|
| 0. Prototyp (2–4 týždne) | Zoznam 100 000 súborov, hostenie kontextového menu tretích strán, `IFileOperation`, drag and drop do Prieskumníka a naopak | Rozhodnutie WinUI vs WPF |
| 1. MVP | Okno, karty, stĺpcové zobrazenie, postranný panel, cestná lišta, základné operácie | Použiteľné ako druhý správca |
| 2. Finder funkcie | Quick Look, štítky, náhľadový panel, kontextové menu | Funkčný ekvivalent |
| 3. Vyhľadávanie | Windows Search, potom vlastný index | Rýchle hľadanie |
| 4. Náhrada | Registre, Win+E, obnova po aktualizáciách, tlačidlo späť | Predvolený správca |
| 5. Vyladenie | Inštalátor, aktualizácie, pády, nastavenia | Verejná verzia |

---

## 5. Otvorené otázky
1. ~~Ukladanie **štítkov**~~ – rozhodnuté (používateľ: „najjednoduchšie riešenie"): JSON aplikácie `%LOCALAPPDATA%\FinderForWindows\tags.json`, pozri 8.2.
2. **Balíčkovanie:** nebalená aplikácia s inštalátorom, alebo MSIX?
3. **Podpora Windows 10:** áno / nie?
4. **Znovupoužitie kódu z Files** (licencia, kvalita, údržba) vs. vlastný základ.
5. Neskôr multiplatformová verzia? Zatiaľ sa nepočíta, ovplyvnilo by to výber technológie.
6. Cieľové dokončenie, veľkosť tímu a rozpočet (ovplyvňuje, či dáva zmysel vlastný index vyhľadávania).

---

## 6. Štart kódu (28. 11. 2026)

Balík `FinderForWindows.zip` obsahuje štartovací repozitár:
- `Finder.Core` (net10.0): modely, `ColumnNavigator` (stĺpce, výber, späť/dopredu/hore), `PathSegments` (časti cesty pre cestnú lištu), `NavigationHistory`, `CloudStateMapper` (stav OneDrive z atribútov), rozhranie `IFolderProvider`.
- `Finder.Shell` (net10.0-windows): `FileSystemProvider` (rýchle vyčítanie bežných priečinkov).
- `Finder.App/Themes/FinderTheme.xaml`: farby a rozmery z časti 2.7 (svetlá aj tmavá téma).
- `tests/`: unit testy Core.
- `docs/phase0-spikes.md`: plán fázy 0 (spiky S1–S8 s kritériami), `CLAUDE.md`: pokyny pre Claude Code.

**Skripty:** `setup.cmd` / `build.cmd` (a ekvivalenty `setup.ps1` / `build.ps1`). `.cmd` fungujú aj pri zablokovanom PowerShelli.

**Stav:** kód vznikol v prostredí bez .NET SDK a Windows, preto **nebol zostavený ani spustený**. Prvý krok je `setup.cmd` na Windows a oprava prípadných chýb (najmä verzie balíkov). UI projekt (`Finder.App`) sa zakladá vo Visual Studiu zo šablóny WinUI 3.
**Ďalší krok:** spike S1 (výkon), S7 (stĺpce vo WinUI), S3 (menu), S5 (drag and drop), S6 (OneDrive).

### 6.1 Spustiteľný prototyp (WPF)
Balík obsahuje aj `src/Finder.App.Wpf`, prvé spustiteľné okno (`run.cmd`). Je to **odchýlka od plánu**: namiesto WinUI je to WPF, lebo sa dá zostaviť bez balíkov tretích strán a bez neistých verzií Windows App SDK. Cieľom je rýchlo overiť jadro a dizajn. Rozhodnutie WinUI vs WPF zostáva na bráne fázy 0 (`docs/phase0-spikes.md`), jadro a Shell vrstva ostávajú rovnaké.

Čo prototyp má: ľavý panel (Obľúbené, OneDrive ak existuje, meno používateľa, automaticky detegované disky), stĺpcové zobrazenie s výberom a klávesnicou (šípky vľavo/vpravo medzi stĺpcami, Enter otvorí súbor), náhľadový panel, stavové ikonky OneDrive, klikateľnú dolnú cestnú lištu, adresný riadok (zapnúť/vypnúť, po vypnutí názov priečinka), prepínač skrytých položiek, svetlú/tmavú tému (podľa systému, prepínač v lište).
Čo chýba: kontextové menu, Quick Look, štítky, vyhľadávanie, karty, operácie so súbormi, Tento počítač (virtuálne miesto), zobrazenia Ikony/Zoznam/Galéria.
**Nekompilované a nespustené** (bez .NET SDK a Windows).

---

## 7. Odovzdanie pre Claude Code (GitHub), 28. 11. 2026

**Prečo:** používateľ nemá čas testovať každé zostavenie ručne. Vývoj sa presúva na GitHub, kde Claude Code opravuje chyby so spätnou väzbou z **CI** (zostavenie, testy, screenshoty).

**Čo je v balíku `FinderForWindows.zip`**
- `CLAUDE.md`: pokyny pre Claude Code (poradie krokov, stav, hypotézy, úlohy, pravidlá).
- `design/`: export dizajnu pre Claude (`png/` screenshoty, `html/`, `tokens.json`, `README.md` s popisom rozloženia a **správania stĺpcov**).
- `.github/workflows/build.yml`: CI na `windows-latest` (zostavenie, testy, screenshoty aplikácie ako artifact).
- `tools/screenshots.*`, `tests/fixtures/`: deterministické screenshoty aplikácie nad ukážkovými súbormi. Aplikácia prijíma `--open`, `--select`, `--theme`, `--screenshot`.
- `github-init.cmd` / `.ps1`: vytvorí git repozitár a (cez `gh`) repozitár na GitHube.

**Ako nahodiť GitHub:** rozbaľ balík, spusti `github-init.cmd`. Ak nemáš `gh`, skript vypíše tri ručné príkazy. Potom v repozitári otvor záložku Actions, tam bude prvý beh CI. Claude Code potom pracuje nad repozitárom.

**Hlásené po prvom spustení (WPF prototyp):** nefunguje korektne stĺpcovanie, náhľady nič. Presný príznak nie je známy.
Hypotézy (nepotvrdené, pozri `CLAUDE.md`): (1) stĺpce začínajú od koreňa disku, dizajn chce ako prvý stĺpec otvorené miesto; (2) rozchod výberu medzi ListBox a modelom (TwoWay väzba s prázdnym setterom); (3) chýba serializácia rýchlych klikov; (4) náhľadový panel ukazuje len ikonku a údaje, nie skutočný náhľad súboru (miniatúry cez `IShellItemImageFactory`).

**Úlohy P0:** CI zelené a screenshoty z CI, oprava stĺpcov podľa `design/README.md`, skutočný náhľad súboru, testy jadra. P1: kontextové menu, Quick Look, karty, operácie so súbormi, OneDrive stav z Cloud Files API. P2: vyhľadávanie, štítky, ďalšie zobrazenia, nahradenie Prieskumníka, rozhodnutie WPF vs WinUI.

**Poznámka k poctivosti:** všetok kód vznikol bez možnosti zostaviť ho. Overené je len to, že sa po jednej oprave WPF prototyp zostavil a okno sa spustilo.

---

## 8. Vývoj na GitHube (28. 11. 2026, Claude Code)

Repozitár: `LUXinoXIX/WinFInder`. CI (`.github/workflows/build.yml`) zostaví aplikáciu, spustí testy a urobí screenshoty
nad `tests/fixtures/Dokumenty` v rovnakom stave ako dizajn. Screenshoty sú v artifacte `screenshots` a aj vo vetve
**`screenshots/<vetva>`** (spolu s `design/` na porovnanie), dajú sa pozrieť priamo na GitHube.

**Opravené (PR „Oprava stĺpcov a náhľadu podľa dizajnu"):**
- Hypotézy 1–3 a 5 sa potvrdili v kóde a sú opravené: koreň stĺpcov = otvorené miesto; výber v ListBoxe už nie je
  viazaný TwoWay na prázdny setter (výber „odskakoval"); každá operácia ruší predchádzajúcu (rýchle kliky/šípky);
  aktívny stĺpec sa sleduje explicitne. ← / → / Enter podľa design/README.md.
- Ľavý panel sa prestaval pri každom aktivovaní okna, čím sa stratil prvý klik. Teraz len pri zmene diskov.
- Hypotéza 4: náhľadový panel ukazuje skutočný náhľad (obrázky, text, miniatúry Shellu cez `IShellItemImageFactory`
  vo `Finder.Shell/ShellThumbnails.cs`), typ súboru zo Shellu, riadky Vytvorené / Zmenené / Rozmery / OneDrive.
  Súbory „iba online" sa nečítajú.
- Vzhľad: vlastný titulný riadok s kartou, prepínač zobrazení, Zoradiť/Štítky/Zdieľať, breadcrumby v adresnom riadku
  (klik na voľné miesto = písanie cesty), Nedávne, Tento počítač, Štítky, akcentová čiarka, dolná lišta s ikonami a súhrnom.
- `ColumnNavigator`: 15 testov (koreň, hore, späť/dopredu s koreňom, súbežnosť, ←).
- Bodkové súbory (`.gitkeep`) sú skryté ako vo Finderi.

**Zatiaľ len vzhľad (tlačidlo bez funkcie, tooltip „pripravuje sa"):** karty (+), Ikony/Zoznam/Galéria, Zoradiť,
Štítky, Zdieľať, Hľadať, Quick Look. Riadok Štítky v náhľade a stav OneDrive v ľavom paneli sa nezobrazujú, kým nie sú dáta.

**Lokálne zostavenie na Linuxe** (bez spustenia): `dotnet build src/Finder.App.Wpf/Finder.App.Wpf.csproj -p:EnableWindowsTargeting=true`.

### 8.1 Po prvom teste používateľa (28. 11. 2026)
Hlásené: nefungujú prepínače zobrazení a tlačidlá Zoradiť/Štítky/Zdieľať, Stiahnuté bez obsahu, nefunguje Quick Look
ani kontextové menu, všetky súbory majú rovnakú ikonu, niektoré priečinky „nezobrazia celý obsah". Funguje: skryté položky,
téma, preklikávanie, dolná lišta, otváranie .txt.

Doplnené:
- Stiahnuté a Nedávne cez `SHGetKnownFolderPath` (`Finder.Shell/KnownFolders.cs`).
- Živé obnovenie stĺpcov (`FileSystemWatcher`, len pribudnutie/zmazanie/premenovanie, odložené počas navigácie);
  neprístupný priečinok = správa v stĺpci (`Column.Error`), prázdny priečinok = „Prázdny priečinok".
- Systémové ikony súborov (`ShellIcons`, `FileIcon`), vlákna Shellu (`ShellThread`: Default / Icons / Thumbnails).
- Kontextové menu podľa dizajnu + „Zobraziť ďalšie možnosti" = pôvodné menu Windowsu (`ShellContextMenu`, zatiaľ in-process).
  Operácie cez `IFileOperation` (`ShellOperations`): zmazať do Koša, premenovať, kopírovať/presunúť (Vložiť), duplikovať,
  nový priečinok; Odoslať na a ZIP cez `IDropTarget` cieľov v SendTo; odkaz cez `IShellLinkW`; Informácie, Otvoriť pomocou.
- Quick Look (`QuickLookWindow`), Zoradiť, Zdieľať (DataTransferManager), zobrazenia Zoznam / Ikony / Galéria
  (`MainWindow.Views.cs`), klávesové skratky.
- Štítky: čaká na rozhodnutie o ukladaní (otvorená otázka č. 1).

Nevyskúšané na skutočnom Windows (CI vie len statické screenshoty): kontextové menu a jeho akcie, Quick Look, zdieľanie,
živé obnovenie, ikony .lnk/.exe. Premenovanie je zatiaľ dialóg, nie priamo v riadku.

### 8.2 Po druhom teste používateľa (28. 11. 2026)
Hlásené: Zdieľať hlási „Access is denied (UNABLE_TO_MASK_PATH)", v menu na prázdnom mieste chýba „Nový ›",
nefungujú karty, premenovanie dvojklikom, vyhľadávanie a zmena šírky stĺpcov. Želania: voliteľná modrá farba výberu
v ľavom paneli, zbaliteľné sekcie panela, zoznam miest z ikony v adresnom riadku (aj Ovládací panel), ikona aplikácie,
štítky (najjednoduchšie riešenie), všetko čo najbližšie správaniu Findera. Používateľ beží vo Windows v Parallels
(dokumenty na `\\Mac\Home`).

Doplnené:
- **Karty** (`MainWindow.Tabs.cs`, model `Finder.Core/Tabs/TabList.cs` + testy): každá karta má vlastný `ColumnNavigator`;
  Ctrl+T (rovnaký priečinok), Ctrl+W, Ctrl+Tab / Ctrl+Shift+Tab, Ctrl+1…9, stredné tlačidlo zavrie kartu / otvorí priečinok na novej karte.
- **Hľadanie** (`MainWindow.Search.cs`, `Finder.Core/Search/FileSearch.cs` + testy): podľa názvu, bez ohľadu na diakritiku,
  v aktuálnom priečinku a podpriečinkoch alebo v celom používateľskom priečinku; výsledky po dávkach, Ctrl+F, Esc,
  Ctrl+R = Zobraziť v priečinku. Bez indexu (Windows Search sa zatiaľ nepoužíva).
- **Premenovanie v riadku** (`MainWindow.Rename.cs`): klik na názov vybranej položky + čas dvojkliku, alebo F2;
  nový priečinok / súbor sa hneď ponúkne na premenovanie.
- **Šírka stĺpcov**: ťahanie okraja (úchyt dole), Alt = všetky, dvojklik = podľa obsahu; deliče pre ľavý panel a náhľad.
- **Štítky**: `Finder.Core/Tags/TagStore.cs` (+ testy), 7 farieb ako vo Finderi, rad krúžkov v kontextovom menu,
  Štítky ▾, bodky za názvom, ľavý panel → zoznam položiek so štítkom. Premenovanie/zmazanie v aplikácii štítky prenesie;
  zmeny mimo aplikácie nie (vedomý kompromis).
- **Nový ›** podľa registrov ShellNew (`Finder.Shell/ShellNew.cs`), vytváranie cez `IFileOperation`
  (`NewItem` / kópia šablóny).
- **Zdieľať** cez sloveso Shellu `Windows.ModernShare` (rovnako ako Prieskumník), DataTransferManager je záložný.
- **Ikona v adresnom riadku**: nadradené priečinky, bežné miesta, disky, Sieť, Kôš, Ovládací panel, Nastavenia
  (virtuálne miesta sa zatiaľ otvoria v Prieskumníkovi, `ShellPlaces`).
- **Ľavý panel**: zbaliteľné sekcie (stav v `settings.json`), pravý klik → farba výberu Sivá/Modrá.
- **Ikona aplikácie**: `tools/make-icon.py` → `Assets/AppIcon.ico/.png`, `design/AppIcon-512.png` (pôvodný návrh).
- `FileSystemProvider` už neskrýva položky len s atribútom System (Prieskumník ich ukazuje; mohla to byť príčina
  „neúplného obsahu" na zdieľaných priečinkoch). Nepotvrdené.
- Nové parametre pre screenshoty: `--tabs`, `--search`, `--sidebar-accent`, `--tag cesta=štítok`.

Nevyskúšané na skutočnom Windows: Zdieľať cez sloveso, Nový › (závisí od registrov), premenovanie pomalým klikom,
ťahanie šírky, karty pri reálnom použití, Ovládací panel.

### 8.3 Štvrté kolo (28. 11. 2026)
- **.exe len na súhlas používateľa:** CI pri pushi len zostaví, otestuje a urobí screenshoty; .exe cez ručné spustenie
  workflow `build` (vstup `publish_exe`).
- Nový priečinok (tlačidlo, Ctrl+Shift+N) vzniká **vedľa** položky, na ktorej používateľ stojí (`NewItemFolder`).
- Vzhľad na schválenie: ľavý panel `gray` / `gray-blue` / `blue` (pravý klik na panel), karty `plain` / `dark` /
  `accent` / `both` (pravý klik na pruh kariet); ukážky 14–17 v screenshotoch.
- Zoradenie podľa dátumu: oddeľovače Dnes / Včera / Predchádzajúcich 7 dní / 30 dní / mesiace / roky
  (`Finder.Core/Navigation/DateGroups.cs` + testy, `DateGrouping.cs`), priečinky a súbory spolu.
- Zdieľať ▾: okno Zdieľať Windowsu + príkazy OneDrive a iných rozšírení nájdené v pôvodnom menu
  (`ShellContextMenu.FindCommands`, podľa textu „Zdieľať / odkaz / online / prístup"), e-mail, kopírovanie. Nevyskúšané.
- ZIP ako priečinok (`Finder.Core/Archives/ZipFolderProvider.cs` + testy), ak .zip otvára vstavaný „Komprimovaný
  priečinok"; súbor z archívu sa rozbalí do %TEMP% a otvorí.
- Zobrazenie Ikony: `VirtualizingWrapPanel` (vytvára len viditeľné položky; predtým pri veľkých priečinkoch zamŕzalo),
  miniatúry len zo Shellu (LIFO fronta, zrušenie pri odscrollovaní), ikony cez `IShellItemImageFactory` (ako Prieskumník,
  podľa priradeného programu, v správnej veľkosti a DPI).
- „O aplikácii" (ikonka vpravo dole): viaimagia.com & Claude & Gemini.

### 8.4 Disky v bočnom paneli (28. 11. 2026)
- Skupiny ako vo Finderi: **Tento počítač** (interné disky), **Sieť** (namapované jednotky + UNC shary známych priečinkov, napr. `\\Mac\Home`; klik na „Sieť" otvorí sieťové okolie v Prieskumníkovi), **Vysúvateľné médiá** (USB, CD/DVD, karty, externé SSD; len keď je niečo pripojené).
- Rozdelenie: `Finder.Core/Navigation/DriveGroups.cs` (+ testy). Zbernica (USB/SD/MMC/1394) cez `IOCTL_STORAGE_QUERY_PROPERTY` v `Finder.Shell/Drives.cs`.
- Názvy jednotiek zo shellu (`SHGetFileInfo` + `SHGFI_DISPLAYNAME`), takže zodpovedajú Prieskumníku („vsetko on 'Mac' (W:)").
- Panel sa prestavia pri `WM_DEVICECHANGE` a pri aktivácii okna.
- Tenké posuvníky v štýle Windows 11 (globálny štýl `ScrollBar` v `App.xaml`).
- Screenshoty 21/22 s `--demo-drives` (CI nemá sieť ani USB). Na skutočnom Windows neoverené.
- **Schválený vzhľad (28. 11.):** modrý bočný panel („blue") a karty „both" (tmavší pás + prúžok) sú predvolené; ostatné varianty ostávajú v kontextovom menu panela a pásu kariet.
- **Kontrola pred EXE (28. 11.):** ZIP je len na čítanie (Nový, Vložiť, Zmazať, Premenovať vnútri archívu ukážu hlásenie namiesto chyby Shellu); globálny `DispatcherUnhandledException` zapisuje do `%LOCALAPPDATA%\FinderForWindows\error.log` a aplikácia nepadne; názvy vymeniteľných médií sa necachujú.
- **Nový priečinok (oprava po teste):** keď stojím na priečinku, nový priečinok vznikne **v ňom** (podpriečinok); na súbore vedľa neho. Kontextové menu priečinka má „Nový ›". Varianty ikony A–D: `tools/icon-variants.py`, `design/icon-variants.png` (čaká na výber). Ďalšie EXE len na výslovný súhlas.

### 8.5 ZIP ako na Macu, ťahanie v bočnom paneli (28. 11. 2026)
- **ZIP:** dvojklik rozbalí archív vedľa seba (`Finder.Core/Archives/ZipExtractor.cs` + testy): jeden koreňový priečinok sa nevnára, `__MACOSX`/`.DS_Store` sa vynechajú, existujúci názov dostane číslo, ochrana pred zip slip, rozbaľuje sa do skrytého dočasného priečinka a až potom sa premenuje. Kontextové menu ZIP: „Rozbaliť sem", „Prezrieť obsah bez rozbalenia". Ak je ZIP priradený inému programu (7-Zip…), otvorí sa v ňom.
- **Bočný panel:** položky sa dajú ťahať v rámci skupiny (Obľúbené, disky v Tento počítač / Sieť / Vysúvateľné médiá, Štítky); poradie v `settings.json` (`Favorites`, `SidebarOrder`). Do Obľúbených sa dá potiahnuť ľubovoľný priečinok zo stĺpcov aj z Prieskumníka; pravý klik → „Odstrániť z Obľúbených". Logika v `Finder.Core/Sidebar/SidebarLists.cs` (+ testy), UI v `MainWindow.SidebarDrag.cs`.
- Položky zo stĺpcov / zoznamov sa dajú ťahať ako súbory (aj do Prieskumníka; tam rozhoduje Prieskumník, či kopíruje alebo presúva).
- Ikona: variant B s bledomodrým pásom (`tools/make-icon.py`).
- Neoverené na Windows (ťahanie sa v CI screenshotom overiť nedá).

### 8.6 Kôš, Sieť, Tento počítač vo Finderi; nové O aplikácii (28. 11. 2026)
- `Finder.Core/Navigation/VirtualPlaces.cs` (+ testy): cesty `shell:MyComputerFolder`, `shell:NetworkPlacesFolder`, `shell:RecycleBinFolder` a počítač v sieti `\\Mac`; `PathSegments` ich vie zobraziť (Sieť › Mac).
- `Finder.Shell/VirtualFolderProvider.cs`: Tento počítač = disky (DriveInfo + názov zo shellu), Sieť / `\\server` / Kôš cez `IShellItem` + `IEnumShellItems` (STA). Položky Koša: FullPath = fyzický súbor v `$Recycle.Bin`, Name = pôvodný názov. Obnoviť / Zmazať natrvalo = slovesá `undelete` / `delete` na položke Koša (`BHID_SFUIObject`), Vyprázdniť = `SHEmptyRecycleBin` (Windows sa opýta).
- UI: klik na Tento počítač ukáže disky; Sieť a Kôš (nový v paneli naspodku Miest) sa otvárajú v okne; v Koši tlačidlo „Vyprázdniť kôš", kontextové menu Obnoviť / Zmazať natrvalo; súbor v Koši sa neotvára (ako na Macu), Quick Look áno. Vo virtuálnych miestach nejde Nový / Premenovať / Zmazať disk.
- O aplikácii: dialóg priamo v okne (ContentDialog štýl, nie samostatné okno, ktoré sa v Parallels občas vykreslilo prázdne), menší, s QR Buy me a coffee (`Assets/BuyMeACoffee.png`). `--about` pre screenshot.
- Neoverené na Windows: Sieť (zisťovanie počítačov môže trvať), Obnoviť / Zmazať natrvalo v Koši.
- **Radenie podľa priečinka (28. 11.):** Stiahnuté a Nedávne predvolene podľa dátumu zmeny zostupne, ostatné podľa abecedy; ručná zmena (Zoradiť ▾, hlavička zoznamu) sa zapamätá pre priečinok aktívneho stĺpca (od 3. 12., pozri 8.40) (`settings.json` → `FolderSort`). Logika `Finder.Core/Navigation/FolderSort.cs` (+ testy). Radenie už nie je spoločné pre všetky karty.

### 8.7 História otvárania pre iné aplikácie (28. 11. 2026)
- Finder zapisuje otvorenia súborov a priečinkov do `%LOCALAPPDATA%\FinderForWindows\history.jsonl` a do Nedávnych položiek Windows (`SHAddToRecentDocs`), aby ich videla aplikácia histórie používateľa. Formát a pravidlá: `docs/history-format.md`.
- Kód: `Finder.Core/History/OpenHistory.cs` (+ `HistoryLogTests`), `Finder.Shell/RecentDocs.cs`, `Finder.App.Wpf/MainWindow.History.cs` (priečinok po 1 s výberu, zápis mimo UI vlákna), nastavenie `RecordHistory` (predvolene zapnuté, v režime screenshotu nič).
- Neoverené na Windows: zápis do Recent, súbor reálne vzniká v `%LOCALAPPDATA%`.

### 8.8 Nálezy z EXE (28. 11. 2026, večer)
- Sieť: zisťovanie beží na vlastnom STA vlákne s limitom 6 s (potom sa ukáže, čo sa našlo), doplnia sa počítače zo sieťových jednotiek a Obľúbených (`VirtualPlaces.MergeServers` + testy). Keď sa nenájde nič, ukáže sa hlásenie, ako zapnúť Zisťovanie siete.
- Názvy zdieľaných priečinkov v `\\Mac` sa brali z orezaného zobrazovaného mena („Mac)"); teraz z cesty („Home").
- Obnoviť (tlačidlo, F5, menu): otočí ikonu, obnoví aj hľadanie a disky v paneli.
- Vyprázdniť kôš: modré (AccentButton).
- Neoverené na Windows: Sieť (rýchlosť, ďalšie zariadenia). Položky Siete bez cesty (routery, médiá „::{…}") sa stále nezobrazujú.
- **Quick Look (28. 11. večer):** okno sa v Parallels vykreslilo čierne → softvérové vykresľovanie pre okno Quick Look. PDF, Word, Excel, video… cez preview handler Windows (`Finder.Shell/PreviewHandlers.cs`, mimo procesu cez `CLSCTX_LOCAL_SERVER`, vlákno `ShellThread.Preview`; v UI `PreviewHandlerHost` = HwndHost). Obrázky a text ostávajú vlastným kódom, súbory „len online" handler nedostanú. `--quicklook` + screenshoty 27/28 (screenshot z obrazovky, lebo handler kreslí do cudzieho okna). Word/Excel treba overiť s nainštalovaným Office.

### 8.9 Finder namiesto Prieskumníka (28. 11. 2026)
- Nastavenia (ozubené koliesko v dolnej lište, `--settings`): „Otvárať priečinky vo Finderi namiesto Prieskumníka" a „Zapisovať históriu otvárania".
- Zapnutie zapíše len do **HKCU** (`Finder.Core/Integration/ExplorerReplacement.cs` = zoznam hodnôt + testy, `Finder.Shell/ExplorerIntegration.cs` = zápis):
  predvolené sloveso `Directory\shell` a `Drive\shell` → `FinderForWindows` (príkaz `"exe" "%1"`), Win+E cez
  `CLSID\{52205fd8-5dfb-447d-801a-d0b52f2e83e1}\shell\opennewwindow\command` (+ prázdne `DelegateExecute`). Pôvodné predvolené sloveso sa zálohuje do `Software\FinderForWindows\ExplorerBackup`.
- Vypnutie zmaže presne tieto kľúče a vráti zálohu. Záchrana bez Findra: `%LOCALAPPDATA%\FinderForWindows\Vrátiť Prieskumníka.cmd` (ASCII, len `reg`), uloží sa pri každom zapnutí.
- Pri štarte: ak sa program presunul, cesta sa opraví; ak kľúče zmizli (skript), nastavenie sa vypne a samo sa nezapne.
- Jedna inštancia (`SingleInstance.cs`, mutex + pomenovaná rúra): ďalšie spustenie otvorí novú kartu v bežiacom okne. Argumenty ako explorer.exe (`<priečinok>`, `/select,<súbor>`, `::{CLSID}`) parsuje `LaunchRequest` (+ testy).
- Obmedzenia: „Zobraziť v priečinku" z prehliadačov a iných programov (SHOpenFolderAndSelectItems) a priečinky otvorené explicitným slovesom „open" ide stále do Prieskumníka; zachytiť by sa dali len hookom, čo nerobíme. Dvojklik na priečinok vnútri okna Prieskumníka otvorí Finder.
- Neoverené na Windows: Win+E, plocha, Spustiť (Win+R).

### 8.10 Ťahanie a Späť (28. 11. 2026)
- Pustenie súborov (z Findra aj z Prieskumníka / plochy) na priečinok v stĺpci, na stĺpec, do zoznamu a ikon (`MainWindow.FileOps.cs`). Pravidlá v `Finder.Core/Operations/DropRules.cs` (+ testy): rovnaký disk / share = presun, iný = kópia, Ctrl kópia, Shift presun, Alt alebo Ctrl+Shift odkaz; nie do seba ani do podpriečinka, nie do virtuálnych miest, Koša a ZIP. Cieľ sa zvýrazní rámikom; podržanie nad priečinkom 0,8 s ho otvorí (spring-loaded ako vo Finderi).
- **Späť (Ctrl+Z, aj „Späť: …" v menu prázdneho miesta)**: presun, kópia, vloženie, duplikát, odkaz, nový priečinok / súbor, premenovanie, zmazanie do Koša. Zásobník 50 krokov len v relácii (`UndoStack`). Zmazanie sa vracia nájdením položky v `$Recycle.Bin\<SID>` podľa súboru `$I…` (`RecycleInfo`, + testy) a slovesom „undelete". Sieťové disky Kôš nemajú → zmazanie tam vrátiť nejde.
- Kópia s novým názvom („X (2)") sa pre Späť zistí porovnaním obsahu cieľa pred a po.
- Zatiaľ: výber jednej položky (viac položiek naraz = ďalší krok), Opakovať (Ctrl+Y) nie je.
- Neoverené na Windows: všetko ťahanie (CI to nevie nasimulovať).

### 8.11 Stav OneDrive (28. 11. 2026)
- `Finder.Shell/CloudFiles.cs`: v priečinkoch OneDrive (`%OneDrive%`, `%OneDriveCommercial%`, `%OneDriveConsumer%`) sa pre zástupné súbory volá `CfGetPlaceholderInfo` (handle len s FILE_READ_ATTRIBUTES + OPEN_REPARSE_POINT, nič sa nesťahuje). Mapovanie `CloudStateMapper.From(attributes, inSyncRoot, inSync)` (+ testy): nezosynchronizované = Synchronizuje sa, recall = Iba online, pinned = Vždy v zariadení, ostatné zástupné = Dostupné v zariadení.
- Kontextové menu položky v OneDrive: „Vždy ponechať v tomto zariadení" a „Uvoľniť miesto" (`CfSetPinState`, priečinky rekurzívne; sťahovanie aj uvoľnenie robí OneDrive).
- Sledovanie priečinka v OneDrive reaguje aj na zmenu atribútov, takže ikonky sa menia počas synchronizácie.
- `FileSystemItem.Attributes` (nové pole) nesie atribúty z vyčítania.
- Neoverené na Windows (CI nemá OneDrive): stav Synchronizuje sa, pripnutie / uvoľnenie, výkon v priečinku s tisíckami súborov.

### 8.12 Viac okien (28. 11. 2026)
- Ctrl+N, „Nové okno" (prázdne miesto) a „Otvoriť v novom okne" (priečinok) otvoria ďalšie okno v tom istom procese, posunuté o 32 px. Ďalšie spustenie Findra (Win+E, priečinok z plochy) otvorí tiež nové okno, ako Prieskumník (predtým kartu).
- Prepínače z príkazového riadka (`--search`, `--about`, screenshot…) platia len pre prvé okno (`_windowRequest == null`). Späť (Ctrl+Z) je spoločné pre všetky okná.
- Karta potiahnutá mimo okna (40 px od pásu kariet) sa vytrhne do nového okna pod kurzorom a okno ide s myšou (`TearOffTab`); jediná karta ťahaním posúva okno. Nové okno si zachová koreň stĺpcov (`LaunchRequest.Root`).
- Neoverené na Windows: viac okien naraz, vytrhnutie karty (DragMove hneď po vytvorení okna), aktivácia nového okna z Win+E.

### 8.13 Video a zvuk v Quick Look (28. 11. 2026)
- Video a zvuk (`PreviewLoader.MediaExtensions`) sa v Quick Look prehrávajú cez `MediaElement` a spustia sa samy; klik do obrazu alebo tlačidlo pozastaví, posuvník a čas dole. Pri zvuku je namiesto obrazu ikona.
- Používajú sa kodeky Windows (Media Foundation); chýbajúci kodek (HEVC, niektoré MKV) ukáže správu. Súbory len v cloude (OneDrive) sa neprehrávajú, aby sa nesťahovali.
- Neoverené na Windows.

### 8.14 Výber viacerých, hromadné premenovanie, Quick Look pre výber (28. 11. 2026)
- **Výber viacerých** (Ctrl/Shift + klik, Shift + šípky, Ctrl+A) v stĺpcoch, Zozname, Ikonách, Galérii a vo výsledkoch hľadania. Model: `Column.MultiSelection` / `SelectedItems`, `ColumnNavigator.SelectManyAsync` (+ testy): stĺpce vpravo zmiznú, náhľad ukáže „N položiek", veľkosť a rozsah dátumov, stavový riadok „3 z 12 vybraté".
- Pre celý výber: Kopírovať / Vystrihnúť / Kopírovať ako cesty, Delete (jedno Späť), ťahanie (klik na vybranú položku výber nezruší, zúži sa až po pustení bez ťahania), štítky (ako Finder: ak ho majú všetky, odstráni sa), Odoslať na, **Komprimovať N položiek** (Komprimovaný priečinok Windowsu, názov ZIP určí Windows), vlastné kontextové menu `BuildMultiMenu`.
- **Premenovať N položiek…** (F2 alebo menu): `Finder.Core/Operations/BatchRename.cs` (+ testy) – Nahradiť text / Pridať text / Formát (názov + číslo alebo počítadlo 00001), mení sa len názov bez prípony, kontrola zdvojených a neplatných názvov, ukážka. Premenovanie jedným `IFileOperation` (pri výmene názvov cez dočasné názvy), Späť vráti všetko.
- **Quick Look**: pri výbere viacerých ← → listuje (a „2 z 5" v hlavičke), F alebo tlačidlo = celá obrazovka (Esc späť), R alebo tlačidlo = otočiť fotku (len v náhľade, súbor sa nemení).
- `--select "a|b|c"` vyberie viac položiek (screenshoty 31, 32).
- Neoverené na Windows: všetko z tohto bodu (najmä ťahanie viacerých a Shift + šípky v stĺpcoch).

### 8.15 Hľadanie v obsahu, filtre, uložené hľadania (28. 11. 2026)
- Lišta hľadania: **Názov / Obsah**, **Druh ▾** (Priečinky, Obrázky, Videá, Hudba, PDF, Dokumenty, Tabuľky, Prezentácie, Text, Archívy, Aplikácie), **Zmenené ▾** (Dnes, 7 dní, mesiac, rok). Filtre sa dajú písať aj do poľa: `druh:pdf`, `kind:obrázok`, `zmenené:týždeň`. Model: `Finder.Core/Search/SearchQuery.cs`, `Finder.Core/Models/FileKinds.cs` (+ testy).
- **Obsah**: v používateľskom priečinku cez index Windows (`Finder.Shell/WindowsSearchIndex.cs`, ADO + Search.CollatorDSO, nájde aj Word, Excel, PDF; súbory sa neotvárajú). Mimo indexu (sieť, `\\Mac\Home`, iné disky) sa čítajú len textové súbory do 4 MB (`TextContent`), nikdy nie súbory len v cloude.
- **Uložiť** = uložené hľadanie (inteligentný priečinok) v ľavom paneli pod Obľúbenými (`settings.json` → `SavedSearches`), pravý klik → Odstrániť.
- Screenshot 33 (`--search-contents`). Neoverené na Windows: index (dostupnosť služby Windows Search, diakritika v indexe), uložené hľadania.

### 8.16 Zoskupenie a veľkosti priečinkov (28. 11. 2026)
- Zoradiť ▾ → **Zoskupiť podľa**: Automaticky (dátum pri radení podľa dátumu, ako doteraz), Bez skupín, Dátumu, **Druhu**, **Veľkosti** (`Finder.Core/Navigation/ItemGroups.cs` + testy, `DateGrouping.SetItems(…, GroupMode)`). Platí pre stĺpce a Zoznam, uložené v `settings.json` → `GroupBy`.
- Zoradiť ▾ → **Počítať veľkosti priečinkov (Zoznam)**: `FolderSizeText` sčíta veľkosť obsahu na pozadí (max. 2 naraz, len metadáta, bez odkazov), výsledok v pamäti.
- Screenshoty 34, 35 (`--group Kind`, `--folder-sizes`). Neoverené na Windows: rýchlosť počítania veľkých priečinkov.

### 8.17 Možnosti zobrazenia, Prejsť na priečinok (28. 11. 2026)
- **Ctrl+J** (aj Zoradiť ▾ a pravý klik na prázdne miesto → Možnosti zobrazenia…): veľkosť ikon (32–256 px) a písma pre priečinok (koreň karty), „Použiť ako predvolené" (ako Finder: zruší vlastné nastavenia priečinkov). `settings.json` → `ViewOptions`, zdroje okna `IconSize`, `IconCellWidth`… (`MainWindow.ViewOptions.cs`).
- **Ctrl+Shift+G / Ctrl+L** = Prejsť na priečinok: písanie cesty v adresnom riadku (bez adresného riadka dialóg), `~` = domov, `/` ako `\`, **Tab doplní** názov priečinka (`Finder.Core/Navigation/GoToPath.cs` + testy).
- Screenshot 36 (`--icon-size 128`). Neoverené na Windows.

### 8.18 Údaje v náhľade, zlúčenie okien (28. 11. 2026)
- **Náhľadový panel** ukazuje údaje zo systému vlastností Shellu (`Finder.Shell/ShellProperties.cs`, len rýchle vlastnosti, nič sa nesťahuje): fotka (rozmery, odfotené, fotoaparát, ohnisková vzdialenosť, clona, expozícia, ISO), video (dĺžka, rozlíšenie, snímky/s), hudba (interpret, album, dátový tok), dokument (názov, autor, strany, slová). Texty formátuje Windows.
- **Pravý klik na kartu**: Nová karta, Presunúť kartu do nového okna, **Zlúčiť všetky okná** (aj Ctrl+Shift+M), Zavrieť ostatné karty. Karta vytrhnutá z okna a pustená nad pásom kariet iného okna sa do neho pridá.
- Lišta hľadania sa pri úzkom okne zalamuje (predtým sa „Zmenené" prekrývalo s počtom výsledkov).
- Neoverené na Windows.

### 8.19 Okno Informácie (28. 11. 2026)
- **Ctrl+I** (a „Informácie" v menu, aj pre viac položiek, najviac 10 okien): `InfoWindow` ako vo Finderi – ikona, názov, štítky, Všeobecné (druh, veľkosť – pri priečinku spočíta súbory a priečinky na pozadí –, umiestnenie s odkazom, dátumy, OneDrive, **Zamknuté** = atribút len na čítanie), Viac informácií (`ShellProperties`), Názov a prípona (Enter premenuje cez `IFileOperation`), Otvoriť v aplikácii (`ShellInfo.GetDefaultAppName`, Zmeniť…), Náhľad, Zdieľanie a povolenia → pôvodné Vlastnosti Windowsu. **Alt+Enter** ostáva pôvodné Vlastnosti.
- Samostatné okno so softvérovým vykresľovaním (ako Quick Look, kvôli Parallels). Screenshot 37 (`--info`). Neoverené na Windows.

### 8.20 Štítky uložené pri súbore (28. 11. 2026)
- Okrem `tags.json` sa štítky zapisujú aj do alternatívneho prúdu NTFS `súbor:Finder.Tags` (`Finder.Shell/TagStreams.cs`), dátum zmeny súboru sa zachová. Prúd ide so súborom pri presune a premenovaní aj v Prieskumníkovi a pri kopírovaní na NTFS.
- Pri otvorení priečinka (raz za reláciu) sa štítky z prúdov načítajú (`TagStore.Import` + testy): položka presunutá mimo aplikácie si štítok zachová. `tags.json` má prednosť.
- **Obmedzenie:** len lokálne NTFS disky mimo OneDrive. Na sieti (aj `\\Mac\Home` v Parallels), FAT/exFAT a v OneDrive ostávajú štítky len v `tags.json` (OneDrive prúdy nesynchronizuje a zápis by mohol súbor stiahnuť).
- Neoverené na Windows.
- **Oprava (28. 11. večer):** nové okno (Ctrl+N) sa v Parallels vykreslilo len po kúskoch (biele, viditeľná len zvýraznená položka panela). Ďalšie okná (`_windowRequest != null`) používajú softvérové vykresľovanie ako Quick Look. Neoverené v Parallels.

### 8.21 Inštalátor (Inno Setup) (28. 11. 2026)
- `installer/FinderForWindows.iss` + `installer.ps1` / `installer.cmd` (publikuje exe, uloží „Vrátiť Prieskumníka.cmd", spustí ISCC). CI pri `publish_exe` zostaví aj artifact **FinderForWindows-Setup** (Inno Setup cez choco, ak chýba). Verzia `0.9.<číslo behu>`.
- Inštalácia pre aktuálneho používateľa bez práv správcu (`%LOCALAPPDATA%\Programs\FinderForWindows`). Voľba „Otvárať priečinky vo Finderi namiesto Prieskumníka" (predvolene vypnutá, pri aktualizácii si pamätá poslednú voľbu; nezaškrtnutá = vráti Prieskumníka).
- Ponuka Štart: Finder pre Windows, **Vrátiť Prieskumníka** (cmd, funguje aj bez Findra), Finder namiesto Prieskumníka, Odinštalovať.
- Odinštalovanie **vždy** vráti Prieskumníka (`--explorer-off` + záložné `reg delete` pre Win+E) a opýta sa, či ponechať nastavenia a štítky.
- Nové prepínače aplikácie bez okna: `--explorer-on`, `--explorer-off`, `--write-restore-script <priečinok>` (`App.RunSetupCommand`).
- Neoverené na Windows (inštalácia, odinštalovanie, Win+E po odinštalovaní).
- **Oprava (28. 11. noc):** Ctrl+V pri vybranom priečinku vkladá **do neho** (`PasteTarget`); na súbore vedľa neho; pri výbere viacerých a pri vkladaní priečinka samého do seba do zobrazeného priečinka.
- **Oprava (28. 11. noc):** ZIP sa vždy rozbalí do priečinka s názvom archívu (ADV.zip → ADV). Jediný koreňový priečinok sa nevnára len vtedy, keď má rovnaký názov; inak ostane vnútri (ADV/Projekt/…). Predtým sa priečinok volal podľa koreňa archívu a vyzeralo to, že sa obsah rozsypal vedľa.
- **Karty (28. 11. noc):** poloha modrého pásika je samostatné nastavenie `TabStripeBottom` (hore/dole), nezávislé od štýlu kariet. Mení sa v Nastaveniach (sekcia Karty: štýl + „Modrý pásik dole na karte") aj pravým klikom na pruh kariet (Pásik hore / Pásik dole). Starší štýl `both-bottom` sa číta ako `both` + dole. Prepínač `--tab-stripe top|bottom`. Zmena sa prejaví vo všetkých oknách. Predvolené ostáva hore.
- **Oprava (30. 11.):** Ctrl+T / Ctrl+N (a ďalšie príkazy okna: Ctrl+W, Ctrl+Tab, Ctrl+1–9, Ctrl+J, Ctrl+L, Ctrl+F, Ctrl+Shift+M/G) prestali fungovať, keď mal fokus textový box (adresný riadok, hľadanie), aj **skrytý** – po Enter v adresnom riadku sa box schoval, ale fokus v ňom ostal a okno ignorovalo všetky skratky. Teraz: príkazy okna fungujú aj počas písania, skrytý box vráti fokus do stĺpca, Enter v adresnom riadku presunie fokus do stĺpca. Quick Look posiela Ctrl+T/N oknu Findra, Ctrl+W zavrie Quick Look.
- Test skratiek v CI: `--send-keys "ctrl+L ctrl+T ctrl+N"` pošle skutočné klávesy (SendInput) a zapíše `<screenshot>.keys.txt` (počet okien, kariet, fokus). Screenshoty 40 a 41.

### 8.22 Preklady a jazyk podľa Windowsu (30. 11. 2026)
- Jazyky: slovenčina (zdroj), angličtina, čeština, nemčina, maďarčina, poľština, ukrajinčina, hebrejčina, arabčina. Jazyk sa volí podľa Windowsu (neznámy jazyk = angličtina), dá sa zmeniť v Nastaveniach → Jazyk (platí po reštarte). Prepínač `--lang <kód>` pre screenshoty.
- `Finder.Core/Localization/Loc.cs`: `T`, `F`, `Plural` (pravidlá množného čísla pre sk/cs, pl, uk, ar, ostatné 1/viac), `N` (kľúč prekladaný až pri zobrazení: názvy štítkov sa ukladajú po slovensky). Kľúč = slovenský text z kódu; preklady sú vložené JSON súbory `strings.<jazyk>.json` (`WithCulture=false`, inak by MSBuild z nich spravil satelitné assembly).
- XAML: `{local:T 'text'}` (`TExtension`). Dátumy a čísla podľa jazyka (`Loc.Culture`; ak sa jazyk zhoduje s regionálnymi nastaveniami Windowsu, použijú sa tie). Formát dlhého dátumu je súčasť prekladu (`d. MMMM yyyy`).
- Sprava doľava (he, ar): `FlowDirection` v konštruktore každého okna (class handler na Loaded nestačí: WPF posiela Loaded len prvkom s vlastnou obsluhou), šípky späť/dopredu a ‹ › z `Glyphs`. Screenshot cez RenderTargetBitmap vychádza prevrátený, preto sa pri RTL prevráti späť.
- Test `LocalizationTests`: každý text z kódu a XAML má preklad v každom jazyku, rovnaké {0}, {1}…, preklady sa dajú naformátovať; pravidlá množného čísla a voľba jazyka.
- Neprekladá sa: názvy súborov skriptov („Vrátiť Prieskumníka.cmd"), kľúčové slová hľadania (`druh:`, `zmenené:`), ukážkové dáta v `tests/fixtures`, inštalátor (zatiaľ SK/CZ).
- Preklady urobil Claude; odporúčam, aby ich skontroloval rodený hovoriaci (hlavne HE, AR, UK, HU).
- Screenshoty 50–61 (`--lang`).

### 8.23 Dátum s časom a údaje z dokumentov Office (30. 11. 2026)
- Náhľadový panel a okno Informácie ukazujú pri „Vytvorené" a „Zmenené" aj čas (`MainWindow.FormatDateTime`, formát je súčasť prekladu: „d. MMMM yyyy 'o' H:mm"). Stĺpce a zoznam ostávajú pri krátkom dátume.
- `Finder.Core/Documents/OfficeDocument.cs`: číta docx/xlsx/pptx (aj makrá, šablóny, vsdx) priamo zo ZIP-u (docProps/core.xml, app.xml, xl/workbook.xml), bez Office. Údaje: názov, predmet, autor, naposledy uložil, naposledy uložené (dátum a čas z dokumentu), obsah vytvorený, revízia, celkový čas úprav, strany, slová, znaky, riadky, odseky, snímky (skryté, poznámky), hárky Excelu s názvami, firma, kľúčové slová, kategória, komentáre, šablóna (okrem Normal.dotm), naposledy vytlačené, aplikácia. Testy `OfficeDocumentTests`.
- `DocumentDetails` (WPF) skladá riadky: náhľad ukazuje podstatné (autor, naposledy uložil ak je iný, uložené, strany/snímky/hárky, slová, čas úprav), Informácie všetko. Súbor „iba online" sa neotvára; pred otvorením sa znovu overia atribúty (RECALL_ON_DATA_ACCESS/RECALL_ON_OPEN/OFFLINE).
- Staré .doc/.xls/.ppt a iné formáty cez vlastnosti Shellu (`ShellProperties.Wanted` doplnené o Predmet, Naposledy uložil, Naposledy uložené, Čas úprav, Revízia, Firma, Kľúčové slová, Komentáre, Snímky).
- Ukážkový `Špecifikácia.docx` je teraz skutočný dokument s vlastnosťami; screenshoty 42–44.
- Neoverené: hodnoty Shellu pre staré .doc (CI nemá také súbory); dátum „Naposledy uložené" uloží Office, pri súboroch z iných programov môže chýbať.
- Oprava (hlásené používateľom): náhľad Wordu hlásil „The method or operation is not implemented". Preview handler Office vráti E_NOTIMPL (v .NET NotImplementedException) pri niektorom spôsobe inicializácie; `PreviewHandlerSession` teraz skúša stream → položku → súbor a NotImplementedException zachytáva; `PreviewHandlerHost.ShowAsync` akúkoľvek chybu cudzieho handlera zapíše do error.log a ukáže náhradný náhľad. V CI neoveriteľné (nie je tam Office).

### 8.24 Kontextové menu: terminál, Kopírovať do, Presunúť do (30. 11. 2026)
- „Otvoriť v termináli ›" (položka aj prázdne miesto; pri súbore jeho priečinok): Windows Terminal (ak je alias `wt.exe`), PowerShell (pwsh 7, inak Windows PowerShell), Príkazový riadok, a PowerShell/Príkazový riadok ako správca (`runas`, priečinok sa nastaví príkazom, lebo zvýšený proces štartuje v System32). Nie pre virtuálne miesta.
- „Kopírovať do ›" a „Presunúť do ›" (jedna aj viac položiek): naposledy použité ciele (`AppSettings.RecentDestinations`, logika `Finder.Core.Operations.RecentDestinations` s testami), obľúbené zo sidebaru (bez Nedávnych), „Vybrať priečinok…" (OpenFolderDialog). Vykonáva sa cez `CopyIntoAsync`/`MoveIntoAsync` (IFileOperation, Späť).
- Screenshoty 45–47 cez nový prepínač `--context-menu "<podmenu>"` (okno + menu + podmenu vykreslené do jedného obrázka).
- Neoverené v CI: skutočné spustenie terminálu a dialóg výberu priečinka.

## 9. Zapísané na ďalšie zostavenie (30. 11. 2026, požiadavky používateľa)
1. **Rýchle prepnutie dialógov Otvoriť / Uložiť ako** (ako Listary, Directory Opus): keď je v inej aplikácii otvorený systémový dialóg súborov, klávesová skratka (návrh Ctrl+G alebo Ctrl+Alt+F, nastaviteľná) ho prepne do priečinka, ktorý je práve otvorený vo Finderi (aktívna karta posledného aktívneho okna). Návrh riešenia: globálna skratka `RegisterHotKey`, nájsť popredné okno triedy `#32770` s ovládačom `DirectUIHWND`/`ComboBoxEx32` (pole Názov súboru), vložiť cestu a Enter (WM_SETTEXT + BN_CLICKED na „Otvoriť"/„Uložiť"), pôvodný názov súboru vrátiť späť. Pri otvorenom dialógu aj malé plávajúce tlačidlo Findra pri jeho okraji (vlastné okno, nie zásah do dialógu) s ponukou: aktuálny priečinok Findra, cesty všetkých otvorených kariet, Pripnuté (obľúbené) a Často používané (rovnaké ako ponuka ikony na paneli úloh). Systémový dialóg sa nenahrádza. Overiť s dialógmi Win32 (IFileDialog), starými (GetOpenFileName) aj v Office. Bez hookov a bez injektovania do cudzích procesov.
2. **Finder ako predvolený správca súborov** (Win+E, otvorenie priečinka z inej aplikácie, „Zobraziť v priečinku"), s možnosťou vrátiť Prieskumníka. Základ už existuje (8.9: Nastavenia → „Otvárať priečinky vo Finderi namiesto Prieskumníka", HKCU, záloha, `Vrátiť Prieskumníka.cmd`, odinštalovanie vždy vráti). Chýba: (a) overiť na skutočnom Windowse Win+E, plochu, Win+R; (b) „Zobraziť v priečinku" z prehliadačov a programov (SHOpenFolderAndSelectItems, `explorer /select,`) dnes ide do Prieskumníka – preskúmať registráciu `Folder\shell` / `explore` slovesá a `DelegateExecute`, inak sa to bez hooku nedá; (c) jasne viditeľné „Vrátiť Prieskumníka" v Nastaveniach.

### 8.25 Sieťové jednotky v bočnom paneli (1. 12. 2026)
- Namapované sieťové disky sa zobrazujú ako „(T:) nav_objednavky" (písmeno vpredu, len názov zdieľaného priečinka); celá cesta `\\nas.local\nav_objednavky` je len v tooltipe. Zdieľané priečinky bez písmena len názvom („Home"), cesta v tooltipe. Logika `DriveGroups.NetworkDriveTitle` / `ShareName` (+ testy). Sprava doľava `Loc.Ltr` pridá LRM aj pred úvodnú zátvorku.
- Screenshoty 21, 22, 48 (tooltip cez nový prepínač `--tooltip "<text>"`), 49 (hebrejčina).

### 8.26 Spúšťanie súborov ako v Prieskumníkovi (1. 12. 2026)
- Hlásené: spustenie stiahnutého inštalátora z Findra → „An error occurred trying to start process … Access is denied" (po výzve SmartScreen). Process.Start(UseShellExecute) volá ShellExecuteEx so SEE_MASK_FLAG_NO_UI, takže Windows nemôže dokončiť SmartScreen/UAC. Nové `Finder.Shell/ShellLaunch.Open`: ShellExecuteEx s oknom vlastníka, bez NO_UI, pracovný priečinok = priečinok súboru; zrušenie (1223) bez hlášky, iná chyba sa zapíše do error.log.
- Používateľ hlásil rovnakú hlášku aj pri spustení cez Prieskumník; text hlášky je z .NET (proces Findra), takže to bolo pravdepodobne okno, ktoré ešte ukazoval bežiaci Finder. Neoverené na Windows so SmartScreen.
- Používateľ neskôr napísal, že chyba bola v starej verzii; oprava ostáva (je správna aj tak).

### 8.27 Ponuka ikony na paneli úloh (Jump List) (1. 12. 2026)
- `TaskbarJumpList` (WPF `System.Windows.Shell.JumpList`): Pripnuté = obľúbené z bočného panela (bez Nedávnych), Často používané = `Finder.Core.History.FrequentFolders` z history.jsonl (počet a čerstvosť návštev, polčas 14 dní, max 8, bez pripnutých; + testy), úlohy Nové okno, Tento počítač, Kôš. Kliknutie spustí exe s cestou, bežiaca inštancia otvorí nové okno.
- Aktualizuje sa pri štarte, po uložení nastavení (zmena obľúbených) a po zápise priečinka do histórie (spojené do jednej aktualizácie po 3 s). Pri vypnutej histórii len Pripnuté.
- Nie je: pripínanie z ponuky (Windows to dovolí len pre vlastné kategórie Recent/Frequent registrovaných typov súborov); položku sa dá odobrať pravým klikom. „Hľadať…" a „Nová karta" by potrebovali nové prepínače pre druhú inštanciu.
- Neoverené: panel úloh v CI nevidno, overiť na Windows.

### 8.28 Tento počítač v skupinách, sieťové disky ako „nav_objednavky (T:)" (1. 12. 2026)
- „Tento počítač" (všetky zobrazenia okrem Ikon/Galérie) vždy so skupinami ako dni v Stiahnutých: Pevné disky, Sieťové jednotky, Vysúvateľné médiá; v skupine abecedne (`ItemGroups.Drive`, `SortDrives`, `FileSystemItem.Drive`; + test).
- Sieťové jednotky (ľavý panel aj Tento počítač) ako pevný disk: „nav_objednavky (T:)" (`DriveGroups.NetworkDriveTitle`). Celá cesta k serveru v tooltipe panela a v náhľade ako riadok „Sieťová cesta" (`VirtualFolderProvider.NetworkPaths`).
- Screenshoty 62, 63 (`--demo-drives --demo-root <priečinok>` ukáže ukážkové disky aj v Tento počítač).

### 8.29 Ikony zariadení v Sieti (1. 12. 2026)
- Počítače v Sieti už nie sú žlté priečinky: `FileSystemItem.Device` (`NetworkDevice`: Computer, Mac, Server, Printer, Media, Phone) podľa názvu (`NetworkDevices.Classify` + testy; Windows druh zariadenia neposiela). Ikona Segoe Fluent (PC, notebook pre Mac, disk pre NAS/server, tlačiareň, TV, telefón) vo všetkých zobrazeniach a v náhľade; náhľad ukáže druh a sieťovú cestu.
- Screenshoty 64, 65 (`--demo-drives` dopĺňa aj ukážkovú Sieť, `VirtualFolderProvider.NetworkOverride`).

### 8.30 Skok písaním, obnovenie okien, vysunutie USB, sieťové jednotky (1. 12. 2026)
Body 1, 3, 4, 5 z porovnania s Finderom a Prieskumníkom (bod 2 „skryté súbory" už existoval – tlačidlo v paneli nástrojov; používateľ nechcel nič meniť). Body 6–13 (rýchle akcie, zlúčenie priečinkov, filter v Zozname, vlastné stĺpce, dva panely, porovnanie priečinkov, predchádzajúce verzie) neskôr.
- **Skok písaním názvu**: v stĺpci aj v Zozname / Ikonách / Galérii stačí písať, výber skočí na prvú položku s predponou. Pauza 1 s začne nové hľadanie, opakované písmeno prechádza položkami na to písmeno, veľké/malé písmená a diakritika sa nerozlišujú („sk" → Školenia). Počas písania patrí medzerník do názvu, nie Quick Look. `Finder.Core.Navigation.TypeSelect` (+ testy), `MainWindow.TypeSelect.cs` (PreviewTextInput okna, nie v textových poliach ani pri hľadaní).
- **Obnovenie okien a kariet**: pri zatvorení posledného okna a pri odhlásení/vypnutí Windowsu (`App.SessionEnding`) sa uložia všetky okná s kartami (cesta, koreň stĺpcov, zobrazenie, aktívna karta) do `settings.json` (`Session`). Pri spustení bez priečinka (Start, panel úloh) sa obnovia; Win+E a otvorenie priečinka z iného programu otvoria len to, čo sa žiada. Neexistujúce miesta sa vynechajú (kontrola mimo UI vlákna, max 3 s kvôli odpojeným sieťovým jednotkám). Vypínač v Nastaveniach → Karty. `Finder.Core.Tabs.SessionState` (+ testy), `MainWindow.Session.cs`. Test: `--session "*C:\a|C:\b;D:\"`.
- **Vysunúť**: tlačidlo ⏏ pri vysúvateľných médiách v ľavom paneli (ako vo Finderi), položka „Vysunúť" v ich kontextovom menu aj v Tento počítač. Sloveso shellu `eject` (rovnaké ako v Prieskumníkovi, hlásenia ukáže Windows). Predtým Finder z jednotky odíde vo všetkých oknách a kartách, aby ju sám nedržal.
- **Sieťové jednotky**: „Pripojiť sieťovú jednotku…" (systémový dialóg `WNetConnectionDialog`) v kontextovom menu Tento počítač / Sieť v paneli, na pozadí týchto miest a pri sieťových jednotkách. „Odpojiť sieťovú jednotku" (⏏ pri namapovanej jednotke s písmenom, kontextové menu): `WNetCancelConnection2` natrvalo; pri otvorených súboroch otázka, či odpojiť nasilu. `Finder.Shell.DriveActions`, `MainWindow.DriveActions.cs`.
- Screenshoty 66–71 (`--context-menu "sidebar:<názov>"` = kontextové menu položky panela, `--send-keys "type:sk"` = písanie).
- Neoverené na skutočnom Windowse: vysunutie skutočného USB, dialóg pripojenia, odpojenie s otvorenými súbormi, obnovenie po odhlásení.

### 8.31 Spúšťanie z rozbaleného ZIP znova (1. 12. 2026)
- Používateľ znova hlásil „An error occurred trying to start process … with working directory …\Programs\FinderForWindows. Access is denied" pri spustení FinderForWindows-Setup-0.9.173.exe z priečinka, ktorý Finder rozbalil. Text aj pracovný priečinok (priečinok aplikácie) pochádzajú z Process.Start, ktorý od 8.26 pri otváraní súborov nie je v kóde: hlášku ukázal ešte bežiaci starší Finder (0.9.156), z ktorého sa inštalátor 0.9.173 spúšťal. Oprava 8.26 je prvýkrát v 0.9.173.
- Doplnené, aby to bolo ako v Prieskumníkovi: rozbalené súbory z archívu stiahnutého z internetu dostanú Mark of the Web (Zone.Identifier so ZoneId 3/4, ReferrerUrl = archív), takže SmartScreen funguje rovnako (`Finder.Core.Archives.MarkOfTheWeb` + testy; aj pri otvorení súboru priamo zo ZIP). Terminál („Otvoriť v termináli", aj ako správca) tiež cez `ShellLaunch` (ShellExecuteEx s UI), nie Process.Start.
- Ďalšie zistenie (snímky používateľa): pri bežiacom Finderi nevedel ani Prieskumník rozbaliť ten istý ZIP („Nepodarilo sa vytvoriť cieľový súbor", aj do %TEMP%, kam Finder nesiaha); po zatvorení Findra a novom pokuse všetko fungovalo. Otvorený súbor vo Finderi to byť nemôže (iná cesta). Kód prejdený: rozbaľovanie, ZIP ako priečinok, miniatúry, vlastnosti, náhľady, štítky súbory po sebe zatvárajú (nový test `Extracted_files_and_archive_are_not_held_open`, beží aj na Windows v CI). Najpravdepodobnejšie Microsoft Defender: nový nepodpísaný 47 MB inštalátor kontroluje v cloude („Block at first sight") a dovtedy k nemu odmieta prístup. Riešenie natrvalo: podpísať inštalátor (Azure Trusted Signing alebo certifikát) a dávať ho ako samostatný .exe (GitHub Release), nie v ZIP. Hláška pri chybe 5/32/225 teraz radí skúsiť o chvíľu znova.

### 8.32 Prepínanie dialógov Otvoriť / Uložiť ako (1. 12. 2026, bod 9.1)
- `DialogSwitcher` (WPF) + `Finder.Shell.FileDialogs` + `Finder.Core.Integration.DialogTargets` (+ testy). Udalosť popredia cez `SetWinEventHook(EVENT_SYSTEM_FOREGROUND, WINEVENT_OUTOFCONTEXT)` – nič sa nevkladá do cudzích procesov. Dialóg = okno `#32770` s poľom Názov súboru (cmb13 1148 / edt1 1152).
- Kým je dialóg v popredí: Ctrl+G (RegisterHotKey len vtedy; ak ho má iný program, ostane tlačidlo) prepne dialóg do priečinka aktívnej karty naposledy aktívneho okna Findra. Prepnutie: cesta do poľa Názov súboru (WM_SETTEXT), BN_CLICKED na Otvoriť/Uložiť, pôvodný názov sa vráti.
- Malé tlačidlo s ikonou Findra v titulnom pruhu dialógu (vlastné okno vlastnené dialógom, WS_EX_NOACTIVATE, ide s dialógom): ponuka Aktuálne vo Finderi, Otvorené karty (všetky okná), Pripnuté, Často používané. Len cesty, ktoré sa dajú napísať (nie Tento počítač, nie vnútro ZIP), každá raz.
- Vypínač v Nastaveniach (predvolene zapnuté). Test v CI: `--dialog-test` (screenshot 72 a 72-…-menu, log .dialog.txt; dialóg otvorí PowerShell/WinForms).
- Obmedzenie: v dialógu „Vybrať priečinok" stlačenie Vybrať priečinok s cestou priečinok rovno vyberie (zavrie dialóg). Neoverené: Office, staré dialógy GetOpenFileName, dialógy spustené ako správca (Finder bez správcu do nich nemôže písať – UIPI).

### 8.33 Ikony diskov v Tento počítač (1. 12. 2026)
- Disky v Tento počítač už nie sú žlté priečinky: ikona podľa druhu ako vo Finderi (pevný disk, sieťová jednotka, USB / karta / DVD) vo všetkých zobrazeniach a v náhľade (`FileSystemItem.IsDevice` platí aj pre `Drive`, `Formats.DeviceGlyph` berie položku). Stĺpec Druh: Pevný disk / Sieťová jednotka / Vysúvateľné médium. Screenshoty 62, 63, 73, 74.
- Doplnené: pod názvom disku v Ikonách pásik obsadenia (červený pod 10 % voľného, ako Prieskumník) a „87 GB voľných z 512 GB"; v náhľade riadky Kapacita a Voľné (`FileSystemItem.Space` = `DriveSpace` z DriveInfo, číta sa mimo UI vlákna pri zostavení Tento počítač; + testy).

### 8.34 Sekcia Cloud v ľavom paneli, poradie Vysúvateľné médiá nad Sieťou (1. 12. 2026)
- Cloud: OneDrive (osobný aj firemný s názvom organizácie), Dropbox (aj Business), Google Drive (virtuálna jednotka alebo priečinok), iCloud Drive, Synology Drive, Box, MEGA, pCloud, Nextcloud, ownCloud, Proton Drive, Sync, Tresorit a všeobecne každý poskytovateľ Cloud Files API (HKLM\…\Explorer\SyncRootManager, UserSyncRoots podľa SID). Zdroje: register OneDrive Accounts, info.json Dropboxu, nextcloud.cfg/owncloud.cfg, menovky jednotiek, predvolené priečinky v profile. Logika a rozbor v `Finder.Core.Integration.CloudLocations` (+ testy), čítanie v `Finder.Shell.CloudServices`. Zisťuje sa raz na pozadí, panel sa doplní po dokončení (štart nečaká); nič sa nesťahuje.
- Pravý klik → Skryť z ľavého panela; Nastavenia → Cloud v ľavom paneli (zaškrtnuté = zobrazené). `AppSettings.HiddenCloud`. Poradie sa dá meniť ťahaním (skupina „cloud").
- Poradie diskov: Pevné disky, Vysúvateľné médiá, Sieť (panel aj Tento počítač).
- Screenshoty 75–77. Neoverené na skutočnom PC s týmito službami (CI ich nemá; ukážkové položky pri `--demo-drives`).

### 8.35 Ostré ikony diskov, oprava Ctrl+G v dialógoch
- Ikony diskov boli symbol písma zväčšený cez `Viewbox` pri `TextFormattingMode=Display` (rozmazané, pixelové). Nový ovládací prvok `DeviceIcon`: disky sú vektorové kresby `DriveFixedImage` / `DriveRemovableImage` / `DriveNetworkImage` (App.xaml), ostatné zariadenia symbol písma vo veľkosti 64 s `Ideal`.
- Ctrl+G (hlásené: „nič sa nestane, Windows cinkne"): dialóg príde do popredia skôr, ako má pole Názov súboru, takže sa nerozpoznal a skratka sa nezaregistrovala. Teraz sa okno `#32770` skúša ešte 3 s. Ak Ctrl+G vlastní iný program, použije sa nízkoúrovňový hook klávesnice len kým je dialóg v popredí. Bez priečinka vo Finderi Ctrl+G ukáže ponuku.
- Test v CI (`--dialog-test`) teraz ide skutočnou cestou (udalosť popredia + stlačenie Ctrl+G cez `keybd_event`), stav zapíše do `.dialog.txt`.
- Neoverené: dialógy aplikácií spustených ako správca (UIPI blokuje správy z neelevovaného Findra).
- Kontextová ponuka položky: „Vlastnosti" (Alt+Enter, pôvodné okno Windowsu cez `SHObjectProperties`) nad „Zobraziť ďalšie možnosti"; v ponuke pozadia premenované „Informácie o priečinku" → „Vlastnosti" (otváralo to isté okno).

### 8.36 Posuvníky, Quick Look, plné a prázdne priečinky (1. 12. 2026)
- Posuvníky: 14 px široká oblasť (predtým 8), palec 5 px, pri prejdení myšou 10 px. Rolovanie kolieskom v stĺpcoch a zozname po pixeloch (`WheelScroll`, `VirtualizingPanel.ScrollUnit=Pixel`): riadky Windowsu × 20 px (predtým 3 celé riadky ≈ 84 px). Ikony: 96 px na zúbok (predtým 120).
- Quick Look: okraj na zmenu veľkosti 8 px; natívny náhľad (`PreviewHandlerHost`, vlastné HWND) má okraj 8 px, inak prekrýval okraje okna a dalo sa ťahať len hore. Neoverené v CI (zmena veľkosti myšou sa nedá nasnímať).
- `FolderShape`: plný priečinok má list papiera a prednú stranu (ako macOS), prázdny ostáva ako predtým. Zisťuje sa na pozadí (prvá neskrytá položka), pamäť 20 s, sieťové a virtuálne cesty sa nezisťujú (kreslia sa ako plné).
- Fajka „dostupné v zariadení" (OneDrive a iné cloudy) je modrá namiesto zelenej (`FinderCloudGreenBrush`, tokens `cloudGreen`), na želanie používateľa.

### 8.37 Presúvanie sekcií ľavého panela (1. 12. 2026)
- Sekcie Obľúbené, Cloud, Miesta a Štítky sa presúvajú ťahaním nadpisu (modrá čiarka ukáže miesto). Poradie je v `SidebarOrder["sections"]`, platí pre všetky okná. Pravý klik na nadpis: „Obnoviť pôvodné poradie sekcií". Vysúvateľné médiá a Sieť sú podskupiny Miest, nie samostatné sekcie.
- Screenshot `78-sidebar-section-order` (`--section-order`). Samotné ťahanie myšou sa v CI nesníma.
- Vysúvateľné médiá a Sieť sú samostatné sekcie (`removable`, `network`), presúvajú sa ako ostatné. V sekcii Sieť je prvá položka „Počítače v sieti" (sieťové okolie). Staré uložené poradie: nové sekcie sa vložia za svojho predvoleného suseda (`SidebarLists.WithDefaults`, testy).

### 8.38 Spúšťanie stiahnutých .exe (2. 12. 2026)
- Hlásené: stiahnuté .exe v Stiahnutých sa z Findra nespustí (ako predtým ZIP s inštalátorom). Príčina nepotvrdená (príznak a error.log od používateľa chýbajú). `OpenFile`: ak ShellExecuteEx zlyhá, alebo vráti „zrušené" (1223) skôr ako za 1,5 s (výzva SmartScreen sa vôbec neukázala), súbor sa otvorí cez `explorer.exe <cesta>` – rovnako ako dvojklik v Prieskumníkovi. Každé zlyhanie sa zapíše do error.log s kódom a časom.
- Kontrola kódu (2. 12.): pri presune sekcie ostanú práve skryté sekcie (Vysúvateľné médiá bez USB) za svojím susedom, nie na konci (`WithDefaults(saved, moved)`, test). `FolderShape`: priečinok, ktorý sa nedá prečítať (v ZIP, bez prístupu), sa kreslí ako plný.

### 8.39 Sieťové umiestnenia (2. 12. 2026)
- Sekcia Sieť ukazuje aj sieťové umiestnenia z Prieskumníka (`%APPDATA%\Microsoft\Windows\Network Shortcuts`, `target.lnk` alebo `.lnk` → cesta UNC). `Finder.Shell.NetworkLocations`; existencia sa neoveruje (nedostupný server nezdrží panel), duplicita s namapovanou jednotkou sa vynechá, FTP/http sa vynechajú. Zmena priečinka sa prejaví pri aktivovaní okna (podpis v `DriveSignature`). V Tento počítač sú v skupine „Sieťové umiestnenia" (`DriveGroup.NetworkLocation`, bez voľného miesta). Screenshot 80.
- Screenshot `79-network-location` vytvorí skutočné umiestnenie na `\\localhost\C$`.
- Kôš a pod ním Štítky sú vždy naspodku ľavého panela (nepresúvajú sa; Kôš má vlastný panel). Sekcia Sieť: najprv umiestnenia a zdieľané priečinky bez písmena, potom jednotky s písmenom (predvolené; ťahanie poradie mení), „Počítače v sieti" vždy naspodku. Screenshot 81 (`--sidebar-end`).

### 8.40 Radenie len pre aktuálny priečinok (3. 12. 2026)
- Zmena radenia (Zoradiť ▾, hlavička Zoznamu) platí len pre priečinok aktívneho stĺpca (kde používateľ je) a zapamätá sa preň (`FolderSort`). Ostatné stĺpce cesty sa radia každý podľa svojho priečinka: `ColumnNavigator.ComparerFor(path)` (Core, test `Sort_choice_for_a_folder_applies_only_to_its_own_column`), vo WPF `ComparerFor`/`SortFor`/`GroupFor` v `MainWindow.Actions.cs`. Aj zoskupenie Auto (podľa dátumu) je per stĺpec. Menu Zoradiť ukazuje radenie aktívneho stĺpca (`SyncFolderSort` v `SetActiveColumn`).
- Predtým sa voľba ukladala pre koreň karty a platila pre všetky stĺpce. Staré uložené voľby ostanú platiť pre svoje priečinky.
- Screenshot `82-sort-per-folder` (`--sort-date-here`): posledný stĺpec podľa dátumu, nadradené podľa názvu.
- Možnosti zobrazenia (Ctrl+J) sa ukazovali len ako nadpis: panel bol vložený do ContextMenu a šablóna MenuItem má pevnú výšku 32 px. Teraz je to `Popup` so vzhľadom menu; pribudli voľby Zoradiť podľa a Zoskupiť podľa. Screenshot `83-view-options`.
- Zoskupiť podľa ▸ malo prázdnu poslednú položku (`GroupMode.Drive`, pevné zoskupenie diskov); v menu sa už neukazuje (`UserGroupModes`). Text Auto: „Automaticky (Dnes, Včera… pri radení podľa dátumu)".

### 8.41 Náhľad Office v pravom paneli, spúšťanie mimo UI vlákna (3. 12. 2026)
- Hlásené: pravý panel pri Word/Excel/PowerPoint ukazoval len ikonu alebo prázdny list (miniatúra Shellu z `IShellItemImageFactory`; Office ju často neuloží). Panel teraz pre dokumenty Office (`OfficeExtensions` v `MainWindow.Preview.cs`) po 300 ms pokoja výberu spustí preview handler Windows (`PreviewHandler`, rovnaký `PreviewHandlerHost` ako Quick Look), miniatúra ostáva ako zástupca, kým sa handler nenačíta alebo keď zlyhá. Súbory „iba online" nie. Natívne okno handlera sa neorezáva (airspace), preto sa skryje, keď je panel posunutý nadol.
- Neoverené v CI (nie je tam Office a handler kreslí do cudzieho okna); v screenshot režime sa handler v paneli nespúšťa.
- `error.log` od používateľa: chyby `IInitializeWithFile` z 30. 11. sú opravené v 8.23. Záznam `ShellExecuteEx … (5, 37031 ms)` je diagnostika náhrady cez Prieskumník; `ShellLaunch.OpenAsync` teraz spúšťa ShellExecuteEx na samostatnom vlákne STA, takže okno počas výzvy SmartScreen/UAC alebo kontroly antivírusom nezamrzne.
- Prerušovaný náhľad (hlásené: „občas to ide po oneskorení, občas nie"): každé obnovenie priečinka (sledovanie zmien, OneDrive, zámok `~$` od Wordu) volalo `UpdatePreview` a Quick Look porovnával položky ako inštancie, takže pomalý náhľad Office sa spúšťal stále odznova. Teraz `FileSystemItem.SameFile` (cesta, dátum, veľkosť, stav cloudu; test `FileSystemItemTests`) a náhľad sa pri tom istom súbore nereštartuje. Pri otvorenom Quick Look panel náhľad Office nespúšťa (dva náhľady toho istého dokumentu naraz Office nevykreslí). Po `DoPreview` sa ešte raz volá `SetRect`.
- Obrázky „iba online" (OneDrive) ukazujú len ikonu zámerne (pravidlo nesťahovať kvôli náhľadu); používateľovi navrhnuté, aby Quick Look (medzerník) súbor stiahol.
- Zmazanie rozbaleného priečinka hlásilo „budete potrebovať povolenie správcu" (Prieskumník/IFileOperation dostal ERROR_ACCESS_DENIED). Pravdepodobná príčina: FileSystemWatcher stĺpcov drží otvorený rozbalený priečinok a jeho podpriečinok a Windows nedovolí presunúť (Kôš = presun) priečinok so sledovaným podpriečinkom. `RunShellAsync` a premenovanie teraz pred operáciou uvoľnia sledovanie a náhľad Office vo všetkých oknách (`ReleaseFileHandles`), potom ho obnovia. Test `Extracted_folder_can_be_moved_away_while_watched_and_after_watchers_are_released` na Windows v CI overuje predpoklad (sledovaný podpriečinok presun zablokuje) aj to, že po uvoľnení presun prejde.
- Rozhodnutie používateľa (3. 12.): ani Quick Look nesťahuje súbory „iba online". Panel aj Quick Look namiesto toho napíšu „Iba online v OneDrive. Náhľad sa zobrazí po stiahnutí (Otvoriť)." (`PreviewCloudHint`). Overenie v CI nejde (chýbajú cloud atribúty).
- CI (Windows) potvrdilo predpoklad: sledovaný podpriečinok zablokuje presun rozbaleného priečinka (test prešiel aj s `Assert.NotNull(whileWatched)`).

### 8.42 Štýly vzhľadu: Fluent Mica, Finder hybrid, Kompaktný (20. 12. 2026, krok 1)
- Používateľ schválil tri smery z mockupov (plátno „Finder pre Windows – návrhy modernizácie vzhľadu" na claude.ai) a chce ich ako voľbu k existujúcej aplikácii. Krok 1 = farby a rozmery; rozloženie okna sa nemení.
- Nastavenia › **Vzhľad**: Klasický (doterajší) / Fluent Mica / Finder hybrid / Kompaktný (`AppSettings.AppearanceStyle`, príkazový riadok `--style`). Kombinuje sa so svetlou aj tmavou témou a prepína sa za behu vo všetkých oknách.
- Rozmery (výška riadkov, zaoblenia, plávajúci panel, karta obsahu, akcentová čiarka) sú v `Finder.Core/Appearance/AppearanceStyles.cs` s testami; `App.ApplyMetrics` ich zapíše do zdrojov `FinderRowHeight`, `FinderListRowHeight`, `FinderSidebarRowHeight`, `FinderControlRadius`, `FinderRowRadius`, `FinderFieldRadius`, `FinderSidebarMargin`… (DynamicResource v `App.xaml` a `MainWindow.xaml`).
- Farby: `Themes/Styles/<Štýl>.Light.xaml` a `.Dark.xaml` sa zlúčia ako posledný slovník nad témou. Ak štýl definuje `FinderSidebarPanelBrush` / `FinderSidebarSelectionBrush` / `FinderSidebarIconBrush` / `FinderTabBarBrush`, má prednosť pred voľbami panela a kariet.
- Nové kľúče v témach: `FinderRowSelectionBrush` (vybraný riadok/dlaždica; predtým `FinderSelectionActiveBrush`, ten ostáva pre prepínače) a `FinderSelectionActiveTextBrush` (biely text na plnom akcente vo Finder hybride).
- Screenshoty `84`–`91` v `tools/screenshots.ps1`.
- Krok 2 (zatiaľ nie): skutočný Mica (DWM backdrop, Windows 11), karty pod lištou a názov priečinka namiesto adresy (hybrid), hlavičky stĺpcov, počty/veľkosti v riadkoch a pole „Ctrl K" (kompaktný).

### 8.43 Záchranná verzia a nový rad 1.0.x (20. 12. 2026)
- Rozhodnutie používateľa: doterajšia verzia = **záchranná verzia** (rad `0.9.x`, posledný stav pred štýlmi vzhľadu: commit `4209deb` na `feature/localization`). Nová verzia so štýlmi vzhľadu sa čísluje **`1.0.<číslo behu CI>`** (`build.yml`, `installer.ps1`, `FinderForWindows.iss`).
- Značku `v0.9-zachranna` sa z prostredia Claude nepodarilo vytvoriť (GitHub tu povoľuje len push do pracovnej vetvy); vytvoriť ju treba na GitHube (Releases › Draft a new release, cieľ `4209deb` / `feature/localization`).

### 8.44 Štýly vzhľadu, krok 2: rozloženie (20. 12. 2026)
- **Kompaktný:** nad každým stĺpcom hlavička s názvom priečinka (`ColumnVM.Title`), v riadku veľkosť súboru (`Formats.RowSize`, priečinky nič). Zapína sa zdrojmi `FinderColumnHeaderVisibility` a `FinderRowDetailsVisibility`.
- **Finder hybrid:** horná lišta je prvý riadok okna, karty pod ňou, tlačidlá okna sa presunú do lišty (`MainWindow.StyleLayout.cs`, `ApplyStyleLayout`). Lišta je v pásme titulku, preto má `WindowChrome.IsHitTestVisibleInChrome` (dedí sa); prázdne miesto lišty posúva okno.
- **Fluent:** skutočné pozadie Mica (`DWMWA_SYSTEMBACKDROP_TYPE` = Mica, `GlassFrameThickness` -1, priehľadný `CompositionTarget`) pod lištami, ľavým panelom, kartami a cestnou lištou. Len Windows 11 22H2+ a nie pri screenshote; inak ostáva tónovaná farba. **Neoverené v CI** (runner je Windows Server, build pod 22621) – overiť u používateľa (aj v Parallels).
- Nespravené z návrhu C: pole „Hľadať, prejsť, príkaz… (Ctrl K)" (paleta príkazov je samostatná väčšia úloha).
- Oprava (hlásené z 1.0.251): pri Mica boli tlačidlá okna zdvojené (systémové pod vlastnými, lebo sklo cez celé okno). V režime Mica sa odoberá `WS_SYSMENU` (rovnako ako knižnica Wpf.UI); dôsledok: v tomto režime nie je systémové menu Alt+Medzerník.

### 8.44 Automatické aktualizácie z GitHubu (21. 12. 2026)
Podľa návodu `docs/aktualizacie-github.md` (varianta **A**: repozitár je verejný, vydania v tom istom repozitári, stačí `GITHUB_TOKEN`; Windows – Inno Setup, časť 4.2).
- **CI** (`build.yml`): pri každom pushi do `main` (zlúčenie PR) alebo ručne (Run workflow → `release`) sa zostaví exe + inštalátor a zverejní sa Release s pevnou značkou **`latest-build`** (predchádzajúci sa zmaže): `FinderForWindows-Setup-1.0.<beh>.exe`, `FinderForWindows.exe` (prenosný) a `latest.json` (`version`, `file`, `sha256`, `size`). Zverejní sa len ak prešlo zostavenie aj testy. Pri pushi do iných vetiev sa exe naďalej nezostavuje.
- **Adresa aktualizácií** sa do programu dostane len zo CI: `-p:UpdateFeed=https://github.com/<repozitár>/releases/download/latest-build` → `AssemblyMetadata("UpdateFeed")`. Lokálne zostavenie (`build.cmd`) ju nemá a nič nekontroluje.
- **Jadro** `Finder.Core/Updates`: `UpdateVersion` (porovnanie po číslach), `UpdateManifest` (latest.json; názov súboru len holý `.exe`, hash 64 hex), `UpdateClient` (stiahnutie do `%LOCALAPPDATA%\FinderForWindows\Updates`, overenie SHA-256, staré inštalátory sa zmažú, už stiahnutý sa nesťahuje znova), `UpdateInstaller` (parametre tichej inštalácie, rozpoznanie inštalácie podľa `unins000.exe`). Testy `UpdateTests`.
- **Aplikácia** `Updater.cs`: prvá kontrola 60 s po štarte, potom každé 4 h (vypína sa v Nastaveniach: „Automaticky kontrolovať a sťahovať aktualizácie"). Nová verzia sa stiahne na pozadí, v hornej lište sa ukáže modré **Aktualizovať**. Klik: uloží okná a karty, spustí `Setup /SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /UPDATE=1` a Finder sa zavrie; inštalátor ho po skončení spustí znova (relácia sa obnoví). O aplikácii: stav + „Skontrolovať aktualizácie" / „Nainštalovať a reštartovať". Prenosný exe (bez inštalátora) dostane len „Stiahnuť aktualizáciu" → stránka vydania. Chyby len do `error.log`.
- **Inštalátor**: `CloseApplications=force`; pri `/UPDATE=1` sa nespúšťa `--explorer-on/off` (inak by aktualizácia prepísala voľbu z Nastavení stavom z prvej inštalácie) a Finder sa po tichej inštalácii spustí sám.
- Screenshoty `92`–`94` (`--update-demo <verzia>`: ukážka pripravenej aktualizácie, nič sa nesťahuje).
- **Neoverené:** skutočná tichá inštalácia N → N+1 u používateľa (CI to nevie). Postup: nainštalovať verziu z Release `latest-build`, zlúčiť ďalšiu zmenu do `main` (alebo Run workflow → release), Finder do 60 s ukáže Aktualizovať (alebo O aplikácii → Skontrolovať aktualizácie). Verzie zostavené pred touto zmenou aktualizácie nemajú – treba ich raz nainštalovať ručne.
- Bez podpisu kódu: prvá inštalácia stiahnutá prehliadačom ukáže SmartScreen „Spustiť aj tak"; inštalátor stiahnutý Findrom nemá značku z internetu, tichá aktualizácia sa nepýta.

### 8.45 Linux (WSL) v ľavom paneli (29. 12. 2026)
- Položka **Linux** (tučniak) pod sekciou Sieť a nad Košom, ako v Prieskumníkovi. Je v pevnej spodnej časti panela, takže ostane nad Košom aj po presunutí sekcií. Ukáže sa len pri nainštalovanej distribúcii; po inštalácii / odstránení distribúcie sa panel prestaví pri aktivovaní okna.
- Miesto `VirtualPlaces.Linux` = `\\wsl.localhost` (aj starší zápis `\\wsl$` a CLSID Prieskumníka). Obsahom sú distribúcie z registra `HKCU\…\Lxss` (`Finder.Shell/WslDistros.cs`); cesta sa ukazuje ako Linux › Ubuntu › home. „Hore" z distribúcie vedie na Linux.
- **Distribúcia sa nespúšťa zbytočne**: už `Directory.Exists` na `\\wsl.localhost\…` ju spustí, preto ľavý panel, ponuka ikony na paneli úloh a ponuka pri dialógoch používajú `MainWindow.FolderExists` (cesty WSL neoveruje). Spustí ju až otvorenie používateľom.
- Oprava: Obľúbené alebo naposledy použitý cieľ, ktorý je koreňom zdieľaného priečinka (`\\Mac\Home`), sa bral ako disk s písmenom (výnimka v `FavoriteLook`).
- Screenshoty `95`–`97` (v CI sú distribúcie len zapísané v registri, WSL tam nie je). **Neoverené:** otvorenie skutočnej distribúcie, kopírovanie a mazanie v nej (treba počítač s WSL). Zmeny súborov vnútri Linuxu sa nemusia ukázať samy (sledovanie zmien cez WSL nemusí fungovať), vtedy F5.

### 8.46 Zásobník súborov, Opakovať, znovu otvoriť zavretú kartu (30. 12. 2026)
- **Zásobník** (`Finder.Core/Operations/FileShelf.cs`, `MainWindow.Shelf.cs`): polička naspodku ľavého panela. **Rozhodnutie používateľa (30. 12.): v základe skrytá**, otvorí a zavrie ju len tlačidlo Zásobník v druhom riadku lišty (počet je pri ikonke). Sama sa neotvára ani pri ťahaní, ani po pridaní (pridanie potvrdí dolná lišta). Pridať: pretiahnuť do otvorenej, pravý klik › „Pridať do zásobníka", `Ctrl+Shift+A`. **Presunúť sem** / **Kopírovať sem** prenesie všetko do vybraného (inak zobrazeného) priečinka; ponuka ▾: Zabaliť sem do ZIP, Kopírovať do schránky, Vyprázdniť. Po presune, kópii aj zabalení sa vyprázdni a zavrie; zrušená kópia ho nechá, ako bol. Položka sa dá vytiahnuť aj jednotlivo.
- Zásobník drží len cesty (`settings.json`, prežije reštart, spoločný pre všetky okná). Premenovanie alebo presun vo Findri cestu upraví, zmazanie položku odoberie.
- Rovnaké názvy z rôznych priečinkov dostanú číslo („foto (2).jpg"), aj pri ťahaní z výsledkov hľadania; pri súbore, ktorý už v cieli bol, sa pýta Windows.
- ZIP z viacerých priečinkov robí `ZipCreator` (ZIP Windowsu vie len položky z jedného priečinka).
- **Opakovať** `Ctrl+Y` alebo `Ctrl+Shift+Z` (predtým aj `Ctrl+Shift+Z` robilo Späť); „Opakovať: …" je aj v menu prázdneho miesta. Nová operácia zoznam Opakovať zahodí. Opakuje sa len to, čo sa podľa disku naozaj vrátilo. Kópia na sieťovom disku nemá Kôš, preto sa po Späť zopakovať nedá.
- **Ctrl+Shift+T** otvorí naposledy zavretú kartu na jej mieste, prípadne celé zavreté okno (posledných 20, len do zavretia Findra); je aj v menu karty a pruhu kariet.
- Screenshoty `120`–`127`; `125`–`127` skúšajú presun, Späť, Opakovať a karty skutočnými klávesmi (výsledok v logu CI, riadky `keys:`).
- **Neoverené v CI:** ťahanie myšou do zásobníka a z neho (aj z Prieskumníka).

### 8.47 Archívy 7z, RAR, TAR a rýchle akcie s obrázkami (30. 12. 2026)
- **Archívy:** 7z, RAR (4 aj 5, viacdielne `.part1.rar`), TAR, TAR.GZ/BZ2/XZ/ZST (aj `.tgz`, `.tbz2`, `.txz`, `.tzst`) sa správajú ako ZIP: dvojklik rozbalí vedľa archívu, ponuka má „Rozbaliť sem" a „Prezrieť obsah bez rozbalenia", súbor vnútri sa otvorí z dočasnej kópie. Ak má prípona priradený iný program (7-Zip, WinRAR), dvojklik otvorí ten (`ShellInfo.ArchiveOpensInExplorer`).
- `ArchiveFormats` (prípony), `ArchiveReader` (jednotné čítanie: ZIP a TAR číta .NET, ostatné SharpCompress 0.50.12, MIT; výpis sa pamätá, lebo `.tar.gz` treba prečítať celý), `ArchivePacker` (7z, TAR.GZ, TAR). Triedy `ZipExtractor` a `ZipFolderProvider` si nechali názov, ale platia pre všetky archívy.
- Heslo: ZIP (ZipCrypto aj AES), 7z a RAR sa naň spýtajú (`PasswordDialog`). ZipCrypto overuje heslo jedným bajtom, preto sa kontroluje aj CRC obsahu. Archív so zašifrovaným zoznamom súborov sa dá len rozbaliť, nie prezerať.
- Odkazy (Linux, Mac) vnútri archívu sa nahradia kópiou súboru; vedúce mimo archívu alebo na priečinok sa vynechajú a používateľ dostane počet. Znaky nepovolené vo Windows sa menia na „_".
- „Komprimovať inak ▸" 7z, TAR.GZ, TAR; „Komprimovať do ZIP" ostáva cez Windows. RAR sa vytvárať nedá (licencia). Zápis 7z je čisto v C#, merané 1,7 MB/s, preto má okno s postupom a Zrušiť (`ProgressDialog`, ukáže sa po 0,7 s). LZMA2 zapisovač v knižnici komprimuje zle, používa sa LZMA.
- **Rýchle akcie ▸** (pravý klik na obrázky, aj viac naraz): Otočiť doľava/doprava, Previesť na JPG/PNG, Zmenšiť kópiu (2048/1280/640 px), Vytvoriť PDF (z viacerých obrázkov jedno, strana A4, poradie ako v okne). `Finder.Shell/ImageActions` (kodeky Windows cez WinRT; WebP ak je kodek), `Finder.Core/Images` (EXIF orientácia, zápis PDF).
- Otočenie JPG mení len údaj EXIF, obraz sa neprekóduje. Náhľad a miniatúry Findra dovtedy EXIF orientáciu ignorovali (fotky z mobilu ležali na boku); opravené v `PreviewLoader.Oriented`. Ctrl+Z vráti otočenie aj nové súbory.
- Panel náhľadu má pri obrázkoch tlačidlo „Rýchle akcie ▾" (schválené v návrhu lišty). Tlačidlá Akcie a Archív v druhom riadku lišty (`MainWindow.MoreBar.cs`) používajú `QuickActionItems(items)` a `ArchiveItems(items)`.
- Testy: `ArchiveTests` (skutočné archívy v `tests/Finder.Core.Tests/Archives`), `ImageTests`; akcie s kodekmi Windows overuje `--image-test` v CI (`101-image-test.images.txt`). Screenshoty `98`–`103`. **Neoverené:** veľmi veľké archívy.
- **HEIC, HEIF, AVIF:** `Finder.Core/Images/HeifImage` cez priloženú `heif.dll` (libheif 1.23.5, LGPL, z balíka PhotoSauce.NativeCodecs.Libheif), takže netreba platené rozšírenie HEVC. Náhľad, Quick Look, ikonky (vložená miniatúra), prevod, zmenšenie, PDF. Otočenie zo súboru, farby Display P3 → sRGB, EXIF (dátum, GPS) sa prenesie do JPG. Overené na skutočných fotkách z iPhonu 12 Mpx (asi 0,7 s na Linuxe). Otočiť HEIC na mieste sa nedá. Knižnicu treba aktualizovať (číta cudzie súbory). Screenshoty `104`, `105`.

### 8.48 Dva panely vedľa seba (30. 12. 2026)
- **Ctrl+Shift+S**, pravý klik na prázdne miesto alebo na aktívnu kartu › „Dva panely" / „Jeden panel". Ikonka je v skupine zobrazení za čiarou: jedna, ukazuje režim, do ktorého sa klikom prepne.
- Karta má `Left` a nepovinný `Right` (`PaneState`: vlastný `ColumnNavigator`, aktívny stĺpec, šírky). `_nav` a `_vms` vždy ukazujú na **aktívny** panel, preto ľavý panel, Späť, cestná lišta, skratky aj ponuky fungujú bez zmeny. Všetko je v `MainWindow.DualPane.cs`.
- Panel sa prepne kliknutím kamkoľvek do neho, klávesom Tab alebo fokusom. Aktívny má hore modrý pásik a farebný výber, druhý sivý výber.
- Pod aktívnym panelom „Kopírovať vpravo / vľavo" a „Presunúť vpravo / vľavo" (`TransferToOtherPaneAsync` → `CopyIntoAsync` / `MoveIntoAsync`, takže funguje Ctrl+Z). Pravidlá v `Finder.Core/Operations/PaneTransfer.cs` s testami; pri hebrejčine a arabčine sa smer otočí.
- Pri dvoch paneloch: náhľad je skrytý (Quick Look medzerníkom funguje), každý panel má vlastné zobrazenie (8.61), adresu ukazuje hlavička panela. Hľadanie zaberie celú plochu. Po vypnutí ostane panel, v ktorom sa pracovalo; druhý sa pamätá, kým je karta otvorená.
- Obnovenie po reštarte: `TabSession.Second`, `SecondRoot`, `SecondActive`. Druhý panel prejde aj s kartou do iného okna.
- Screenshoty `100`–`106` (`--dual <priečinok>`, `--dual-select <cesta>`). `105` je skutočný test: Tab, klik myšou do druhého panela, kopírovanie a presun; výsledok súborov je v logu CI. `--send-keys` vie navyše `row:<názov>`, `pane:copy`, `pane:move`.

### 8.49 Druhý riadok lišty (30. 12. 2026, schválené používateľom)
- Dvojitá šípka úplne vpravo alebo **Ctrl+Shift+E** ukáže pod lištou riadok ikoniek s popismi. V základe je skrytý; stav si Finder pamätá (`AppSettings.MoreToolbar`). „Štítky" sa z hornej lišty presunuli sem.
- Tlačidlá sú v `MainWindow.MoreBar.cs`, `CreateMoreTools`: nová funkcia = jeden riadok. Schválené poradie: Štítky, Plochy | Zásobník, Akcie, Archív, Premenovať | Filter, Miesto, Duplikáty, Porovnať | Server. **Pridávať len hotové funkcie**, zatiaľ sú tam Štítky, Plochy, Zásobník (s počtom), Akcie, Archív, Premenovať, Filter, Miesto, Duplikáty, Porovnať a Server.
- Pravidlo používateľa: nové ikonky najprv ukázať na návrhu, základná lišta ostáva malá. Screenshoty `107`–`110` (`--more`).

### 8.50 Filter v priečinku (30. 12. 2026)
- **Ctrl+Shift+F**, tlačidlo Filter v druhom riadku lišty alebo pravý klik na prázdne miesto: nad obsahom je riadok, v ktorom sa píše časť názvu. Viac slov = musia sedieť všetky, `*.pdf` = maska, diakritika a veľkosť písmen sa nerozlišujú. Enter alebo šípka dole prejde do zoznamu, Esc filter zruší.
- Core: `NameFilter`, `ColumnNavigator.SetFilter/FilterPath/FilterText`, `Column.AllItems`. Filter patrí jednému priečinku, prežije obnovenie, zruší sa pri odchode. Položka skrytá filtrom prestane byť vybraná, aby sa nedala omylom zmazať. UI je v `MainWindow.Filter.cs`, každý panel má vlastný riadok.
- Screenshoty `112`–`115` (`--filter text`).

### 8.51 Čo zaberá miesto (31. 12. 2026)
- Tlačidlo **Miesto** v druhom riadku lišty alebo pravý klik na prázdne miesto: okno s obsahom vybraného (inak otvoreného) priečinka alebo disku od najväčšieho, s pásikom a podielom. Dvojklik, Enter alebo → vojde dovnútra, Backspace alebo ← späť. Záložka „Najväčšie súbory" ukáže 200 najväčších v celom strome. Okno nič nemaže, „Zobraziť v priečinku" ukáže položku vo Findri.
- `Finder.Core/Storage/DiskUsage` prejde strom raz na pozadí (dá sa zrušiť), číta len výpisy. Junction a symlink sa neprechádzajú, súbory len online z OneDrive majú 0, neprístupné priečinky sa spočítajú do poznámky. V priečinku sa pamätá 100 najväčších súborov, ostatné sú „Ostatné menšie súbory".
- Obmedzenie: ráta sa veľkosť súboru, nie obsadené bloky; hardlinky (WinSxS) sa rátajú viackrát. Screenshoty `117`–`119` (`--usage folders|files`).

### 8.52 Servery SFTP, FTPS a FTP (30. 12. 2026)
- **Pripojenie:** Ctrl+K, pravý klik na Sieť / Počítače v sieti / Tento počítač → „Pripojiť sa k serveru…", alebo adresa `sftp://meno@server/priečinok` do adresného riadka. Do poľa Server sa dá vložiť celá adresa. SFTP vie heslo aj súkromný kľúč (OpenSSH, PEM, PPK), FTP aj anonymne. Tlačidlo Server je v druhom riadku lišty (Ctrl+Shift+E).
- **Cesty:** vnútri `sftp:\meno@server\priečinok` (jedno `\`, aby cestu nepokazil `Path.GetDirectoryName`), používateľ vidí `sftp://…` (`RemotePath.Display`). Rozlišuje sa cez `RemotePath.IsRemote`.
- **Jadro** `Finder.Core/Remote`: `RemoteConnections` (najviac 3 pripojenia na server, heslo a totožnosť servera), `RemoteFolderProvider` (stĺpce, zoznam, hľadanie), `FileTransfer` (kopírovanie, presun, premenovanie, mazanie), `LocalFileStore`. **Klienti** `Finder.Remote`: SSH.NET, FluentFTP (obe MIT, `THIRD-PARTY-NOTICES.md`).
- **Bezpečnosť:** heslo len v Správcovi poverení Windowsu a len na želanie. Kľúč servera SSH a neoverený certifikát TLS potvrdí používateľ ešte pred odoslaním hesla; pri zmene odtlačku je varovanie. Nahrávaný súbor má dočasný názov a pôvodný nahradí až celý. Stiahnuté súbory z internetu majú Mark of the Web, názvy zo servera sa očistia (`RemotePath.LocalName`).
- **Práca so súbormi:** kopírovať, vystrihnúť, prilepiť, ťahať medzi oknami Findra, kopírovať a presúvať medzi dvoma panelmi, Kopírovať do / Presunúť do (aj uložené servery), premenovať, duplikovať, nový priečinok, zmazať. Okno priebehu so Zrušiť sa ukáže po 0,6 s. Otvorený súbor je dočasná kópia; po uložení Finder ponúkne nahratie zmien (`RemoteFiles.cs`).
- **Obmedzenia:** mazanie na serveri je natrvalo a zmeny na serveri sa nedajú vrátiť cez Ctrl+Z. Ťahať zo servera priamo do Prieskumníka alebo iného programu sa nedá. Náhľad a Quick Look zo servera nič nesťahujú (ikona a údaje). Po skončení Findra sa už otvorené súbory na server neponúknu. Karty so serverom sa po reštarte neobnovia. Zmeny od iných ľudí sa ukážu po F5. FTPS servery, ktoré vyžadujú obnovenie relácie TLS pre dátové spojenie, môžu prenos odmietnuť (.NET to nevie riadiť). SSH agent (Pageant) nie je podporený.
- **Overenie v CI:** `tools/remote-test-server.py` (SFTP 42022, FTP 42023, FTPS 42024), testy `RemoteServerTests`, screenshoty `140`–`150` (`150`: kopírovanie a presun medzi serverom a počítačom v dvoch paneloch). **Neoverené:** skutočné servery používateľa, úprava súboru vo Worde a nahratie späť, otázky na heslo a odtlačok (v CI sa preskakujú).

### 8.53 Duplikáty a Porovnať priečinky (31. 12. 2026)
- **Duplikáty** (druhý riadok lišty): súbory s rovnakým obsahom vo vybranom alebo otvorenom priečinku. `Finder.Core/Storage/DuplicateFinder`: veľkosť → prvých 64 kB → SHA-256 celého súboru. Vynechá prázdne, skryté a systémové súbory, odkazy, priečinky programov a súbory len online (nič sa nesťahuje).
- Nič nie je vopred vybrané. Posledný nevybraný súbor skupiny sa vybrať nedá a `SafeToDelete` to pred zmazaním overí ešte raz na disku (originál existuje a nezmenil sa). Maže `DeleteAsync` hlavného okna do Koša, funguje Ctrl+Z.
- **Porovnať**: dva vybrané priečinky, inak priečinky v dvoch paneloch, inak sa druhý vyberie v dialógu. `FolderCompare`: rovnaká veľkosť a čas (± 2 s) = rovnaké; pri inom čase a rovnakej veľkosti rozhodne obsah. Chýbajúci priečinok je jeden riadok. Neprístupný priečinok sa vynechá na oboch stranách.
- Kopíruje sa len zaškrtnuté v otvorenej záložke, `CopyAcrossAsync` = jedna operácia Windows a jedno Späť (vráti nové položky, nie prepísané súbory). Novší súbor sa starším neprepíše, nič sa nemaže.
- Spoločné: `ToolWindow`, `CheckRow`, štýl `ToolRow`, `FolderWalk`. Obmedzenie: hardlinky sa ukážu ako duplikáty, hoci miesto nezaberajú. Screenshoty `129`–`136`; `132` a `136` naozaj mažú a kopírujú, výsledok je v logu CI.

### 8.54 Licencia, nezávislosť a licencie knižníc (31. 12. 2026)
- **Licencia programu je MIT** (`LICENSE`, držiteľ práv viaimagia.com). Použité knižnice to dovoľujú: všetky sú MIT alebo BSD, len libheif a libde265 (HEIC) sú LGPL 3. Tie ostávajú nezmenené v `heif.dll`; výmenu za inú verziu umožňuje verejný zdrojový kód a `build.cmd`.
- **O aplikácii:** nezávislý open source, bez záruky, bez prepojenia s Apple a Microsoftom, ochranné známky, zmienka o LGPL knižniciach, odkazy Licencie a Zdrojový kód. `LicensesDialog` ukazuje celé texty vložené v .exe, takže ich má aj prenosný súbor.
- **Nová knižnica = doplniť `THIRD-PARTY-NOTICES.md`** (jediné miesto; bývalé `docs/licencie-kniznic.md` je v ňom). Licencie GPL a nekomerčné sem nepatria.

### 8.55 Plochy (31. 12. 2026)
- Tlačidlo **Plochy** v druhom riadku lišty: uložené skupiny kariet (aj s dvoma panelmi a zobrazením). Klik vymení karty okna, pôvodné vráti Ctrl+Shift+T ako okno. Ďalej uložiť, otvoriť v novom okne, premenovať, odstrániť. Uloženie s rovnakým názvom plochu nahradí.
- `Finder.Core/Tabs/Workspaces` s testami, `AppSettings.Workspaces`, UI `MainWindow.Workspaces.cs`. Zmeny kariet sa do plochy neukladajú samy. Screenshoty `137`–`139` (`--workspaces`, `--send-keys workspace:Názov`).

### 8.56 Paleta príkazov, premenovanie, kontrolný súčet (31. 12. 2026)
- **Ctrl+Shift+P**: paleta príkazov (`CommandPalette`, zoznam v `MainWindow.Palette.cs`, hľadanie `Finder.Core/Search/CommandSearch`). Ponúka len to, čo sa práve dá použiť; tlačidlá druhého riadka a plochy sa pridajú samy.
- **Premenovať viac položiek**: regulárny výraz ($1, $2…, časový limit 200 ms) a režim Dátum (odfotenia cez `ShellProperties.PhotoDateAsync`, inak zmeny). Nastavenie sa pamätá, kým Finder beží; pomenované predvoľby nie sú.
- **Informácie › Kontrolný súčet (SHA-256)**: počíta sa až po kliknutí, dá sa porovnať so súčtom od výrobcu (`Finder.Core/Storage/FileChecksum`).
- Screenshoty `151`–`156` (`--remote-dialog palette|rename-regex|rename-date|checksum`); `153` je skutočná klávesnica.

### 8.57 Farba a symbol priečinka (31. 12. 2026)
- Pravý klik na priečinok (aj viac naraz) › „Farba a symbol ▸": 8 farieb a 24 symbolov. `Finder.Core/Appearance/FolderStyles`, uložené v nastaveniach (do priečinka sa nič nezapisuje, Prieskumník ich nevidí); pri premenovaní a presune vo Findri idú s ním.
- Kreslí `FolderShape`, symbol jedným tmavším odtieňom (WPF farebné emoji nevie). Karty a cestná lišta majú pôvodnú farbu. Screenshoty `157`–`159` (`--folder-styles`).

### 8.58 Hľadanie cez Everything (31. 12. 2026)
- Ak používateľ má spustený program Everything (1.4.1+ alebo 1.5), hľadanie podľa názvu sa opýta jeho (`Finder.Shell/EverythingSearch`, správa WM_COPYDATA QUERY2; formát a pravidlá v `Finder.Core/Search/EverythingProtocol` s testami). V stave je „· Everything". Vypína sa v Nastaveniach.
- Výsledky sa zjednotia s bežným hľadaním: bez diakritiky, nič zo skrytých priečinkov (AppData), bližšie skôr. Keď nebeží, neodpovie do 4 s, priečinok nemá v indexe alebo je zhôd nad 100 000, hľadá sa bežne. Obsah súborov ide ďalej cez index Windows.
- Finder Everything neinštaluje ani nespúšťa. V CI sa inštaluje len pre screenshoty `170`–`172`.

### 8.59 WebDAV (31. 12. 2026)
- Ctrl+K má aj **WebDAV** (HTTPS = `davs://`, HTTP = `dav://` s upozornením). Funguje v ňom všetko ako pri SFTP (8.52), lebo je to len ďalší `IRemoteClient` (`Finder.Remote/WebDavRemoteClient` nad HttpClient, odpovede číta `Finder.Core/Remote/WebDavXml`). Do poľa Server sa dá vložiť adresa `https://…` z Nextcloudu.
- Priečinok WebDAV sa pri pripojení nájde sám (`/`, `/remote.php/dav/files/meno`, `/remote.php/webdav`, `/webdav`, `/dav`), inak ho treba napísať.
- Bezpečnosť: presmerovania sa nenasledujú (heslo nejde na iný server), vlastný certifikát sa potvrdzuje odtlačkom, `DELETE` na priečinok len keď je prázdny (server by ho zmazal aj s obsahom).
- Obmedzenie: pôvodný dátum zmeny po nahratí zachová len Nextcloud a ownCloud (zo zdrojov, na skutočnom Nextcloude neskúšané); iné servery dajú čas nahratia.
- Overenie: skúšobný server `wsgidav` (porty +3 a +4), testy `WebDavTests` a `RemoteServerTests.WebDav(s)`, screenshoty `173`, `174`.

### 8.60 Posledný stĺpec siaha po náhľad (31. 12. 2026)
- Hlásené: „pribudol jeden prázdny stĺpec“. Stĺpec navyše v modeli nebol; bolo to voľné miesto medzi posledným stĺpcom a náhľadom, ktoré pri širšom okne vyzeralo ako prázdny stĺpec.
- Posledný stĺpec ho teraz vyplní (`Finder.Core/Navigation/ColumnLayout` + testy, `ColumnVM.Fill`, `FillColumns`), aj v dvoch paneloch. Nastavené šírky sa nemenia: keď pribudne ďalší stĺpec, platí pôvodná. Roztiahnutý stĺpec sa dá ťahaním len rozšíriť.

### 8.61 Vlastné zobrazenie v každom z dvoch panelov (31. 12. 2026)
- Tlačidlá Ikony / Zoznam / Stĺpce / Galéria platia pre aktívny panel, druhý si nechá svoje. Pri zapnutí dvoch panelov ľavý ostane, ako bol, a pravý prevezme jeho zobrazenie; po vypnutí ostane zobrazenie panela, v ktorom sa pracovalo.
- `PaneViews.xaml` = Zoznam, Ikony a Galéria jedného panela, okno má dve. Stav je v `PaneState` (`View`, `ViewColumn`, `ResetViewColumn`); veľkosť ikon a písma (Ctrl+J) sa nastavuje pre každý panel podľa jeho priečinka. V polovičnom paneli sa stĺpce Zoznamu zúžia, kým ich používateľ nezmení ručne.
- Kopírovať / Presunúť do druhého panela a hlavička panela berú **zobrazený** priečinok (`ShownPath`), nie vybraný podpriečinok.
- Pamätá sa po reštarte, v Plochách aj pri znovuotvorení karty (`TabSession.SecondView`).
- Prázdny priečinok má text aj v Zozname, Ikonách a Galérii. Screenshoty `175`–`179` (`--dual-view list|icons|columns|gallery`); `178` je skutočná myš a klávesnica (`view:<zobrazenie>`), výsledok súborov je v logu CI.
