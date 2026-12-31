# Finder pre Windows – pokyny pre Claude Code

Natívny správca súborov pre Windows 11, ktorý má nahradiť Prieskumníka. **Správanie ako macOS Finder** (stĺpcové zobrazenie, Quick Look, štítky, klikateľná cestná lišta), **vzhľad Windows 11** (Fluent, Mica, Segoe UI Variable). Používateľ nemá čas testovať každé zostavenie, preto sa overuje cez **CI na GitHube so screenshotmi** (pozri nižšie). Komunikácia s používateľom po slovensky.

## Začni takto (v tomto poradí)
1. Pozri dizajn: `design/png/*.png`, potom `design/README.md` (rozloženie, **správanie stĺpcov**) a `design/tokens.json`.
2. Prečítaj `docs/handoff.md` (zadanie, technologický návrh, plán, otvorené otázky).
3. Ak ešte nie je repozitár na GitHube: `github-init.cmd`. CI je v `.github/workflows/build.yml`.
4. Zostav a spusti: `build.cmd` (zostaví aplikáciu a spustí testy), `run.cmd` (spustí). Existujú aj `.ps1` verzie. Inštalátor: `installer.cmd` (Inno Setup 6, `installer/FinderForWindows.iss`).
5. Vygeneruj screenshoty aplikácie: `tools\screenshots.cmd` (lokálne) alebo stiahni artifact `screenshots` z CI. Porovnaj s `design/png/`.

## Stav (28. 11. 2026)
**Aktualizácia:** stĺpce a náhľad sú opravené, pozri `docs/handoff.md` časť 8. Hypotézy nižšie sú historické. Screenshoty z CI sú vo vetve `screenshots/<vetva>`.

Kód vznikol **bez možnosti ho zostaviť** (prostredie bez .NET SDK a Windows). Jediné overené: po jednej oprave (`using System.IO`) sa WPF prototyp zostavil a okno sa spustilo. Testy jadra neboli spustené v tomto prostredí.

**Hlásené používateľom (po spustení prototypu): „nefunguje korektne stĺpcovanie a náhľady nič".** Presný príznak nie je známy. Prvá úloha je problém reproducovať a opraviť, nie hádať.

