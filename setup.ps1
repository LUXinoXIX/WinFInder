# Vytvorí riešenie (ak chýba), pridá projekty a spustí testy. Spusti v koreňovom priečinku repozitára.
# Ak PowerShell blokuje skripty, použi setup.cmd.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Error 'Chyba: .NET SDK nie je nainštalovaný. Nainštaluj .NET 10 SDK: https://dotnet.microsoft.com/download'
}

if (-not ((Test-Path 'FinderForWindows.sln') -or (Test-Path 'FinderForWindows.slnx'))) {
    dotnet new sln -n FinderForWindows
    dotnet sln add src/Finder.Core/Finder.Core.csproj
    dotnet sln add src/Finder.Remote/Finder.Remote.csproj
    dotnet sln add src/Finder.Shell/Finder.Shell.csproj
    dotnet sln add tests/Finder.Core.Tests/Finder.Core.Tests.csproj
}

try { dotnet sln add src/Finder.App.Wpf/Finder.App.Wpf.csproj 2>$null | Out-Null } catch { }

dotnet test
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host 'Hotovo.'
