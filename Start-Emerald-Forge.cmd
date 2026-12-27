@echo off
cd /d "%~dp0"
if not exist "%~dp0dist\EmeraldForge.exe" (
  echo EmeraldForge.exe fehlt. Bitte die App zuerst bauen.
  pause
  exit /b 1
)
start "" "%~dp0dist\EmeraldForge.exe"
