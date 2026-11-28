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
    $p = Start-Process -FilePath $exe.FullName -ArgumentList $argString -PassThru
    if (-not $p.WaitForExit(60000)) {
        $p.Kill()
        Write-Warning "${name}: aplikácia sa neukončila do 60 s"
    }
    if (Test-Path $png) { Write-Host "OK  $png" } else { Write-Warning "${name}: screenshot sa nevytvoril" }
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

# Ukážky vzhľadu na schválenie (ľavý panel a karty)
Shot '14-sidebar-blue'        'light' $logo '--sidebar blue --tabs 2 --tab-style accent'
Shot '15-sidebar-blue-dark'   'dark'  $logo '--sidebar blue --tabs 2 --tab-style accent'
Shot '16-tabs-dark-bar'       'light' $logo '--tabs 8 --tab-style dark'
Shot '17-tabs-both'           'light' $logo '--tabs 3 --tab-style both --sidebar gray-blue'

# Zoradenie podľa dátumu: ukážkovým položkám sa nastavia rôzne dátumy (oddeľovače Dnes, Včera, …)
$dates = @{ 'Fotky' = -1; 'Hudba' = -3; 'Školenia' = -12; 'Účtovníctvo' = -75; 'Zoznam úloh.txt' = -420 }
foreach ($name in $dates.Keys) {
    $item = Get-Item -LiteralPath (Join-Path $folder $name)
    $item.LastWriteTime = (Get-Date).AddDays($dates[$name])
}
Shot '18-sort-date-columns'   'light' 'Projekty' '--sort-date'
Shot '19-sort-date-list'      'dark'  '' '--sort-date --view list'

# Disky v paneli: Tento počítač / Sieť / Vysúvateľné médiá (ukážkové jednotky)
Shot '21-sidebar-drives'      'light' $logo '--demo-drives --favorite Projekty --favorite "Projekty\Finder pre Windows"'
Shot '22-sidebar-drives-blue' 'dark'  $logo '--demo-drives --sidebar blue'

# O aplikácii (dialóg v okne) a Kôš / Tento počítač vo Finderi
Shot '23-about'             'light' $logo '--about'
Shot '24-about-dark'        'dark'  $logo '--about'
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

# ZIP ako priečinok (archív sa vytvorí mimo ukážkových súborov)
$zip = Join-Path $out 'Ukážka.zip'
Compress-Archive -Path (Join-Path $folder 'Projekty') -DestinationPath $zip -Force
Shot '20-zip-folder'          'light' 'Projekty\Finder pre Windows\logo.png' '--view columns' $zip
Remove-Item $zip
