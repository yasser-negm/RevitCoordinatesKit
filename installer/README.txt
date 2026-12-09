Revit Coordinates Kit - for Revit 2022, 2023, 2024, 2025 and 2026

Install
  1. Close Revit.
  2. Run RevitCoordinatesKit-Setup.exe. The Revit versions found on this PC are ticked; click Install.
  3. Start Revit and choose "Always Load".
     The buttons are on the Manage tab, next to Project Location: Set Datum and Coordinates Report.

Remove
  Run the Setup again, tick the versions, click Remove.

No admin rights needed. Files go to %AppData%\RevitCoordinatesKit.

If Windows shows "Windows protected your PC": the Setup isn't code-signed (that costs money for a free tool).
Click "More info" > "Run anyway", or build it yourself from the source code.

For IT / scripts:
  RevitCoordinatesKit-Setup.exe /install              Revit versions found on the PC
  RevitCoordinatesKit-Setup.exe /install 2024 2025    those versions
  RevitCoordinatesKit-Setup.exe /uninstall            all versions
  Exit codes: 0 OK, 1 error, 2 Revit is running, 3 no build for that version.

Project page, source code and issues: https://github.com/yasser-negm/RevitCoordinatesKit
