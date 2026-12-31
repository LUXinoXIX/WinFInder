# Spustí zostavenú aplikáciu nad ukážkovými súbormi a uloží screenshoty do artifacts/screenshots.
# Použitie: build.cmd, potom tools\screenshots.cmd (alebo tento skript). V CI ho spúšťa .github/workflows/build.yml.
param([string]$Configuration = 'Release')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

$exe = Get-ChildItem -Path (Join-Path $root "src/Finder.App.Wpf/bin/$Configuration") -Filter 'FinderForWindows.exe' -Recurse |
       Select-Object -First 1
if (-not $exe) { Write-Error 'FinderForWindows.exe sa nenašiel. Najprv zostav aplikáciu (build.cmd).' }

$out = Join-Path $root 'artifacts/screenshots'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$folder = Join-Path $root 'tests/fixtures/Dokumenty'

# Rovnaký stav ako dizajn: otvorené „Dokumenty" (prvý stĺpec), vybratý Projekty › Finder pre Windows › logo.png.
function Shot([string]$name, [string]$theme, [string]$select, [string]$extra = '', [string]$open = $folder) {
    $png = Join-Path $out "$name.png"
    $argString = "--open `"$open`" --theme $theme --screenshot `"$png`""
    if ($select) { $argString += " --select `"$select`"" }
    if ($extra) { $argString += " $extra" }
    $err = Join-Path $env:TEMP "$name.stderr.txt"
    $p = Start-Process -FilePath $exe.FullName -ArgumentList $argString -PassThru -RedirectStandardError $err
    if (-not $p.WaitForExit(60000)) {
        $p.Kill()
        Write-Warning "${name}: aplikácia sa neukončila do 60 s"
    }
    if (Test-Path $png) { Write-Host "OK  $png" } else { Write-Warning "${name}: screenshot sa nevytvoril" }
    # Chyby aplikácie (výnimky, test klávesov) do logu CI.
    if ((Test-Path $err) -and (Get-Item $err).Length -gt 0) { Get-Content $err | Select-Object -First 40 | ForEach-Object { Write-Host "  [$name] $_" } }
}

$logo = 'Projekty\Finder pre Windows\logo.png'
Shot '01-light-columns'    'light' $logo
Shot '02-dark-columns'     'dark'  $logo
Shot '04-address-bar-off'  'light' $logo '--no-address'
Shot '05-folder-selected'  'light' 'Projekty'
Shot '06-text-preview'     'light' 'Zoznam úloh.txt'
Shot '07-markdown-preview' 'dark'  'Projekty\Finder pre Windows\Poznámky.md'
Shot '08-list-view'        'light' $logo '--view list'
Shot '09-icons-view'       'light' 'Projekty\Finder pre Windows\logo.png' '--view icons'
Shot '10-gallery-view'     'dark'  $logo '--view gallery'
$tags = '--tag "Projekty\Finder pre Windows\logo.png=Červená" --tag "Projekty\Finder pre Windows\logo.png=Modrá" --tag "Projekty=Zelená" --tag "Projekty\Finder pre Windows\Poznámky.md=Žltá"'
Shot '11-tabs-tags-blue-sidebar' 'light' $logo "--tabs 3 --sidebar-accent $tags"
Shot '12-search'           'light' $logo '--search "a"'
Shot '13-search-dark-tags' 'dark'  $logo "--search `"poznamky`" $tags"
Shot '33-search-contents'    'light' '' '--search "Ukážkový" --search-contents'

# Ukážky vzhľadu na schválenie (ľavý panel a karty)
Shot '14-sidebar-blue'        'light' $logo '--sidebar blue --tabs 2 --tab-style accent'
Shot '15-sidebar-blue-dark'   'dark'  $logo '--sidebar blue --tabs 2 --tab-style accent'
Shot '16-tabs-dark-bar'       'light' $logo '--tabs 8 --tab-style dark'
Shot '17-tabs-both'           'light' $logo '--tabs 3 --tab-style both --sidebar gray-blue'
Shot '38-tabs-stripe-bottom'  'light' $logo '--tabs 3 --tab-style both --tab-stripe bottom'
Shot '39-tabs-stripe-bottom-dark' 'dark' $logo '--tabs 3 --tab-style both --tab-stripe bottom'

# Test skratiek skutočnými stlačeniami (SendInput); výsledok v 40-*.keys.txt / 41-*.keys.txt
Shot '40-keys-ctrl-t'          'light' $logo '--send-keys "ctrl+T ctrl+N"'
Shot '41-keys-in-address'      'light' $logo '--send-keys "ctrl+L ctrl+T ctrl+N"'

# Jazyky (--lang): stĺpce v každom jazyku, hebrejčina a arabčina sprava doľava
Shot '50-lang-en'              'light' $logo '--lang en'
Shot '51-lang-cs'              'light' $logo '--lang cs'
Shot '52-lang-de'              'light' $logo '--lang de'
Shot '53-lang-hu'              'light' $logo '--lang hu'
Shot '54-lang-pl'              'light' $logo '--lang pl --view list'
Shot '55-lang-uk'              'dark'  $logo '--lang uk'
Shot '56-lang-he'              'light' $logo '--lang he'
Shot '57-lang-ar'              'light' $logo '--lang ar'
Shot '58-lang-ar-list'         'dark'  $logo '--lang ar --view list'
Shot '59-lang-he-settings'     'light' $logo '--lang he --settings'
Shot '60-lang-en-search'       'light' $logo '--lang en --search "a"'
Shot '61-lang-de-info'         'light' $logo '--lang de --info'

# Zoradenie podľa dátumu: ukážkovým položkám sa nastavia rôzne dátumy (oddeľovače Dnes, Včera, …)
$dates = @{ 'Fotky' = -1; 'Hudba' = -3; 'Školenia' = -12; 'Účtovníctvo' = -75; 'Zoznam úloh.txt' = -420 }
foreach ($name in $dates.Keys) {
    $item = Get-Item -LiteralPath (Join-Path $folder $name)
    $item.LastWriteTime = (Get-Date).AddDays($dates[$name])
}
Shot '18-sort-date-columns'   'light' 'Projekty' '--sort-date'
Shot '19-sort-date-list'      'dark'  '' '--sort-date --view list'
# Radenie platí len pre priečinok, kde používateľ je: posledný stĺpec podľa dátumu, nadradené podľa názvu
Shot '83-view-options'       'light' 'Projekty\Finder pre Windows\logo.png' '--view-options'
Shot '82-sort-per-folder'     'light' 'Projekty\Finder pre Windows\logo.png' '--sort-date-here'

# Disky v paneli: Tento počítač / Sieť / Vysúvateľné médiá (ukážkové jednotky)
Shot '21-sidebar-drives'      'light' $logo '--demo-drives --favorite Projekty --favorite "Projekty\Finder pre Windows"'
Shot '22-sidebar-drives-blue' 'dark'  $logo '--demo-drives --sidebar blue'
Shot '48-network-drive-tooltip' 'light' $logo '--demo-drives --tooltip "\\nas.local\nav_objednavky"'
Shot '49-network-drives-he'   'light' $logo '--demo-drives --lang he'
# Tento počítač: skupiny Pevné disky / Sieťové jednotky / Vysúvateľné médiá, náhľad sieťovej jednotky so sieťovou cestou
Shot '62-this-pc-groups'      'light' 'nav_objednavky (T:)' "--demo-drives --demo-root `"$folder`"" 'shell:MyComputerFolder'
Shot '63-this-pc-groups-list' 'dark'  'nav_objednavky (T:)' "--demo-drives --demo-root `"$folder`" --view list" 'shell:MyComputerFolder'
Shot '64-network-devices'     'light' 'MacBook-Pro' "--demo-drives --demo-root `"$folder`"" 'shell:NetworkPlacesFolder'
Shot '65-network-devices-icons' 'dark' 'nas.local' "--demo-drives --demo-root `"$folder`" --view icons" 'shell:NetworkPlacesFolder'
Shot '73-this-pc-icons'        'light' '' "--demo-drives --demo-root `"$folder`" --view icons" 'shell:MyComputerFolder'
Shot '74-this-pc-list-dark'    'dark'  '' "--demo-drives --demo-root `"$folder`" --view list" 'shell:MyComputerFolder'
# Sekcia Cloud v ľavom paneli (ukážkové služby pri --demo-drives), menu Skryť a Nastavenia s prepínačmi
Shot '75-cloud-sidebar'        'light' 'Fotky' '--demo-drives'
Shot '76-cloud-menu'           'dark'  'Fotky' '--demo-drives --context-menu "sidebar:Synology Drive"'
Shot '77-cloud-settings'       'light' 'Fotky' '--demo-drives --settings'
# Sekcie ľavého panela presunuté ťahaním nadpisu (Vysúvateľné médiá a Sieť hore)
Shot '78-sidebar-section-order' 'light' 'Fotky' '--demo-drives --section-order "removable,network,favorites,places,cloud,tags"'
# Skutočné sieťové umiestnenie Windowsu (Network Shortcuts\<názov>\target.lnk → \\localhost\C$), bez ukážkových diskov
$netLoc = Join-Path $env:APPDATA 'Microsoft\Windows\Network Shortcuts\Zdielane CI'
New-Item -ItemType Directory -Force -Path $netLoc | Out-Null
$lnk = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $netLoc 'target.lnk'))
$lnk.TargetPath = '\\localhost\C$'
$lnk.Save()
Shot '79-network-location'       'light' 'Fotky' '--section-order "network,favorites,cloud,places,removable,tags"'
Shot '80-this-pc-network-location' 'light' '' '' 'shell:MyComputerFolder'
# Koniec ľavého panela: Sieť (umiestnenia bez písmena, jednotky, Počítače v sieti naspodku), Kôš a pod ním Štítky
Shot '81-sidebar-bottom'          'light' 'Fotky' '--demo-drives --sidebar-end --section-order "favorites,cloud,places,removable,network"'
# Linux (WSL) pod Sieťou a nad Košom: v CI WSL nie je, preto sa distribúcie len zapíšu do registra (ako ich zapisuje WSL).
# Mimo CI sa do registra nesiaha a použijú sa skutočné distribúcie.
$lxss = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Lxss'
$lxssDemo = @()
if ($env:CI) {
    foreach ($distro in 'Ubuntu', 'Debian') {
        $key = "$lxss\{$([guid]::NewGuid())}"
        New-Item -Path $key -Force | Out-Null
        New-ItemProperty -Path $key -Name DistributionName -Value $distro | Out-Null
        New-ItemProperty -Path $key -Name State -Value 1 -PropertyType DWord | Out-Null
        $lxssDemo += $key
    }
}
Shot '95-linux-sidebar'           'light' 'Fotky' '--demo-drives --sidebar-end'
Shot '96-linux-place'             'light' '' '--sidebar-end' '\\wsl.localhost'
Shot '97-linux-place-icons-dark'  'dark'  '' '--sidebar-end --view icons' '\\wsl.localhost'
$lxssDemo | ForEach-Object { Remove-Item -Recurse -Force $_ -ErrorAction SilentlyContinue }
Remove-Item -Recurse -Force $netLoc -ErrorAction SilentlyContinue
# Vysunúť USB / odpojiť sieťovú jednotku (tlačidlo ⏏ a kontextové menu v ľavom paneli)
Shot '66-sidebar-eject'        'light' $logo '--demo-drives'
Shot '67-sidebar-eject-menu'   'light' $logo '--demo-drives --context-menu "sidebar:USB disk"'
Shot '68-sidebar-network-menu' 'dark'  $logo '--demo-drives --context-menu "sidebar:nav_objednavky"'
# Skok písaním názvu (skutočné stlačenia): „sk" → Školenia (bez diakritiky), v Zozname „zo" → Zoznam úloh.txt
Shot '69-type-select-columns'  'light' '' '--send-keys "type:sk"'
Shot '70-type-select-list'     'light' '' '--view list --send-keys "type:zo"'
# Obnovenie okien a kariet po reštarte: dve karty (aktívna Projekty) a druhé okno
Shot '71-restore-session'      'light' '' "--session `"$folder\Fotky|*$folder\Projekty;$folder\Hudba`""
# Prepínanie dialógov Otvoriť / Uložiť ako: iný proces otvorí systémový dialóg (WinForms → IFileDialog) v C:\Windows,
# Finder ukáže tlačidlo s ponukou (72-…-menu.png) a prepne dialóg do svojho priečinka ako Ctrl+G (72-….png, log .dialog.txt)
$dlgScript = Join-Path $env:TEMP 'finder-open-dialog.ps1'
Set-Content -Path $dlgScript -Encoding UTF8 -Value @'
Add-Type -AssemblyName System.Windows.Forms
[System.Windows.Forms.Application]::EnableVisualStyles()
$d = New-Object System.Windows.Forms.OpenFileDialog
$d.InitialDirectory = $env:WINDIR
$d.Title = 'Open (test)'
$d.FileName = 'dokument.txt'
[void]$d.ShowDialog()
'@
$dlg = Start-Process powershell -ArgumentList "-NoProfile -STA -ExecutionPolicy Bypass -File `"$dlgScript`"" -PassThru
Start-Sleep -Seconds 4
Shot '72-dialog-switch'        'light' 'Projekty' '--dialog-test'
if (-not $dlg.HasExited) { $dlg.Kill() }

