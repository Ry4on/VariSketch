@echo off
cd /d "%~dp0"
if not exist "bin\VariSketch.exe" (
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1"
  if errorlevel 1 (pause & exit /b 1)
)
start "" "%~dp0bin\VariSketch.exe" %*
