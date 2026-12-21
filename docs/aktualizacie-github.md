# Handoff: automatické aktualizácie desktopového programu z GitHubu

Verzia dokumentu: 2 · Vytvorené: 21. 12. 2026
Jazyk komunikácie s používateľom: slovenčina.
Zdroj skúseností: projekt e-mailového klienta (Electron), kde to funguje od verzie 0.9.0 (Windows Squirrel) a 0.9.9 (Windows Inno Setup).

## 0. Ako s týmto súborom pracovať (pokyn pre Claude)

1. Prečítaj celý dokument. Začni sekciou 2 a opýtaj sa používateľa, ktorú variantu chce: **A** (verejný kód aj vydania) alebo **B** (súkromný kód, verejný repozitár len na vydania).
2. V ukážkach sú len všeobecné mená: `moj-ucet`, `moj-program`, `moj-program-vydania`, `MojProgram-Setup.exe`. Do kódu, správ commitov ani poznámok k vydaniu nedávaj skutočné mená ľudí, firiem ani domén.
3. Pri každej zmene dopĺňaj sekciu 9 (Zmeny) a zvýš verziu dokumentu.

## 1. Cieľ

Desktopový program (Windows, prípadne Mac) si sám zistí, že je nová verzia, stiahne ju na pozadí a po kliknutí na **Nainštalovať** sa ticho nainštaluje a znova spustí. Používateľ nemusí nič sťahovať ani spúšťať ručne. Nastavenia a dáta programu ostávajú (sú v priečinku používateľa, nie v priečinku programu).

Zostavenie robí GitHub Actions. Človek len povie „zostav“ (zlúčenie `dev` → `main`), CI zostaví inštalátory a zverejní ich ako GitHub Release. Program si odtiaľ berie aktualizácie.

## 2. Dve varianty

| | A – všetko verejné | B – kód súkromný, vydania verejné |
|---|---|---|
| Repozitáre | 1 verejný (`moj-ucet/moj-program`) | 2: súkromný kód (`moj-ucet/moj-program`) + verejný len na vydania (`moj-ucet/moj-program-vydania`) |
| Kde sú inštalátory | Releases toho istého repozitára | Releases repozitára `-vydania` |
| Čo vidí verejnosť | kód aj inštalátory | len inštalátory a poznámky k vydaniu |
| Prístup programu k aktualizáciám | bez prihlásenia | bez prihlásenia (repozitár vydaní je verejný) |
| Token v CI | stačí vstavaný `GITHUB_TOKEN` | navyše **fine-grained PAT** s právom zápisu len do repozitára vydaní (uložený ako secret) |
| Cena GitHub Actions | verejný repozitár = zadarmo (aj Mac runnery) | súkromný repozitár = minúty sa počítajú; **macOS runner sa ráta 10×**, Windows 2× (free účet má 2 000 min/mes.) |
| Zložitosť | najjednoduchšia | o jeden krok viac v CI, inak rovnaké |

**Nepoužívať:** súkromný repozitár a prístupový token vložený do programu. Token sa dá z programu vytiahnuť a dáva prístup ku kódu.

Alternatíva k B: vlastný web alebo úložisko (S3, Cloudflare R2, vlastný server) – program potrebuje len HTTPS adresu so súborom verzie a inštalátorom. Princíp je rovnaký ako v sekcii 4, mení sa len adresa a krok nahrania v CI.

## 3. Ako to funguje (spoločné pre A aj B)

1. CI na vetve `main` zostaví inštalátory a zverejní Release s pevným názvom značky, napr. `latest-build` (pri každom vydaní sa starý zmaže a vytvorí nový). Program teda vždy pozerá na tú istú adresu:
   `https://github.com/<repozitár-vydaní>/releases/download/latest-build/<súbor>`
   (Alternatíva: značky podľa verzie `v1.2.3` a adresa `…/releases/latest/download/<súbor>` – GitHub presmeruje na posledné nie-predbežné vydanie.)
