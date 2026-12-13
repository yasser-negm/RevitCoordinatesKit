Revit Coordinates Kit - for Revit 2022, 2023, 2024, 2025 and 2026

Install
  1. Close Revit.
  2. Run RevitCoordinatesKit-Setup.exe. Each Revit version shows Up to date, Update ready or Not installed;
     only the ones that need it are ticked. Click Install (or Update).
  3. Start Revit and choose "Always Load".
     The buttons are on the Manage tab, next to Project Location: Set Datum and Coordinates Report.

Update
  Run the new Setup. It compares the installed add-in with its own and ticks only what changed.

Remove
  Run the Setup again, tick the versions, click Remove.

No admin rights needed. Files go to %AppData%\RevitCoordinatesKit.

If Windows shows "Windows protected your PC": the Setup isn't code-signed (that costs money for a free tool).
Click "More info" > "Run anyway", or build it yourself from the source code.

For IT / scripts:
  RevitCoordinatesKit-Setup.exe /install              Revit versions found on the PC that aren't up to date
  RevitCoordinatesKit-Setup.exe /install 2024 2025    those versions (always reinstalled)
  RevitCoordinatesKit-Setup.exe /uninstall            every installed version
  Exit codes: 0 OK, 1 error, 2 Revit is running, 3 no build for that version.

Project page, source code and issues: https://github.com/yasser-negm/RevitCoordinatesKit