Moje hypotézy (nepotvrdené):
1. **Zlý koreň stĺpcov.** `ColumnNavigator.OpenAsync(path)` vždy začína od koreňa disku (`C:\`, `Users`, meno…), takže vzniká veľa nechcených stĺpcov. Dizajn chce, aby **prvý stĺpec bol otvorené miesto** (pozri `design/README.md`, „Stĺpcové zobrazenie – správanie", bod 1). Treba doplniť pojem koreňa (napr. `OpenAsync(path, rootPath)`; sidebar nastaví koreň na kliknutú položku; „Hore" mimo koreňa koreň posunie o úroveň vyššie) a testy.
2. **Výber a model sa môžu rozchádzať.** `ListBox.SelectedItem` je viazaný TwoWay na `ColumnVM.Selected` so setterom, ktorý nič nerobí, a `ColumnVM` nevolá `PropertyChanged`. Zvážiť: výber riadený len z kódu (bez TwoWay väzby), alebo plnohodnotný view-model.
3. **Súbežnosť.** `SelectAsync` nie je serializované ani zrušiteľné; rýchle kliky môžu skončiť nekonzistentným stavom. Zaviesť frontu alebo `CancellationToken` na poslednú požiadavku.
4. **Náhľadový panel nemá skutočný náhľad**, len ikonku a údaje. Dizajn chce reálny náhľad súboru. Implementovať miniatúry cez `IShellItemImageFactory` (vo `Finder.Shell`, výsledok ako `BitmapSource`), pre text priamo, pre PDF/video cez shell. Pozor na stav OneDrive (nesťahovať obsah zbytočne).
5. Aktívny/neaktívny stĺpec (`Selector.IsSelectionActive`) a posun na koniec môžu byť neúplné.

## Poradie úloh
**P0:** (a) CI zelené a screenshoty z CI; (b) opraviť stĺpce podľa `design/README.md`; (c) skutočný náhľad súboru; (d) testy jadra pre koreň stĺpcov a súbežnosť.
**P1:** kontextové menu (hosting `IContextMenu`/`IExplorerCommand`, pozri `docs/phase0-spikes.md` S3), Quick Look (medzerník), karty, operácie so súbormi cez `IFileOperation`, drag and drop, „Tento počítač" ako virtuálne miesto, stav OneDrive z Cloud Files API.
**P2:** vyhľadávanie, štítky, zobrazenia Ikony/Zoznam/Galéria, nahradenie Prieskumníka, rozhodnutie WPF vs WinUI.

## Architektúra
- `Finder.Core` (net10.0, bez Windows): modely, `ColumnNavigator`, história, cesty, mapovanie stavov OneDrive. Všetko nové má unit testy.
- `Finder.Remote` (net10.0, bez Windows): klienti SFTP / FTPS / FTP nad `Finder.Core/Remote`; heslá len v Správcovi poverení (`Finder.Shell/CredentialStore`).
- `Finder.Shell` (net10.0-windows): všetko, čo sa dotýka Windows (Shell API, COM, atribúty, Cloud Files).
- `Finder.App.Wpf` (WPF): jediné UI zatiaľ (spustiteľný prototyp, náhrada WinUI do rozhodnutia). `Finder.App/Themes/FinderTheme.xaml` je pripravené pre prípadné WinUI.
- Zdroj pravdy pre farby a rozmery: `design/tokens.json` a `src/Finder.App.Wpf/Themes/*.xaml`.

## Pravidlá
- Core nesmie závisieť na Windows ani na UI.
- Žiadna práca so súbormi na UI vlákne; všetko dlhšie je asynchrónne a zrušiteľné.
- Operácie so súbormi iba cez `IFileOperation` (výnimka: servery SFTP / FTP cez `FileTransfer`), virtuálne miesta iba cez Shell API, cudzí kód (shell rozšírenia) v samostatnom procese.
- Nikdy nestiahnuť obsah z OneDrive len kvôli ikonke alebo náhľadu.
- Texty pre používateľa píš po slovensky cez `T("…")`, `F("… {0}", x)`, `Plural(n, "{0} položka", "{0} položky", "{0} položiek")` (v XAML `{local:T '…'}`); slovenský text je kľúč. Preklady (EN, CS, DE, HU, PL, UK, HE, AR) sú v `src/Finder.Core/Localization/strings.<jazyk>.json` a **každý nový text treba doplniť do všetkých**, inak zlyhá test `LocalizationTests`. Identifikátory po anglicky.
- Hebrejčina a arabčina zrkadlia okno (sprava doľava): každé nové okno nastaví `FlowDirection` v konštruktore, smerové šípky ber z `Glyphs` (symboly písma sa nezrkadlia).
- WPF v tomto projekte **nemá implicitné `using System.IO`**; pridávať ho ručne.
- Ku každej dodávke patrí skript na zostavenie; ak je v PowerShelli, aj `.cmd` verzia (funguje bez ExecutionPolicy). Pri novom projekte aktualizovať `setup.*`, `build.*`, `run.*`, CI.

## Overovanie
**.exe na vyskúšanie zostavovať len na výslovný súhlas používateľa** (ručne: workflow `build` → Run workflow, `publish_exe`). Pri pushi do iných vetiev beží len zostavenie, testy a screenshoty. **Výnimka – automatické aktualizácie** (`docs/handoff.md` 8.44): push do `main` (zlúčenie PR) zostaví inštalátor a zverejní ho ako Release `latest-build`, z ktorého sa nainštalované Findre aktualizujú. Preto do `main` zlučovať len to, čo má dostať používateľ.

Nikdy netvrď, že niečo funguje, kým to neprebehlo: zostavenie + testy + screenshot (CI alebo lokálne) porovnaný s `design/png/`. Aplikácia vie spustenie z príkazového riadka na deterministické screenshoty:
`FinderForWindows.exe --open <priečinok> --select <názov> --theme light|dark --screenshot <súbor.png>`
(ukážkové súbory v `tests/fixtures/`, rovnaká štruktúra ako v dizajne; stav OneDrive sa v CI neukáže, lebo chýbajú cloud atribúty).

## Spolupráca
Po každej väčšej zmene aktualizuj `docs/handoff.md` (a stručne napíš používateľovi, čo je hotové, čo nie a čo overiť). Ak niečo nevieš overiť, povedz to otvorene.
