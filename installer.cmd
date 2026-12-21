@echo off
rem Zostavi instalator (Inno Setup 6). Funguje bez ExecutionPolicy.
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer.ps1" %*