2. V Release je malý súbor s verziou. V Squirrel.Windows je to `RELEASES` (obsahuje `moj-program-1.2.3-full.nupkg`), pri iných inštalátoroch stačí vlastný `version.txt` alebo `latest.json` (`{"version":"1.2.3","sha256":"…"}`).
3. Program po štarte (s oneskorením ~60 s) a potom každé 4 h stiahne súbor verzie, porovná ho so svojou verziou (`app.getVersion()`, semver po číslach) a ak je novšia:
   - stiahne inštalátor na pozadí do dočasného priečinka,
   - ukáže v rozhraní „Nová verzia X je pripravená – Nainštalovať“,
   - po kliknutí spustí inštalátor ticho a ukončí sa; inštalátor po skončení spustí program znova.
4. Ručne: tlačidlo „Skontrolovať aktualizácie“ (napr. v okne O programe).
5. Nekontroluje sa v režime vývoja (`!app.isPackaged`).

Do GitHubu sa neposiela nič o používateľovi; program len sťahuje verejný súbor.

## 4. Implementácia v programe (Electron, hlavný proces)

### 4.1 Windows – Squirrel (Electron Forge `maker-squirrel`)

Vstavaný `autoUpdater` z Electronu vie Squirrel.Windows priamo – potrebuje v Release súbory `RELEASES` a `*-full.nupkg` (Forge ich vytvorí spolu so `Setup.exe`).

```ts
import { app, autoUpdater } from 'electron';
const FEED = 'https://github.com/moj-ucet/moj-program-vydania/releases/download/latest-build'; // A: moj-ucet/moj-program

export function startUpdater() {
  if (process.platform !== 'win32' || !app.isPackaged) return;
  autoUpdater.setFeedURL({ url: FEED });
  autoUpdater.on('update-downloaded', (_e, _notes, name) => ukaz('pripravená', String(name ?? '')));
  autoUpdater.on('error', (e) => log('aktualizácie', String(e?.message ?? e)));
  setTimeout(() => autoUpdater.checkForUpdates(), 60_000); // pri prvom spustení Squirrel ešte dokončuje inštaláciu
  setInterval(() => autoUpdater.checkForUpdates(), 4 * 3600_000);
}
export const installNow = () => autoUpdater.quitAndInstall();
```

Pozor: udalosti Squirrel pri inštalácii (`--squirrel-install`, `--squirrel-updated`…) treba obslúžiť na začiatku `main.ts` (vytvorenie/aktualizácia zástupcov, potom `app.quit()`), inak sa program pri inštalácii spustí naplno.

### 4.2 Windows – Inno Setup (klasický sprievodca, voľba „pre všetkých / len pre mňa“)

Inno nemá vlastný mechanizmus aktualizácií, robí ho program sám:

```ts
import { net, app } from 'electron';
import { spawn } from 'node:child_process';
import fs from 'node:fs'; import os from 'node:os'; import path from 'node:path';

const innoMode = () => fs.existsSync(path.join(path.dirname(process.execPath), 'unins000.exe'));
let file: string | null = null;

export async function checkInno() {
  const r = await net.fetch(`${FEED}/RELEASES`);            // alebo version.txt / latest.json
  const latest = /moj-program-(\d+\.\d+\.\d+)-full\.nupkg/i.exec(await r.text())?.[1];
  if (!latest || !newer(latest, app.getVersion())) return;
  const d = await net.fetch(`${FEED}/MojProgram-Setup.exe`);
  const f = path.join(os.tmpdir(), `MojProgram-Setup-${latest}.exe`);
  fs.writeFileSync(f, Buffer.from(await d.arrayBuffer()));
  // odporúčané: overiť SHA-256 oproti hodnote zverejnenej v Release (latest.json)
  file = f; ukaz('pripravená', latest);
}

export function installInno() {
  if (!file) return;
  const allUsers = /\\program files/i.test(process.execPath);
  spawn(file, ['/SILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/CLOSEAPPLICATIONS', allUsers ? '/ALLUSERS' : '/CURRENTUSER'],
    { detached: true, stdio: 'ignore' }).unref();
  setTimeout(() => app.exit(0), 500);
}

const newer = (a: string, b: string) => {
  const x = a.split('.').map(Number), y = b.split('.').map(Number);
  for (let i = 0; i < 3; i++) if ((x[i] ?? 0) !== (y[i] ?? 0)) return (x[i] ?? 0) > (y[i] ?? 0);
  return false;
};
```

