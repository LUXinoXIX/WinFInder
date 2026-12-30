@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0start-test-server.ps1" %*
