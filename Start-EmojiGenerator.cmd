@echo off
setlocal
if exist "%~dp0dist\EmojiGenerator.exe" if exist "%~dp0dist\img\Rem_happy.jpg" if exist "%~dp0dist\img\Rem_sad.jpg" if exist "%~dp0dist\browser-extension\manifest.json" goto launch
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1"
if errorlevel 1 (
    pause
    exit /b 1
)
:launch
start "" "%~dp0dist\EmojiGenerator.exe"
