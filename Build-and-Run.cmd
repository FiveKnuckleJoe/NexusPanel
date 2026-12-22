@echo off
setlocal
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1"
if errorlevel 1 (
    echo Build failed. Compilacao falhou.
    pause
    exit /b 1
)
start "" "%~dp0NexusPanel.exe"
