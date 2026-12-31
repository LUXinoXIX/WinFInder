# Finder pre Windows

Správca súborov pre Windows 11 so správaním macOS Findera a vzhľadom Windows 11. Cieľ: spoľahlivá náhrada Prieskumníka.

**Stav:** spustiteľný prototyp. Okno (WPF) s ľavým panelom, stĺpcovým zobrazením, náhľadovým panelom, klikateľnou cestnou lištou, adresným riadkom, svetlou a tmavou témou. Nad jadrom (navigácia, história, cesty, stavy OneDrive) s testami.
Chýba: kontextové menu, Quick Look, štítky, vyhľadávanie, operácie so súbormi, náhrada Prieskumníka.
**Upozornenie:** kód vznikol bez možnosti zostaviť ho, nič nebolo spustené.

## Požiadavky
- Windows 11, Visual Studio 2022+ (alebo .NET SDK) a **.NET 10 SDK**
- Pre UI: Windows App SDK 2.x a zložka „WinUI application development" vo Visual Studiu

## Spustenie
```bat
setup.cmd          :: vytvorí riešenie (.sln) pre Visual Studio, pridá projekty, spustí testy
build.cmd          :: zostaví aplikáciu (Release) a spustí testy
run.cmd            :: spustí aplikáciu
github-init.cmd    :: vytvorí git repozitár a (cez gh) repozitár na GitHube
tools\screenshots.cmd :: screenshoty aplikácie do artifacts\screenshots
```
Skripty existujú aj ako PowerShell (`setup.ps1`, `build.ps1`, `run.ps1`). Ak PowerShell blokuje skripty, používaj `.cmd` verzie, tie fungujú všade.

## Štruktúra
```
src/Finder.Core     jadro bez Windows (modely, navigácia, cesty, mapovanie cloud stavov)
src/Finder.Remote   Klienti SFTP, FTPS a FTP (SSH.NET, FluentFTP)
src/Finder.Shell    Windows časť (FileSystemProvider; sem pôjde Shell API, COM)
src/Finder.App      UI (zatiaľ len Themes/FinderTheme.xaml; projekt sa založí vo VS)
tests/              unit testy Core
design/             export dizajnu: png, html, tokens.json, popis správania
docs/               handoff (zadanie, technológia, plán), plán fázy 0
tools/              screenshoty pre CI
.github/workflows   CI: build, testy, screenshoty
CLAUDE.md           pokyny pre Claude Code
```

Ďalší krok: `docs/phase0-spikes.md`.

## Licencia
Program je open source pod licenciou [MIT](LICENSE), bez záruky. Licencie použitých knižníc sú v [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Nezávislosť a ochranné známky
Nezávislý projekt. Nie je prepojený so spoločnosťami Apple a Microsoft ani s nikým iným a nikto z nich ho nevytvoril, nepodporuje, nesponzoruje ani neschválil. Finder, Mac a macOS sú ochranné známky spoločnosti Apple Inc., registrované v USA a ďalších krajinách a regiónoch. Windows je ochranná známka skupiny spoločností Microsoft. Ostatné názvy patria ich vlastníkom.

*This is an independent open source project. It is not affiliated with, endorsed, sponsored or approved by Apple Inc., Microsoft Corporation or anyone else. Finder, Mac and macOS are trademarks of Apple Inc., registered in the U.S. and other countries and regions. Windows is a trademark of the Microsoft group of companies.*
