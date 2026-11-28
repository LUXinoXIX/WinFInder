# Fáza 0 – prototypy (spike)

Cieľ: v 2–4 týždňoch overiť riziká skôr, než sa postaví celá aplikácia. Každý spike je malý samostatný experiment s jasným kritériom úspechu. Na konci rozhodnutie **WinUI vs WPF** (pozri `handoff.md`, časť 3).

Cieľové hodnoty sú návrh na štart, upraviť podľa skúseností.

| # | Spike | Kritérium úspechu |
|---|---|---|
| S1 | **Výkon vyčítania.** `FileSystemProvider` na priečinku so 100 000 a 1 000 000 súbormi. | Prvé položky v UI do ~100 ms, UI vlákno sa nezasekne, pamäť primeraná. Zmerať, potom pridať streamovanie po dávkach. |
| S2 | **Virtuálne miesta cez Shell API.** Tento počítač, Sieť, Kôš, OneDrive, MTP telefón cez `IShellItem` / `IShellFolder` (CsWin32 alebo Vanara). | Zoznam sa zobrazí rovnako ako v Prieskumníkovi, bez výnimiek pri odpojení. |
| S3 | **Kontextové menu tretích strán.** Hostiť `IContextMenu` (aj `IContextMenu3`) a `IExplorerCommand`, prečítať `HMENU`, vykresliť vlastné menu, vykonať príkaz. Hostiteľ v samostatnom procese. | Fungujú položky 7-Zip, Git a OneDrive. Pád rozšírenia nezhodí aplikáciu. |
| S4 | **Operácie so súbormi cez `IFileOperation`.** Kopírovanie, presun, zmazanie do Koša, premenovanie. | Potvrdenia, konflikty, dlhé cesty a vrátenie späť sa správajú ako v Prieskumníkovi. |
| S5 | **Drag and drop.** Do Prieskumníka a z neho, aj virtuálne súbory (napr. z archívu alebo e-mailu). | Presun a kopírovanie fungujú oboma smermi, vrátane `CFSTR_SHELLIDLIST`. |
| S6 | **Stav OneDrive.** Atribúty súboru (`CloudStateMapper`), Cloud Files API na stav "synchronizuje sa" a chyby, akcie vždy uchovať / uvoľniť miesto. | Stavové ikonky z návrhu sa zobrazia správne na reálnom OneDrive. Zistiť, odkiaľ vziať stav "Syncing". Nikdy sa nestiahne obsah len kvôli ikonke. |
| S7 | **Stĺpcové zobrazenie vo WinUI.** Vlastný ovládací prvok pre 3–5 stĺpcov s tisíckami položiek, virtualizácia, klávesnica ako vo Finderi (šípky), výber s akcentovou čiarkou. | Plynulé posúvanie, klávesová navigácia, žiadne zasekávanie pri 100 000 položkách. |
| S8 | **Náhľady a Quick Look.** `IShellItemImageFactory` s cache, náhľad medzerníkom (obrázky, PDF, text, video). | Náhľad sa objaví rýchlo a nezablokuje UI. |

## Rozhodovacia brána
Po S1, S3, S5 a S7 rozhodnúť:
- WinUI zvláda stĺpce, drag and drop a výkon → pokračovať s WinUI.
- Inak → prejsť na WPF (jadro `Finder.Core` a `Finder.Shell` ostáva bezo zmeny).

## Otvorené otázky (z handoffu)
Ukladanie štítkov, balíčkovanie (nebalená aplikácia + inštalátor vs MSIX), podpora Windows 10, znovupoužitie kódu z Files.