# O aplikácii (dialóg v okne) a Kôš / Tento počítač vo Finderi
Shot '23-about'             'light' $logo '--about'
Shot '24-about-dark'        'dark'  $logo '--about'
Shot '163-about-sk'         'light' $logo '--about --lang sk'
Shot '160-about-de'         'light' $logo '--about --lang de'
Shot '161-about-he'         'dark'  $logo '--about --lang he'
Shot '162-licenses'         'light' $logo '--licenses'
Shot '25-this-pc'           'light' '' '' 'shell:MyComputerFolder'
# Do Koša dať pár ukážkových súborov (kópie mimo fixtures), aby nebol prázdny
try {
    Add-Type -AssemblyName Microsoft.VisualBasic
    foreach ($n in 'Starý návrh.txt', 'Zmluva - koncept.txt') {
        $tmp = Join-Path $env:TEMP $n
        Set-Content -Path $tmp -Value 'ukážka' -Encoding UTF8
        [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile($tmp, 'OnlyErrorDialogs', 'SendToRecycleBin')
    }
} catch { Write-Warning "Kôš: $_" }
Shot '26-recycle-bin'       'light' '' '--view list' 'shell:RecycleBinFolder'

# Quick Look: text (čierne okno v Parallels) a PDF cez preview handler Windows (ak ho runner má, napr. z Edge)
Shot '27-quicklook-text'      'light' 'Zoznam úloh.txt' '--quicklook'
$pdfDir = Join-Path $env:TEMP 'finder-pdf'
New-Item -ItemType Directory -Force -Path $pdfDir | Out-Null
$stream = "BT /F1 28 Tf 72 700 Td (Finder pre Windows) Tj 0 -40 Td /F1 16 Tf (Quick Look - nahlad PDF cez preview handler) Tj ET"
$objs = @(
  "<< /Type /Catalog /Pages 2 0 R >>",
  "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
  "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
  "<< /Length $($stream.Length) >>`nstream`n$stream`nendstream",
  "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"
)
$sb = New-Object System.Text.StringBuilder
[void]$sb.Append("%PDF-1.4`n")
$offsets = @()
for ($i = 0; $i -lt $objs.Count; $i++) {
  $offsets += $sb.Length
  [void]$sb.Append("$($i + 1) 0 obj`n$($objs[$i])`nendobj`n")
}
$xref = $sb.Length
[void]$sb.Append("xref`n0 $($objs.Count + 1)`n0000000000 65535 f `n")
foreach ($o in $offsets) { [void]$sb.Append(('{0:D10} 00000 n {1}' -f $o, "`n")) }
[void]$sb.Append("trailer`n<< /Size $($objs.Count + 1) /Root 1 0 R >>`nstartxref`n$xref`n%%EOF`n")
[System.IO.File]::WriteAllText((Join-Path $pdfDir 'Ukážka.pdf'), $sb.ToString(), [System.Text.Encoding]::ASCII)
Shot '28-quicklook-pdf'       'light' 'Ukážka.pdf' '--quicklook' $pdfDir
$html = '<!DOCTYPE html><html><head><meta charset="utf-8"><title>Ukážka</title></head><body style="font-family:Segoe UI;margin:40px"><h1 style="color:#0067c0">Finder pre Windows</h1><p>Quick Look ukazuje <b>vykreslenú stránku</b>, nie zdrojový kód.</p></body></html>'
[System.IO.File]::WriteAllText((Join-Path $pdfDir 'Stránka.html'), $html, (New-Object System.Text.UTF8Encoding $false))
Shot '30-quicklook-html'      'light' 'Stránka.html' '--quicklook' $pdfDir

# Výber viacerých položiek (Ctrl/Shift + klik): stĺpce vpravo zmiznú, náhľad ukáže počet
Shot '31-multi-select'        'light' 'Fotky|Hudba|Zoznam úloh.txt' ''
Shot '32-multi-select-list'   'dark'  'Fotky|Hudba|Zoznam úloh.txt' '--view list'

# Zoskupenie podľa druhu (stĺpce) a Zoznam s veľkosťami priečinkov
Shot '34-group-kind'          'light' 'Projekty\Finder pre Windows\logo.png' '--group Kind'
Shot '35-list-folder-sizes'   'light' '' '--view list --group Kind --folder-sizes'

# Možnosti zobrazenia (Ctrl+J): veľké ikony
Shot '36-icons-large'         'light' 'Projekty\Finder pre Windows' '--view icons --icon-size 128'

# Okno Informácie (Ctrl+I)
Shot '37-info'                'light' 'Projekty\Finder pre Windows\logo.png' '--info'
# Dokument Word: údaje z docProps (autor, naposledy uložil, uložené s časom, strany, čas úprav)
Shot '42-docx-preview'        'light' 'Projekty\Finder pre Windows\Špecifikácia.docx'
Shot '43-docx-info'           'light' 'Projekty\Finder pre Windows\Špecifikácia.docx' '--info'
Shot '45-menu-terminal'       'light' 'Projekty' '--context-menu "Otvoriť v termináli"'
Shot '46-menu-copy-to'        'light' 'Projekty\Finder pre Windows\Špecifikácia.docx' '--context-menu "Kopírovať do"'
Shot '47-menu-move-to-multi'  'dark'  'Fotky|Hudba|Zoznam úloh.txt' '--context-menu "Presunúť do"'
Shot '44-docx-info-en'        'dark'  'Projekty\Finder pre Windows\Špecifikácia.docx' '--info --lang en'

# Štýly vzhľadu (Nastavenia › Vzhľad): Fluent Mica, Finder hybrid, Kompaktný, každý svetlý aj tmavý
Shot '84-style-fluent'        'light' $logo '--style fluent'
Shot '85-style-fluent-dark'   'dark'  $logo '--style fluent'
Shot '86-style-hybrid'        'light' $logo '--style hybrid'
Shot '87-style-hybrid-dark'   'dark'  $logo '--style hybrid'
Shot '88-style-compact'       'light' 'Projekty\Finder pre Windows\Poznámky.md' '--style compact'
Shot '89-style-compact-dark'  'dark'  'Projekty\Finder pre Windows\Poznámky.md' '--style compact'
Shot '90-style-hybrid-list'   'light' $logo '--style hybrid --view list'
Shot '91-style-settings'      'light' $logo '--style hybrid --settings'

# Nastavenia (Finder namiesto Prieskumníka, história)
Shot '29-settings'            'light' $logo '--settings'

# Automatické aktualizácie (ukážka pripravenej verzie, nič sa nesťahuje): tlačidlo v lište a O aplikácii
Shot '92-update-button'       'light' $logo '--update-demo 1.0.999'
Shot '93-update-about'        'light' $logo '--update-demo 1.0.999 --about'
Shot '94-update-about-dark'   'dark'  $logo '--update-demo 1.0.999 --about --lang en'

# Dva panely vedľa seba (Ctrl+Shift+S)
Shot '100-dual'                'light' $logo '--dual Fotky --lang sk'
Shot '101-dual-dark'           'dark'  $logo '--dual . --dual-select "Zoznam úloh.txt"'
Shot '102-dual-he'             'light' $logo '--dual Fotky --lang he'
Shot '103-dual-hybrid'         'light' $logo '--dual Projekty --style hybrid'
Shot '104-dual-search'         'light' $logo '--dual Fotky --search "a"'
# Každý panel má vlastné zobrazenie
Shot '175-dual-list-icons'     'light' $logo '--view list --dual Projekty --dual-view icons --lang sk'
Shot '179-dual-empty-icons'    'light' $logo '--view list --dual Fotky --dual-view icons --lang sk'
Shot '176-dual-gallery-dark'   'dark'  $logo '--view gallery --dual . --dual-view list --dual-select "Zoznam úloh.txt" --lang sk'
Shot '177-dual-icons-he'       'light' $logo '--view icons --dual Projekty --dual-view columns --lang he'
# Druhý riadok lišty s ďalšími funkciami (dvojitá šípka vpravo)
Shot '107-more-bar'            'light' $logo '--more --lang sk'
Shot '108-more-bar-dual-dark'  'dark'  $logo '--shelf "Zoznam úloh.txt|Fotky" --more --dual Fotky --lang sk'
Shot '109-more-bar-hybrid'     'light' $logo '--more --style hybrid'
# Filter v priečinku (Ctrl+Shift+F): skutočné písanie, Enter do zoznamu, Esc filter zruší
Shot '112-filter'              'light' $logo '--more --filter o --lang sk'
Shot '113-filter-dual-dark'    'dark'  $logo '--dual Fotky --filter nic-take --lang sk'
Shot '114-filter-list-he'      'light' $logo '--view list --filter *.p* --lang he'
Shot '115-filter-keys'         'light' $logo '--send-keys "ctrl+shift+F type:poz enter esc"'
Shot '116-more-tools'          'light' $logo '--more --send-keys "tool:Actions tool:Archive tool:Shelf row:Zmluvy tool:Actions tool:Filter"'
# Čo zaberá miesto: súbory s veľkosťou, ale bez zápisu dát (SetLength)
$usage = Join-Path $env:TEMP 'finder-miesto\Projekty'
foreach ($f in @(@('Video\prezentacia.mp4', 1850MB), @('Video\Archiv\rozhovor.mov', 940MB), @('Fotky\Dovolenka\pano.tif', 310MB), @('Fotky\portret.png', 24MB),
                 @('Zalohy\zaloha-2026.zip', 1200MB), @('Dokumenty\Zmluva.pdf', 3MB), @('Dokumenty\Rozpocet.xlsx', 1MB), @('instalator.exe', 96MB), @('poznamky.txt', 4KB))) {
    $file = Join-Path $usage $f[0]
    New-Item -ItemType Directory -Force (Split-Path $file) | Out-Null
    $stream = [System.IO.File]::Create($file); $stream.SetLength([long]$f[1]); $stream.Dispose()
}
Shot '117-usage'            'light' '' '--usage folders --lang sk' $usage
Shot '118-usage-files-dark' 'dark'  '' '--usage files --lang sk' $usage
Shot '119-usage-he'         'light' '' '--usage folders --lang he' $usage
Remove-Item -Recurse -Force (Split-Path $usage)
# Duplikáty: tri rovnaké fotky a dve rovnaké zmluvy; pri „delete" idú kópie naozaj do Koša
$dup = Join-Path $env:TEMP 'finder-duplikaty\Dokumenty'
$random = New-Object System.Random 7
$made = Get-Date '2026-03-01'
foreach ($set in @(@(4800KB, 'Fotky\Dovolenka\more.jpg', 'Fotky\more - kópia.jpg', 'Stiahnuté\more (1).jpg'), @(620KB, 'Zmluvy\Zmluva.pdf', 'Stiahnuté\Zmluva.pdf'), @(620KB, 'Zmluvy\Dodatok.pdf'))) {
    $bytes = New-Object byte[] ([int]$set[0]); $random.NextBytes($bytes)
    foreach ($f in $set[1..($set.Count - 1)]) {
        $file = Join-Path $dup $f
        New-Item -ItemType Directory -Force (Split-Path $file) | Out-Null
        [System.IO.File]::WriteAllBytes($file, $bytes)
        $made = $made.AddDays(9); $item = Get-Item $file; $item.CreationTime = $made; $item.LastWriteTime = $made
    }
}
Shot '129-duplicates'         'light' '' '--duplicates list --lang sk' $dup
Shot '130-duplicates-dark'    'dark'  '' '--duplicates select --lang sk' $dup
Shot '131-duplicates-he'      'light' '' '--duplicates select --lang he' $dup
Shot '132-duplicates-delete'  'light' '' '--duplicates delete --lang sk' $dup
$left = (Get-ChildItem $dup -Recurse -File | ForEach-Object { $_.FullName.Substring($dup.Length + 1) } | Sort-Object) -join ', '
Write-Host "duplikáty, ostalo (má byť Fotky\Dovolenka\more.jpg, Zmluvy\Dodatok.pdf, Zmluvy\Zmluva.pdf): $left"
Remove-Item -Recurse -Force (Split-Path $dup)
# Porovnať priečinky; „--compare-copy" naozaj skopíruje chýbajúce
$cmp = Join-Path $env:TEMP 'finder-porovnanie'
foreach ($f in @(@('Projekty\Navrh.txt', 'a', 1), @('Zaloha\Navrh.txt', 'a', 1), @('Projekty\Rozpocet.txt', 'novy rozpocet', 9), @('Zaloha\Rozpocet.txt', 'stary', 2),
                 @('Projekty\Texty\Uvod.txt', 'uvod', 3), @('Zaloha\Texty\Uvod.txt', 'uvod po oprave', 7), @('Projekty\Texty\Zaver.txt', 'zaver', 5),
                 @('Projekty\Fotky\a.txt', 'a', 4), @('Zaloha\Stare\b.txt', 'b', 2), @('Zaloha\Poznamky.txt', 'p', 6))) {
    $file = Join-Path $cmp $f[0]
    New-Item -ItemType Directory -Force (Split-Path $file) | Out-Null
    Set-Content $file $f[1]; (Get-Item $file).LastWriteTime = (Get-Date '2026-05-01').AddDays($f[2])
}
$cmpRight = "--compare `"$(Join-Path $cmp 'Zaloha')`""
Shot '133-compare'       'light' '' "$cmpRight --lang sk" (Join-Path $cmp 'Projekty')
Shot '134-compare-dark'  'dark'  '' "$cmpRight --lang de" (Join-Path $cmp 'Projekty')
Shot '135-compare-he'    'light' '' "$cmpRight --lang he" (Join-Path $cmp 'Projekty')
Shot '136-compare-copy'  'light' '' "$cmpRight --compare-copy --lang sk" (Join-Path $cmp 'Projekty')
$right = (Get-ChildItem (Join-Path $cmp 'Zaloha') -Recurse -File | ForEach-Object { $_.FullName.Substring($cmp.Length + 1) } | Sort-Object) -join ', '
Write-Host "porovnanie, v Zaloha (má pribudnúť Fotky\a.txt a Texty\Zaver.txt): $right; Rozpocet: $(Get-Content (Join-Path $cmp 'Zaloha\Rozpocet.txt'))"
Remove-Item -Recurse -Force $cmp
# Plochy: ponuka a skutočné prepnutie kariet (výsledok v logu keys), Ctrl+Shift+T vráti pôvodné karty ako okno
$spaces = "--more --workspaces `"Domáce účty=$folder\Projekty|*$folder\Fotky|$folder\Hudba;Fotky z dovolenky=$folder\Fotky|$folder\Projekty`""
Shot '137-workspaces-menu'    'light' $logo "$spaces --lang sk --context-menu tool:Plochy"
Shot '138-workspaces-menu-he' 'dark'  $logo "$spaces --lang he --context-menu `"tool:סביבות עבודה`""
Shot '139-workspaces-switch'  'light' $logo "$spaces --tabs 2 --lang sk --send-keys `"workspace:Domáce_účty`""
# Farba a symbol priečinka
$styles = '--folder-styles "Fotky=#E57BB0,📷|Hudba=#A077DB,🎵|Projekty=#4F9BE8,★|Školenia=#5DB56B,🎓|Účtovníctvo=,💰"'
Shot '157-folder-style'       'light' 'Projekty' "$styles --lang sk"
Shot '158-folder-style-menu'  'light' 'Projekty' "$styles --lang sk --context-menu `"Farba a symbol`""
Shot '159-folder-style-icons' 'dark'  'Hudba' "$styles --lang he --view icons"
# Paleta príkazov, premenovanie, kontrolný súčet
Shot '151-palette'          'light' $logo '--remote-dialog palette --lang sk'
Shot '152-palette-he'       'dark'  $logo '--remote-dialog palette --lang he'
Shot '153-palette-keys'     'light' $logo '--lang sk --send-keys "ctrl+shift+P type:dva_pan enter"'
Shot '154-rename-regex'     'light' $logo '--remote-dialog rename-regex --lang sk'
Shot '155-rename-date'      'dark'  $logo '--remote-dialog rename-date --lang sk'
Shot '156-info-checksum'    'light' $logo '--remote-dialog checksum --lang sk'
Shot '110-more-bar-de'         'light' $logo '--more --lang de'
# Skutočná klávesnica a myš: zapnúť, Tab, klik do druhého panela, kopírovať, presunúť, vrátiť, vypnúť.
$dualDir = Join-Path $env:TEMP 'finder-dva-panely'
Remove-Item $dualDir -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path (Join-Path $dualDir 'A'), (Join-Path $dualDir 'B') | Out-Null
'a' | Set-Content (Join-Path $dualDir 'A\kopia.txt'); 'b' | Set-Content (Join-Path $dualDir 'B\presun.txt')
Shot '105-dual-keys' 'light' 'kopia.txt' "--dual `"$(Join-Path $dualDir 'B')`" --send-keys `"pane:copy tab tab row:presun.txt pane:move`"" (Join-Path $dualDir 'A')
$dualFiles = (Get-ChildItem $dualDir -Recurse -File | ForEach-Object { $_.FullName.Substring($dualDir.Length + 1) } | Sort-Object) -join ', '
Write-Host "dva panely, súbory po teste (má byť A\kopia.txt, A\presun.txt, B\kopia.txt): $dualFiles"
Shot '106-dual-toggle' 'light' $logo '--send-keys "ctrl+shift+S tab ctrl+shift+S"'
# Rôzne zobrazenia: kópia ide do zobrazeného priečinka (A), nie do vybraného podpriečinka; po vojdení (Enter) do Pod. Potom prepínanie a vypnutie.
$viewDir = Join-Path $env:TEMP 'finder-dva-zobrazenia'
Remove-Item $viewDir -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path (Join-Path $viewDir 'A\Pod'), (Join-Path $viewDir 'B') | Out-Null
'b' | Set-Content (Join-Path $viewDir 'B\b.txt')
Shot '178-dual-views-keys' 'light' '' "--view list --dual `"$(Join-Path $viewDir 'B')`" --dual-view icons --send-keys `"row:Pod row:b.txt pane:copy tab enter row:b.txt pane:copy view:gallery tab view:columns ctrl+shift+S ctrl+shift+S tab`"" (Join-Path $viewDir 'A')
$viewFiles = (Get-ChildItem $viewDir -Recurse -File | ForEach-Object { $_.FullName.Substring($viewDir.Length + 1) } | Sort-Object) -join ', '
Write-Host "dva zobrazenia, súbory po teste (má byť A\b.txt, A\Pod\b.txt, B\b.txt): $viewFiles"
# Zavretá karta s dvoma panelmi sa vráti aj s druhým panelom (posledný riadok keys: panes=2)
Shot '111-dual-reopen' 'light' $logo '--send-keys "ctrl+T ctrl+shift+S ctrl+W ctrl+shift+T"'

# Zásobník súborov: súbory z rôznych priečinkov naspodku ľavého panela
$shelf = '--shelf "Zoznam úloh.txt|Fotky|Projekty\Finder pre Windows\logo.png|Projekty\Finder pre Windows\Poznámky.md"'
# V základe skrytý (len počet pri tlačidle), otvára ho tlačidlo; prázdny otvorený ukáže návod
Shot '118-shelf-closed'        'light' $logo "$shelf --more --lang sk"
Shot '119-shelf-empty-open'    'light' $logo '--shelf-open --more --lang sk'
Shot '128-shelf-toggle'        'light' $logo "$shelf --more --send-keys `"tool:Shelf tool:Shelf tool:Shelf`""
$shelf += ' --shelf-open'
Shot '120-shelf'               'light' $logo "$shelf --more --lang sk"
Shot '121-shelf-dark'          'dark'  $logo "$shelf --style hybrid"
Shot '122-shelf-he'            'light' $logo "$shelf --lang he"
Shot '123-shelf-de-compact'    'light' $logo "$shelf --lang de --style compact"
Shot '124-shelf-menu-add'      'light' $logo '--context-menu "Pridať do zásobníka"'
# Skutočný presun zo zásobníka: dva súbory s rovnakým názvom z A a B do Ciel, potom Späť a Opakovať, kópia (výsledok v logu keys)
$shelfDir = Join-Path $env:TEMP 'finder-shelf'
Remove-Item -Recurse -Force $shelfDir -ErrorAction SilentlyContinue
foreach ($d in 'A', 'B', 'Ciel') { New-Item -ItemType Directory -Force -Path (Join-Path $shelfDir $d) | Out-Null }
foreach ($d in 'A', 'B') { Set-Content -Path (Join-Path $shelfDir "$d\foto.txt") -Value $d -Encoding UTF8 }
$shelfTest = '--shelf "A\foto.txt|B\foto.txt" --shelf-open --send-keys'
Shot '125-shelf-move-undo-redo' 'light' 'Ciel' "$shelfTest `"click:ShelfMoveButton ctrl+Z ctrl+Y ctrl+Z`"" $shelfDir
Get-ChildItem -Recurse -File $shelfDir | ForEach-Object { Write-Host "  po Späť: $($_.FullName) = $(Get-Content $_.FullName)" }
Shot '126-shelf-copy-undo-redo' 'light' 'Ciel' "$shelfTest `"click:ShelfCopyButton ctrl+Z ctrl+Y`"" $shelfDir
Get-ChildItem -Recurse -File $shelfDir | ForEach-Object { Write-Host "  po kópii: $($_.FullName) = $(Get-Content $_.FullName)" }
Remove-Item -Recurse -Force $shelfDir -ErrorAction SilentlyContinue
# Zavretá karta späť (Ctrl+Shift+T) a pridanie do zásobníka (Ctrl+Shift+A)
Shot '127-reopen-tab-add-shelf' 'light' 'Projekty' '--send-keys "ctrl+T ctrl+W ctrl+shift+T ctrl+shift+A"'

# Servery SFTP / FTPS / FTP: okná, ľavý panel (vymyslené servery) a skutočné priečinky zo skúšobného servera v CI
Shot '140-server-connect'      'light' $logo '--remote-dialog connect'
Shot '141-server-connect-he'   'dark'  $logo '--remote-dialog connect --lang he'
Shot '142-server-login'        'light' $logo '--remote-dialog login'
Shot '143-server-transfer'     'dark'  $logo '--remote-dialog transfer'
Shot '144-server-sidebar-menu' 'light' 'Fotky' '--demo-drives --context-menu "sidebar:Firemný web"'
if ($env:FINDER_TEST_REMOTE) {
    $env:FINDER_REMOTE_PASSWORD = 'skuska'
    $port = [int]$env:FINDER_TEST_REMOTE
    Shot '145-sftp-columns'    'light' $logo '' "sftp://skuska@127.0.0.1:$port/"
    Shot '146-ftps-list'       'dark'  'Projekty' '--view list' "ftps://skuska@127.0.0.1:$($port + 2)/"
    Shot '147-ftp-menu'        'light' 'Zoznam úloh.txt' '--context-menu "Kopírovať do"' "ftp://skuska@127.0.0.1:$($port + 1)/"
    Shot '173-webdav-connect'  'light' $logo '--remote-dialog connect-webdav --lang sk'
    Shot '174-webdavs-columns' 'light' $logo '' "davs://skuska@127.0.0.1:$($port + 4)/"
    # Skutočné klávesy: kópia súboru vedľa originálu, potom nový priečinok s premenovaním. Mení súbory na serveri, preto posledné.
    Shot '148-sftp-copy-paste' 'light' 'Zoznam úloh.txt' '--send-keys "ctrl+C ctrl+V"' "sftp://skuska@127.0.0.1:$port/"
    Shot '149-sftp-new-folder' 'light' 'Zoznam úloh.txt' '--send-keys "ctrl+shift+N type:web enter"' "sftp://skuska@127.0.0.1:$port/"
    # Dva panely: zo servera do počítača (kópia), potom z počítača na server (presun)
    $serverPane = Join-Path $env:TEMP 'finder-server-panel'
    Remove-Item $serverPane -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force -Path $serverPane | Out-Null
    'x' | Set-Content (Join-Path $serverPane 'na-server.txt')
    Shot '150-dual-sftp' 'light' 'Zoznam úloh.txt' "--more --dual `"$serverPane`" --send-keys `"pane:copy row:na-server.txt pane:move`"" "sftp://skuska@127.0.0.1:$port/"
    Write-Host "server a počítač, súbory v počítači po teste (má byť len Zoznam úloh.txt): $((Get-ChildItem $serverPane -File).Name -join ', ')"
}

