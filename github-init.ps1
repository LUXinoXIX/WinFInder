# Vytvorí lokálny git repozitár a (ak je nainštalované gh) aj repozitár na GitHube. Ak PowerShell blokuje skripty, použi github-init.cmd.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
    Write-Error 'Chyba: git nie je nainštalovaný. Stiahni ho z https://git-scm.com/download/win'
}

if (-not (Test-Path '.git')) {
    git init -b main
    git add -A
    git commit -m 'Initial commit: Finder pre Windows'
}

if (-not (Get-Command gh -ErrorAction SilentlyContinue)) {
    Write-Host ''
    Write-Host 'GitHub CLI (gh) nie je nainštalované, postup ručne:'
    Write-Host '  1. Na github.com vytvor prázdny repozitár FinderForWindows (odporúčam private)'
    Write-Host '  2. git remote add origin https://github.com/TVOJE-MENO/FinderForWindows.git'
    Write-Host '  3. git push -u origin main'
    exit 0
}

gh repo create FinderForWindows --private --source . --remote origin --push
