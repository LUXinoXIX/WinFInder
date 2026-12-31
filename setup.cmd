@echo off
setlocal
cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 (
  echo Chyba: .NET SDK nie je nainstalovany. Nainstaluj .NET 10 SDK: https://dotnet.microsoft.com/download
  exit /b 1
)

if not exist FinderForWindows.sln if not exist FinderForWindows.slnx (
  echo Vytvaram riesenie...
  dotnet new sln -n FinderForWindows || exit /b 1
  dotnet sln add src\Finder.Core\Finder.Core.csproj || exit /b 1
  dotnet sln add src\Finder.Remote\Finder.Remote.csproj || exit /b 1
  dotnet sln add src\Finder.Shell\Finder.Shell.csproj || exit /b 1
  dotnet sln add tests\Finder.Core.Tests\Finder.Core.Tests.csproj || exit /b 1
)
dotnet sln add src\Finder.App.Wpf\Finder.App.Wpf.csproj >nul 2>nul

echo Spustam testy...
dotnet test || exit /b 1
echo Hotovo.
