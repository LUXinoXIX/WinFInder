# Anonymné screenshoty na prezentáciu: ukážkové súbory v C:\Dokumenty, meno používateľa „DEMO",
# ukážkové disky, cloud a sieť s vymyslenými názvami. Výstup: artifacts/screenshots/prezentacia/*.png
# Použitie: build.cmd, potom tools\presentation\presentation-shots.cmd. V CI beží po bežných screenshotoch.
param([string]$Configuration = 'Release')
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent

$exe = Get-ChildItem -Path (Join-Path $root "src/Finder.App.Wpf/bin/$Configuration") -Filter 'FinderForWindows.exe' -Recurse |
       Select-Object -First 1
if (-not $exe) { Write-Error 'FinderForWindows.exe sa nenašiel. Najprv zostav aplikáciu (build.cmd).' }

$out = Join-Path $root 'artifacts/screenshots/prezentacia'
New-Item -ItemType Directory -Force -Path $out | Out-Null

# Ukážkové súbory na krátkej ceste (v stavovom riadku nie je cesta k repozitáru ani meno účtu)
$folder = 'C:\Dokumenty'
if (Test-Path $folder) { Remove-Item -Recurse -Force $folder }
Copy-Item -Recurse (Join-Path $root 'tests/fixtures/Dokumenty') $folder
Copy-Item (Join-Path $PSScriptRoot 'Fotky\*') (Join-Path $folder 'Fotky')
Get-ChildItem -Recurse -Force $folder -Filter '.gitkeep' | Where-Object { $_.Directory.Name -eq 'Fotky' } | Remove-Item -Force
# Krajší obsah ukážkových súborov (len v kópii) a skutočné PDF namiesto zástupného
$utf8 = New-Object System.Text.UTF8Encoding $false
[System.IO.File]::WriteAllText((Join-Path $folder 'Zoznam úloh.txt'), "Zoznam úloh`r`n`r`n[x] Pripraviť podklady na poradu`r`n[x] Poslať ponuku klientovi`r`n[ ] Skontrolovať faktúry za november`r`n[ ] Objednať nové tonery`r`n[ ] Zálohovať fotky z výletu`r`n", $utf8)
[System.IO.File]::WriteAllText((Join-Path $folder 'Projekty\Finder pre Windows\Poznámky.md'), "# Poznámky z porady`r`n`r`n## Rozhodnuté`r`n- Stĺpcové zobrazenie ako predvolené`r`n- Quick Look na medzerník`r`n- Karty a štítky ako vo Finderi`r`n`r`n## Ďalšie kroky`r`n1. Otestovať na Windows 11`r`n2. Pripraviť prezentáciu`r`n", $utf8)
function New-Pdf([string]$path, [string]$title, [string]$line) {
    $stream = "BT /F1 30 Tf 72 690 Td ($title) Tj 0 -44 Td /F1 16 Tf ($line) Tj 0 -28 Td (Stlpce, Quick Look, karty, stitky, cloud a siet.) Tj ET 0.0 0.4 0.75 rg 72 520 468 6 re f"
    $objs = @("<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
      "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
      "<< /Length $($stream.Length) >>`nstream`n$stream`nendstream", "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.Append("%PDF-1.4`n"); $offsets = @()
    for ($i = 0; $i -lt $objs.Count; $i++) { $offsets += $sb.Length; [void]$sb.Append("$($i + 1) 0 obj`n$($objs[$i])`nendobj`n") }
    $xref = $sb.Length
    [void]$sb.Append("xref`n0 $($objs.Count + 1)`n0000000000 65535 f `n")
    foreach ($o in $offsets) { [void]$sb.Append(('{0:D10} 00000 n {1}' -f $o, "`n")) }
    [void]$sb.Append("trailer`n<< /Size $($objs.Count + 1) /Root 1 0 R >>`nstartxref`n$xref`n%%EOF`n")
    [System.IO.File]::WriteAllText($path, $sb.ToString(), [System.Text.Encoding]::ASCII)
}
New-Pdf (Join-Path $folder 'Projekty\Finder pre Windows\Architektúra.pdf') 'Finder pre Windows' 'Architektura aplikacie - prehlad'
try { Clear-RecycleBin -Force -ErrorAction SilentlyContinue } catch { }

$dates = @{ 'Fotky' = -1; 'Hudba' = -3; 'Školenia' = -12; 'Účtovníctvo' = -75; 'Zoznam úloh.txt' = -420 }
foreach ($name in $dates.Keys) { (Get-Item -LiteralPath (Join-Path $folder $name)).LastWriteTime = (Get-Date).AddDays($dates[$name]) }

$common = '--lang sk --user-name demo'
function Shot([string]$name, [string]$theme, [string]$select, [string]$extra = '', [string]$open = $folder) {
    $png = Join-Path $out "$name.png"
    $argString = "--open `"$open`" --theme $theme --screenshot `"$png`" $common"
    if ($select) { $argString += " --select `"$select`"" }
    if ($extra) { $argString += " $extra" }
    $err = Join-Path $env:TEMP "p-$name.stderr.txt"
    $p = Start-Process -FilePath $exe.FullName -ArgumentList $argString -PassThru -RedirectStandardError $err
    if (-not $p.WaitForExit(60000)) { $p.Kill(); Write-Warning "${name}: aplikácia sa neukončila do 60 s" }
    if (Test-Path $png) { Write-Host "OK  $png" } else { Write-Warning "${name}: screenshot sa nevytvoril" }
    if ((Test-Path $err) -and (Get-Item $err).Length -gt 0) { Get-Content $err | Select-Object -First 20 | ForEach-Object { Write-Host "  [$name] $_" } }
}

$logo = 'Projekty\Finder pre Windows\logo.png'
$drives = "--demo-drives --demo-root `"$folder`""
$tags = '--tag "Projekty\Finder pre Windows\logo.png=Červená" --tag "Projekty\Finder pre Windows\logo.png=Modrá" --tag "Projekty=Zelená" --tag "Projekty\Finder pre Windows\Poznámky.md=Žltá" --tag "Fotky=Oranžová"'

# Zobrazenia
Shot '01-stlpce'               'light' $logo $drives
Shot '02-stlpce-tmave'         'dark'  $logo $drives
Shot '03-zoznam'               'light' '' "$drives --view list --folder-sizes"
Shot '04-ikony'                'light' 'Fotky\Hory.jpg' "$drives --view icons --icon-size 128"
Shot '05-galeria'              'dark'  'Fotky\Jazero.jpg' "$drives --view gallery"
Shot '06-zoskupenie-datum'     'light' '' "$drives --sort-date --view list"
# Karty, štítky, hľadanie
Shot '07-karty-stitky'         'light' $logo "$drives --tabs 3 --tab-style both $tags"
Shot '08-hladanie'             'light' $logo "$drives --search `"a`""
Shot '09-hladanie-v-obsahu'    'dark'  '' "$drives --search `"Ukážkový`" --search-contents"
# Náhľad a Quick Look
Shot '10-nahlad-text'          'light' 'Projekty\Finder pre Windows\Poznámky.md' $drives
Shot '11-nahlad-foto'          'light' 'Fotky\Západ slnka.jpg' $drives
Shot '12-quicklook-foto'       'light' 'Fotky\Hory.jpg' '--quicklook'
Shot '13-quicklook-text'       'light' 'Zoznam úloh.txt' '--quicklook'
Shot '14-quicklook-pdf'        'light' 'Projekty\Finder pre Windows\Architektúra.pdf' '--quicklook'
Shot '15-word-udaje'           'light' 'Projekty\Finder pre Windows\Špecifikácia.docx' $drives
Shot '16-informacie'           'light' $logo "$drives --info"
Shot '17-viac-poloziek'        'light' 'Fotky|Hudba|Zoznam úloh.txt' $drives
# Ľavý panel: sekcie, cloud, disky, sieť
Shot '18-panel-cloud'          'light' 'Fotky' $drives
Shot '19-panel-cloud-menu'     'dark'  'Fotky' "$drives --context-menu `"sidebar:Synology Drive`""
Shot '20-panel-poradie-sekcii' 'light' 'Fotky' "$drives --section-order `"removable,network,favorites,places,cloud,tags`""
Shot '21-panel-spodok'         'light' 'Fotky' "$drives --sidebar-end --section-order `"favorites,cloud,places,removable,network`""
Shot '22-panel-vysunut'        'light' $logo "$drives --context-menu `"sidebar:USB disk`""
Shot '23-sietova-jednotka'     'light' $logo "$drives --tooltip `"\\nas.firma.local\objednavky`""
# Tento počítač a sieť
Shot '24-tento-pocitac'        'light' '' "$drives --view icons" 'shell:MyComputerFolder'
Shot '25-tento-pocitac-skupiny' 'light' 'objednavky (T:)' $drives 'shell:MyComputerFolder'
Shot '26-tento-pocitac-tmave'  'dark'  '' "$drives --view list" 'shell:MyComputerFolder'
Shot '27-siet-zariadenia'      'light' 'MacBook-Pro' $drives 'shell:NetworkPlacesFolder'
Shot '28-siet-ikony'           'dark'  '' "$drives --view icons" 'shell:NetworkPlacesFolder'
# Kontextové menu
Shot '29-menu-kopirovat-do'    'light' 'Projekty\Finder pre Windows\Špecifikácia.docx' "$drives --context-menu `"Kopírovať do`""
Shot '30-menu-terminal'        'light' 'Projekty' "$drives --context-menu `"Otvoriť v termináli`""
# Kôš (ukážkové súbory zmazané z C:\Dokumenty, nie z profilu)
try {
    Add-Type -AssemblyName Microsoft.VisualBasic
    foreach ($n in 'Starý návrh.txt', 'Zmluva - koncept.txt', 'Cenník 2025.txt') {
        $tmp = Join-Path $folder $n
        Set-Content -Path $tmp -Value 'ukážka' -Encoding UTF8
        [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile($tmp, 'OnlyErrorDialogs', 'SendToRecycleBin')
    }
} catch { Write-Warning "Kôš: $_" }
Shot '31-kos'                  'light' '' "$drives --view list" 'shell:RecycleBinFolder'
# ZIP ako priečinok
New-Item -ItemType Directory -Force -Path 'C:\Archiv' | Out-Null
$zip = 'C:\Archiv\Projekty.zip'
Compress-Archive -Path (Join-Path $folder 'Projekty') -DestinationPath $zip -Force
Shot '32-zip'                  'light' 'Projekty\Finder pre Windows\logo.png' $drives $zip
Remove-Item $zip
# Nastavenia a O aplikácii
Shot '33-nastavenia'           'light' $logo "$drives --settings"
Shot '34-o-aplikacii'          'dark'  $logo "$drives --about"
# Jazyky (EN, DE, arabčina a hebrejčina sprava doľava)
$common = '--user-name demo'
Shot '35-jazyk-en'             'light' $logo "$drives --lang en"
Shot '36-jazyk-de'             'dark'  $logo "$drives --lang de --tabs 2"
Shot '37-jazyk-ar'             'light' $logo "$drives --lang ar"
Shot '38-jazyk-he-nastavenia'  'light' $logo "$drives --lang he --settings"
Shot '39-jazyk-pl-zoznam'      'light' $logo "$drives --lang pl --view list"