V `.iss`: `AppId` sa **nikdy nemení** (inak vznikne druhá inštalácia), `PrivilegesRequired=lowest` + `PrivilegesRequiredOverridesAllowed=dialog commandline`, `CloseApplications=force`, `UsePreviousAppDir=yes`, a v `[Run]` položka `Filename: "{app}\MojProgram.exe"; Flags: nowait postinstall` **bez** `skipifsilent`, aby sa program po tichej inštalácii spustil sám.

### 4.3 Mac

- **Bez Apple Developer účtu (ad-hoc podpis):** automatická inštalácia nejde (Squirrel.Mac vyžaduje podpísanú a notarizovanú aplikáciu). Program môže len zistiť novú verziu (rovnaký súbor verzie) a ukázať „Je nová verzia – Stiahnuť“ s odkazom na DMG; inštalácia ručne.
- **S účtom (99 USD/rok):** podpis Developer ID + notarizácia v CI, potom `autoUpdater` s feedom JSON (`{"url": ".../MojProgram-mac-1.2.3.zip"}`) alebo knižnica `update-electron-app` / `electron-updater`.

### 4.4 Rozhranie

Udalosť z hlavného procesu do okna (`update: none | downloading | ready {version}`), v rozhraní nenápadný pruh alebo ikona s tlačidlom **Nainštalovať**; v O programe verzia + „Skontrolovať aktualizácie“.

## 5. CI – varianta A (všetko verejné)

Release v tom istom repozitári, stačí `GITHUB_TOKEN` (v `permissions: contents: write`).

```yaml
  release:
    needs: [build]            # zverejniť len ak zostavenie prešlo
    if: github.ref == 'refs/heads/main'
    runs-on: ubuntu-latest
    permissions: { contents: write }
    steps:
      - uses: actions/download-artifact@v4
        with: { path: artifacts }
      - env:
          GH_TOKEN: ${{ secrets.GITHUB_TOKEN }}
          GH_REPO: ${{ github.repository }}
        run: |
          mkdir files
          find artifacts -type f \( -name '*.exe' -o -name '*.dmg' -o -name '*.zip' -o -name '*.nupkg' -o -name 'RELEASES' \) -exec cp {} files/ \;
          gh release delete latest-build --cleanup-tag -y || true
          gh release create latest-build files/* --prerelease --target "$GITHUB_SHA" \
            --title "Najnovšie zostavenie" --notes "Zostavené z ${GITHUB_SHA::7}."
```

## 6. CI – varianta B (súkromný kód, verejné vydania)

### 6.1 Príprava (robí používateľ na GitHube)

1. Vytvoriť **verejný** repozitár `moj-ucet/moj-program-vydania` (môže byť prázdny, s README „Inštalátory programu“). Pozor: Release potrebuje aspoň jeden commit v repozitári – vytvoriť ho s README.
2. Vytvoriť **fine-grained personal access token**: Settings → Developer settings → Fine-grained tokens → Repository access: *Only select repositories* → `moj-program-vydania`; Permissions → Repository → **Contents: Read and write**. Platnosť napr. 1 rok (zapísať si dátum obnovy).
3. V súkromnom repozitári kódu: Settings → Secrets and variables → Actions → New secret `RELEASE_TOKEN` = token.
   (Claude tieto kroky cez proxy urobiť nevie – secrets ani nové repozitáre; vie dať presný návod.)

### 6.2 Krok zverejnenia

```yaml
      - env:
          GH_TOKEN: ${{ secrets.RELEASE_TOKEN }}
          GH_REPO: moj-ucet/moj-program-vydania
        run: |
          mkdir files
          find artifacts -type f \( -name '*.exe' -o -name '*.dmg' -o -name '*.zip' -o -name '*.nupkg' -o -name 'RELEASES' \) -exec cp {} files/ \;
          gh release delete latest-build --cleanup-tag -y || true
          # --target: vetva v repozitári vydaní (commit z kódu tam neexistuje)
          gh release create latest-build files/* --prerelease --target main \
            --title "Verzia $(jq -r .version package.json 2>/dev/null || echo najnovšia)" \
            --notes "Inštalátory programu. Zdrojový kód nie je verejný."
```

Poznámky k vydaniu nesmú obsahovať nič citlivé (správy commitov zo súkromného kódu tam automaticky nedávať).

