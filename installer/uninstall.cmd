@echo off
tasklist /FI "IMAGENAME eq Revit.exe" | find /I "Revit.exe" >nul && (
  echo Close Revit first, then run this again.
  pause
  exit /b 1
)
for %%Y in (2022 2023 2024 2025 2026) do del "%APPDATA%\Autodesk\Revit\Addins\%%Y\RevitCoordinatesKit.addin" 2>nul
rmdir /s /q "%APPDATA%\RevitCoordinatesKit" 2>nul
if exist "%APPDATA%\RevitCoordinatesKit" (
  echo Could not remove all files - close Revit and run this again.
) else (
  echo Revit Coordinates Kit removed.
)
pause
