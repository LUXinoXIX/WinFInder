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
$folder = Join-Path $root 'tests/fixtures/Dokumenty/Projekty/Finder pre Windows'

function Shot([string]$name, [string]$theme, [string]$select) {
    $png = Join-Path $out "$name.png"
    $argString = "--open `"$folder`" --theme $theme --screenshot `"$png`""
    if ($select) { $argString += " --select `"$select`"" }
    $p = Start-Process -FilePath $exe.FullName -ArgumentList $argString -PassThru
    if (-not $p.WaitForExit(60000)) {
        $p.Kill()
        Write-Warning "${name}: aplikácia sa neukončila do 60 s"
    }
    if (Test-Path $png) { Write-Host "OK  $png" } else { Write-Warning "${name}: screenshot sa nevytvoril" }
}

Shot 'light-columns' 'light' 'logo.png'
Shot 'dark-columns'  'dark'  'logo.png'
