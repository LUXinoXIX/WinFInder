# Zostaví inštalátor Finder pre Windows (Inno Setup 6): publikuje FinderForWindows.exe, pridá „Vrátiť Prieskumníka.cmd"
# a spustí ISCC. Výsledok: artifacts\installer\FinderForWindows-Setup-<verzia>.exe
# Inno Setup: https://jrsoftware.org/isdl.php (alebo: winget install JRSoftware.InnoSetup)
# -UpdateFeed: adresa automatických aktualizácií (GitHub Release latest-build); bez nej sa Finder sám neaktualizuje.
param([string]$Version = "1.0.0", [string]$UpdateFeed = "")
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

$app = Join-Path $PSScriptRoot "artifacts\app"
Write-Host "Publikujem aplikaciu ($Version)..."
dotnet publish src\Finder.App.Wpf\Finder.App.Wpf.csproj -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:Version=$Version "-p:UpdateFeed=$UpdateFeed" -o $app
if ($LASTEXITCODE -ne 0) { exit 1 }

Write-Host "Ukladam zachranny skript..."
$p = Start-Process -FilePath (Join-Path $app "FinderForWindows.exe") -ArgumentList "--write-restore-script `"$app`"" -Wait -PassThru
if ($p.ExitCode -ne 0 -or -not (Test-Path (Join-Path $app "Vrátiť Prieskumníka.cmd"))) { Write-Error "Zachranny skript sa nevytvoril." }

$iscc = @(
    (Get-Command iscc.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source),
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $iscc) { Write-Error "Inno Setup 6 nie je nainstalovany: winget install JRSoftware.InnoSetup" }

Write-Host "Zostavujem instalator..."
& $iscc "/DAppVersion=$Version" "/DSourceDir=$app" "/DOutputDir=$(Join-Path $PSScriptRoot 'artifacts\installer')" installer\FinderForWindows.iss
if ($LASTEXITCODE -ne 0) { exit 1 }
Write-Host "Hotovo: artifacts\installer"
