# Dizajn – export

Aplikácia: správca súborov pre Windows 11. **Správanie ako macOS Finder, vzhľad Windows 11** (Fluent, Mica, Segoe UI Variable).
Zdroj pravdy je tento priečinok. (Pôvodný interaktívny návrh bol na claude.ai, ale ten nie je potrebný.)

- `png/`: screenshoty obrazoviek (1200 × 760, 2×). **Pozri ich ako prvé.**
- `html/`: tie isté obrazovky ako samostatné HTML (CSS ukazuje presné rozmery, farby, zaoblenia). Otvoriť v prehliadači.
- `tokens.json`: farby (svetlá/tmavá téma), rozmery, písmo, zaoblenia.

Screenshoty vznikli na Linuxe, takže písmo je náhradné (nie Segoe UI Variable). Na Windows to bude trochu iné, rozloženie je rovnaké.

## Obrazovky

| Súbor | Čo ukazuje |
|---|---|
| `01-light-columns.png` | Hlavné okno, svetlá téma, stĺpcové zobrazenie, vybraný `logo.png` |
| `02-dark-columns.png` | To isté v tmavej téme |
| `03-context-menu.png` | Kontextové menu súboru s rozbaleným podmenu **Odoslať na** |
| `04-address-bar-off.png` | Adresný riadok vypnutý: namiesto neho názov aktuálneho priečinka |

## Rozloženie (zhora nadol)
1. **Titulný riadok (40):** karty vľavo (aktívna karta má názov a ✕, ďalšia je neaktívna, potom +), tlačidlá okna vpravo.
2. **Horná lišta (48):** Späť · Dopredu · Hore · **adresný riadok** (breadcrumby, pružná šírka) · prepínač zobrazení (Ikony / Zoznam / **Stĺpce** / Galéria) · Zoradiť ▾ · Štítky ▾ · Zdieľať · prepínač adresného riadku · Zobraziť skryté (oko) · **Hľadať** (160 px, len lupa a text). Všetko za adresným riadkom je pritlačené k vyhľadávaniu.
3. **Telo:** ľavý panel (200) · stĺpce (každý 230) · náhľadový panel (280).
4. **Dolná cestná lišta (36):** klikateľné časti cesty s ikonami, aktuálna položka tučne. Vpravo „1 z 6 vybratá · 142 GB voľných".

## Ľavý panel
Jemne bledší než ostatné plochy. Sekcie: **Obľúbené** (Nedávne, Plocha, Dokumenty, Stiahnuté) · **Cloud** (OneDrive so stavom synchronizácie) · **Miesta** (meno používateľa s ikonkou domčeka = domovský adresár, Tento počítač, pod ním odsadené pevné disky detegované automaticky) · **Štítky** (farebné bodky). Aktívna položka: podfarbenie + 3 px akcentová čiarka vľavo.

## Stĺpcové zobrazenie – správanie (dôležité)
1. **Koreň stĺpcov je miesto, ktoré používateľ otvoril**, nie koreň disku. Po kliknutí na „Dokumenty" v ľavom paneli je **prvý stĺpec obsah priečinka Dokumenty** (na screenshote: Fotky, Hudba, Projekty…). Predchádzajúce priečinky (Používateľ, C:\) tam nie sú.
2. Klik na priečinok: vpravo sa otvorí stĺpec s jeho obsahom. Vybraný priečinok ostáva zvýraznený v predchádzajúcom stĺpci.
3. Klik na súbor: nový stĺpec sa neotvorí, vpravo sa ukáže náhľadový panel.
4. Výber inej položky v stĺpci N **zruší všetky stĺpce vpravo od N**.
5. Zvýraznenie: v **aktívnom** stĺpci (má klávesnicový fokus) výber akcentovou farbou + 3 px čiarka vľavo; v ostatných stĺpcoch neutrálne sivý výber (cesta ostáva čitateľná).
6. Klávesnica: ↑↓ pohyb v stĺpci (stĺpce vpravo sa priebežne menia) · → vojde do otvoreného stĺpca a vyberie prvú položku · ← vráti fokus do predchádzajúceho stĺpca · Enter otvorí súbor · medzerník = Quick Look (zatiaľ nie je).
7. Posledný stĺpec siaha až po náhľadový panel (medzi nimi nie je prázdny pás); keď pribudne ďalší, vráti sa na svoju šírku.
8. Nový stĺpec sa vždy posunie do zorného poľa (posun doprava na koniec).
8. Dolná cestná lišta zodpovedá výberu (vrátane súboru ako poslednej položky). Klik na časť cesty ide do toho priečinka.

## Náhľadový panel
Pre súbor: **skutočný náhľad** (obrázok, text, PDF, video, ostatné ikona), názov, typ a veľkosť, riadky Vytvorené / Zmenené / Rozmery / OneDrive / Štítky, tlačidlá **Otvoriť** a **Quick Look · Medzerník**. Pre priečinok: veľká ikona priečinka, počet položiek.

## Stav OneDrive (ikonka 14 px vpravo v riadku)
| Stav | Ikonka | Farba (svetlá / tmavá) |
|---|---|---|
| Iba online | obrys oblaku | modrá `#0067C0` / `#60CDFF` |
| Dostupné v zariadení | zelený obrys kruhu s fajkou | `#107C10` / `#6CCB5F` |
| Vždy uchovať v zariadení | plný zelený kruh s fajkou | `#107C10` / `#6CCB5F` |
| Synchronizuje sa | dve kruhové šípky | modrá |

## Kontextové menu (`03-context-menu.png`)
Priesvitné pozadie, zaoblenie 8, tieň. Hore rad ikon: Vystrihnúť, Kopírovať, Premenovať, Zdieľať, Zmazať (Vložiť sa objaví len keď je čo vložiť). Potom: Otvoriť (Enter) · Otvoriť v aplikácii › · Quick Look (Medzerník) · Informácie (Alt+Enter) · Duplikovať (Ctrl+D) · Komprimovať do ZIP · Vytvoriť odkaz · **Odoslať na ›** (Komprimovaný priečinok, **Plocha (vytvoriť odkaz)**, Dokumenty, Príjemca pošty; zdroj = priečinok `SendTo`; podzoznam sa otvára doľava, ak vpravo nie je miesto) · **OneDrive ›** · rad farebných štítkov · Kopírovať ako cestu (Ctrl+Shift+C) · **Zobraziť ďalšie možnosti** (Shift+F10).
„Zobraziť ďalšie možnosti" = **pôvodné funkcie Windowsu v novom dizajne**: položky tretích strán (7-Zip, Git, OneDrive…) vypýtať cez shell rozšírenia a vykresliť vo vlastnom menu. Natívne Windows menu iba ako záchranná sieť.

## Adresný riadok
Zapnutý: breadcrumby + tlačidlo obnoviť, pružná šírka, dá sa kliknúť aj písať cestu. Vypnutý: názov aktuálneho priečinka (tučne 15 px, so skrátením). Prepínač je v hornej lište.

## Zatiaľ nenavrhnuté
Menu pre pravý klik na prázdne miesto · rozbalené „Zobraziť ďalšie možnosti" · tmavé menu · okno Quick Look · vysúvanie diskov a ukazovateľ obsadeného miesta · zobrazenia Ikony / Zoznam / Galéria · nastavenia · chyba/pozastavenie synchronizácie OneDrive.
