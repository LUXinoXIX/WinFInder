@echo off
setlocal
cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 (
  echo Chyba: .NET SDK nie je nainstalovany. Nainstaluj .NET 10 SDK: https://dotnet.microsoft.com/download
  exit /b 1
)

dotnet run --project src\Finder.App.Wpf\Finder.App.Wpf.csproj -c Release
