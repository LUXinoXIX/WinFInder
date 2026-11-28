# Spustí aplikáciu. Ak PowerShell blokuje skripty, použi run.cmd.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Error 'Chyba: .NET SDK nie je nainštalovaný. Nainštaluj .NET 10 SDK: https://dotnet.microsoft.com/download'
}

dotnet run --project src/Finder.App.Wpf/Finder.App.Wpf.csproj -c Release