# Hľadanie cez Everything (len v CI, na počítači používateľa sa nič neinštaluje): v stave má byť „· Everything"
if ($env:CI) {
    choco install everything -y --no-progress | Select-Object -Last 3 | ForEach-Object { Write-Host "  $_" }
    $everything = "$env:ProgramFiles\Everything\Everything.exe"
    if (Test-Path $everything) {
        Start-Process $everything -ArgumentList '-startup'
        Start-Sleep 15
        Shot '170-everything'          'light' '' '--search "logo"'
        Shot '171-everything-disk'     'dark'  '' '--search "poznamky"' "$((Get-Item $root).PSDrive.Name):\\"
        Shot '172-everything-settings' 'light' '' '--settings'
        Start-Process $everything -ArgumentList '-exit' -Wait
    } else { Write-Warning 'Everything sa nepodarilo nainštalovať' }
}

# ZIP ako priečinok (archív sa vytvorí mimo ukážkových súborov)
$zip = Join-Path $out 'Ukážka.zip'
Compress-Archive -Path (Join-Path $folder 'Projekty') -DestinationPath $zip -Force
Shot '20-zip-folder'          'light' 'Projekty\Finder pre Windows\logo.png' '--view columns' $zip
Remove-Item $zip

# Archívy 7z, RAR a TAR ako priečinok (skutočné vzorky z testov) a ponuka Komprimovať inak
$samples = Join-Path $root 'tests/Finder.Core.Tests/Archives'
$archives = Join-Path $env:TEMP 'Archívy'
New-Item -ItemType Directory -Force -Path $archives | Out-Null
Copy-Item (Join-Path $samples 'plain.7z') (Join-Path $archives 'Fotky z leta.7z') -Force
Copy-Item (Join-Path $samples 'rar5-subdirs.rar') (Join-Path $archives 'Podklady.rar') -Force
Copy-Item (Join-Path $samples 'plain.tar.gz') (Join-Path $archives 'Záloha.tar.gz') -Force
Shot '98-archive-7z'          'light' 'Fotky\čítaj.txt' '' (Join-Path $archives 'Fotky z leta.7z')
Shot '99-archive-rar'         'dark'  'sub\dir1\file1.txt' '' (Join-Path $archives 'Podklady.rar')
Shot '100-menu-pack'          'light' 'Záloha.tar.gz' '--context-menu "Komprimovať inak"' $archives
Remove-Item $archives -Recurse

# Rýchle akcie s obrázkami: test kodekov Windows (výsledok v logu „images: …" a 101-*.images.txt) a ponuka
$images = Join-Path $env:TEMP 'Obrázky'
New-Item -ItemType Directory -Force -Path $images | Out-Null
Copy-Item (Join-Path $root 'tests/Finder.Core.Tests/Images/otocena.heic') (Join-Path $images 'iPhone.heic') -Force
Shot '101-image-test'         'light' '' "--view icons --image-test `"$images`"" $images
Shot '102-menu-quick-actions' 'light' 'Pláž.jpg' '--context-menu "Rýchle akcie"' $images
Shot '103-menu-quick-multi'   'dark'  'Diagram.png|Pláž.jpg' '--context-menu "Rýchle akcie"' $images
Shot '104-heic-preview'       'light' 'iPhone.heic' '' $images
Shot '105-heic-quicklook'     'dark'  'iPhone.heic' '--quicklook' $images
Remove-Item $images -Recurse
