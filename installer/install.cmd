@echo off
rem No arguments: opens the setup window.  With years (install.cmd 2024 2025): installs without the window.
if "%~1"=="" (
  start "" powershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0install.ps1"
) else (
  powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" %*
  pause
)
