@echo off
setlocal
cd /d "%~dp0"

where git >nul 2>nul
if errorlevel 1 (
  echo Chyba: git nie je nainstalovany. Stiahni ho z https://git-scm.com/download/win
  exit /b 1
)

if not exist .git (
  git init -b main || exit /b 1
  git add -A || exit /b 1
  git commit -m "Initial commit: Finder pre Windows" || exit /b 1
)

where gh >nul 2>nul
if errorlevel 1 (
  echo.
  echo GitHub CLI gh nie je nainstalovane, postup rucne:
  echo   1. Na github.com vytvor prazdny repozitar FinderForWindows, odporucam private
  echo   2. git remote add origin https://github.com/TVOJE-MENO/FinderForWindows.git
  echo   3. git push -u origin main
  exit /b 0
)

gh repo create FinderForWindows --private --source . --remote origin --push
