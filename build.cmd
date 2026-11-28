@echo off
setlocal
cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 (
  echo Chyba: .NET SDK nie je nainstalovany. Nainstaluj .NET 10 SDK: https://dotnet.microsoft.com/download
  exit /b 1
)

echo Zostavujem aplikaciu...
dotnet build src\Finder.App.Wpf\Finder.App.Wpf.csproj -c Release || exit /b 1
echo Spustam testy...
dotnet test tests\Finder.Core.Tests\Finder.Core.Tests.csproj -c Release || exit /b 1
echo Zostavenie a testy presli v poriadku.
