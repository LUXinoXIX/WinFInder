# Zostaví aplikáciu a spustí testy. Ak PowerShell blokuje skripty, použi build.cmd.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Error 'Chyba: .NET SDK nie je nainštalovaný. Nainštaluj .NET 10 SDK: https://dotnet.microsoft.com/download'
}

dotnet build src/Finder.App.Wpf/Finder.App.Wpf.csproj -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
dotnet test tests/Finder.Core.Tests/Finder.Core.Tests.csproj -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host 'Zostavenie a testy prebehli v poriadku.'