### 6.3 Prechod z A na B (keď už sú nainštalované verzie s adresou z A)

Staré inštalácie pozerajú na pôvodnú adresu. Poradie:
1. V kóde zmeniť `FEED` na `…/moj-program-vydania/releases/download/latest-build` a v CI pridať zverejnenie do repozitára vydaní (6.2). **Toto vydanie zverejniť do oboch miest** (starý aj nový repozitár), aby si ho staré inštalácie našli.
2. Počkať, kým sa všetci používatelia aktualizujú (alebo im poslať inštalátor).
3. Až potom prepnúť repozitár kódu na súkromný a odstrániť zverejňovanie do starého miesta.
4. Odkazy na stiahnutie (web, dokumentácia) zmeniť na repozitár vydaní.

### 6.4 Náklady pri súkromnom kóde

- Linux a Windows runnery: počítajú sa minúty (Windows 2×). Mac 10× – jedno zostavenie Mac ~15 min = ~150 minút z kvóty.
- Úspora: Mac zostaviť na Linuxe (`electron-forge package --platform=darwin --arch=arm64` + ad-hoc podpis nástrojom `rcodesign`), výsledok ZIP so zachovanými symlinkmi frameworkov (`zip -ry`), bez DMG a bez testu na Macu. Funguje (overené v pôvodnom projekte), len prvé spustenie cez „Aj tak otvoriť“.
- Zostavovať len na `main` (pri `dev` len kontrola typov na Linuxe).

## 7. Bezpečnosť a spoľahlivosť

- Len HTTPS (`net.fetch` z hlavného procesu, nie z rozhrania).
- Odporúčané: v Release zverejniť `latest.json` so SHA-256 inštalátora a pred spustením ho overiť.
- Podpis kódu Windows (certifikát) odstráni varovanie SmartScreen; bez neho prvá inštalácia ukáže „Spustiť aj tak“, tichá aktualizácia už nie.
- Zverejňovať len ak prešli všetky zostavenia (inak ostane predchádzajúce vydanie celé).
- Nezvyšovať verziu bez zmeny – program porovnáva čísla, nie dátumy. Verzia v `package.json` sa zvyšuje pri každom vydaní (napr. commit „Verzia 1.2.3“ na `dev`, potom zlúčenie do `main`).
- Chyby aktualizácie len do logu, nikdy nezhodiť program.
- Pri GitHub API (`api.github.com/repos/.../releases/latest`) platí limit 60 požiadaviek za hodinu na IP bez prihlásenia – preto radšej priame adresy `releases/download/...` (bez limitu).

## 8. Kontrolný zoznam

- [ ] Varianta A alebo B rozhodnutá
- [ ] (B) repozitár vydaní, token, secret `RELEASE_TOKEN`
- [ ] `FEED` v programe ukazuje na správny repozitár
- [ ] CI zverejňuje súbor verzie + inštalátory pod pevnou značkou
- [ ] Windows: Squirrel udalosti / Inno parametre a `[Run]` bez `skipifsilent`
- [ ] Mac: rozhodnuté, či len upozornenie, alebo podpis + notarizácia
- [ ] Rozhranie: stav aktualizácie, Nainštalovať, Skontrolovať aktualizácie
- [ ] Test: nainštalovať verziu N, zverejniť N+1, overiť ponuku a tichú inštaláciu
- [ ] (B pri prechode) vydanie do oboch miest, až potom prepnúť kód na súkromný

## 9. Zmeny

- v1 (21. 12. 2026): prvá verzia – varianty A a B, kód pre Squirrel aj Inno, CI pre oba prípady, prechod z A na B, náklady a bezpečnosť.
- v2 (21. 12. 2026): použité vo Finderi pre Windows (WPF/.NET, nie Electron) – varianta A, Inno Setup; implementácia v `docs/handoff.md` časť 8.44 (`Finder.Core/Updates`, `Updater.cs`, `build.yml`). Rozdiely: adresa aktualizácií sa vkladá len v CI (`-p:UpdateFeed`), verzia `1.0.<číslo behu CI>` (netreba zvyšovať ručne), parameter inštalátora `/UPDATE=1` nemení voľbu Finder namiesto Prieskumníka.
