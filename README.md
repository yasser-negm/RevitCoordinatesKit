<p align="center">
  <img src="docs/SetDatum.svg" width="64" alt="">&nbsp;&nbsp;&nbsp;<img src="docs/Report.svg" width="64" alt="">
</p>

<h1 align="center">Revit Coordinates Kit</h1>

<p align="center">
  A small, free Revit add-in for one annoying problem: linking by shared coordinates and getting<br>
  <i>"The host model and the link do not share the same coordinate system. Default center-to-center positioning will be used."</i>
</p>

<p align="center">
  Revit 2022 · 2023 · 2024 · 2025 · 2026 &nbsp;|&nbsp; MIT licence &nbsp;|&nbsp; <a href="../../releases">Download</a>
</p>

---

## What it adds

Two buttons on the **Manage** tab, next to *Project Location*:

| | Button | What it does |
|---|---|---|
| <img src="docs/Report.svg" width="32"> | **Coordinates Report** | Read-only. Shows this model's coordinate system, latitude/longitude, survey point, project base point and named locations, and for **every Revit link**: is it compatible, is it placed by shared coordinates or `<Not Shared>`, and how far it sits from where its shared coordinates say it should be. Tells you in plain words whether linking by shared coordinates will work, and why not. |
| <img src="docs/SetDatum.svg" width="32"> | **Set Datum** | Gives a model a map coordinate system (e.g. `UTM84-37N`) or changes the one it has. Pick a WGS 84 / UTM zone (latitude/longitude are calculated from the model's own shared coordinates) or copy the exact definition from a linked or open model. Checks afterwards that nothing moved, and rolls everything back if it did. |

## Why the dialog appears

Revit links *Auto - By Shared Coordinates* without the dialog when the two models are **compatible**, which is what the API's `SiteLocation.IsCompatibleWith()` reports and what **Coordinates Report** shows for every link. In my testing (Revit 2022: linking through the API on throwaway test projects, which fails with exactly the dialog's message, plus earlier tests through the normal Link dialog on detached copies of real project models) that comes down to two cases:

1. **Both models have the same coordinate system** (e.g. `UTM84-37N`). That's enough on its own: models that were never linked before link straight in, latitude/longitude can differ (different spots in the same zone), and it still works after *Reset Shared Coordinates* on one of them, even one that was already linked by shared coordinates.

2. **Neither model has a coordinate system.** Then they are only compatible once they have been related by **Acquire** or **Publish Coordinates**. Two such models that were never related are *not* compatible, even with identical latitude/longitude, and *Reset Shared Coordinates* on one of them removes the relation: they are not compatible again until the next Acquire (tested; Autodesk's API docs also say *"The shared relationship with all the linked models will be eliminated"*).

A model with a coordinate system and one without weren't compatible in any test, even when the one without had exactly the same latitude/longitude and time zone.

So the reliable fix is to give every model the same coordinate system, which is what **Set Datum** does. The link instance name shows how a link was placed: `location <Site name>` (by shared coordinates) or `location <Not Shared>`.

> **Don't click "Align"** in that dialog unless you mean to change the host model: as the dialog itself says, it updates the host's geolocation (latitude/longitude) to the link's, and in earlier testing it also wrote the link's coordinate system into the host.

## Safety

* **Set Datum never resets shared coordinates.** It only uses Revit's own `SetGeoCoordinateSystem`. If Revit refuses the change, nothing happens.
* Before a change it records every named location, the survey point, the project base point and all levels; afterwards it compares them and **rolls the whole change back** if anything differs.
* It warns when the shared coordinates don't look like UTM metres (the classic "model sits at 0,0" case) or when the chosen zone is far from the model's current latitude/longitude.
* In workshared models it borrows the coordinate elements first and stops if someone else owns them.
* One undo step. Nothing is saved or synced for you.
* **Coordinates Report changes nothing.**

Still: try it on a detached copy first.

## Install

1. Download **`RevitCoordinatesKit-Setup-x.y.z.exe`** from [Releases](../../releases).
2. Close Revit and run it. Each Revit version shows **Up to date**, **Update ready** (installed build → new build) or **Not installed**; only the ones that need it are ticked. Click **Install** / **Update**.
   No admin rights needed; files go to `%AppData%\RevitCoordinatesKit`.
3. Start Revit and choose **Always Load**.

To update later, run the new Setup: it compares the installed add-in with its own, byte for byte, and ticks only what changed. To remove it, tick the versions and click **Remove**. An older hand-made `.addin` that loads the same add-in is renamed to `.old`, never deleted.

> The Setup isn't code-signed (a certificate costs money for a free tool), so Windows may show *"Windows protected your PC"*. Click **More info > Run anyway**, or build it yourself from this source.

IT / scripted installs: `RevitCoordinatesKit-Setup.exe /install` (versions found on the PC that aren't up to date), `/install 2024 2025` (those versions) or `/uninstall`. Exit codes: 0 OK, 1 error, 2 Revit is running, 3 no build for that version.

## Build from source

Needs Visual Studio 2022 (or the .NET 8 SDK or newer). Revit's API DLLs come from the [Nice3point.Revit.Api](https://github.com/Nice3point/RevitApi) NuGet packages, so Revit doesn't have to be installed to build.

```powershell
.\build.ps1                 # all versions 2022-2026 + Setup.exe in .\dist
.\build.ps1 -Versions 2022  # one version
```

Or open `RevitCoordinatesKit.sln` in Visual Studio, pick **Release** and **Build Solution**: it does the same. Building the Setup project builds the add-in for every Revit version and embeds them; in Release it also puts the Setup and a zip in `dist\`. Revit 2022-2024 builds target .NET Framework 4.8, Revit 2025+ target .NET 8.

| File | |
|---|---|
| `App.cs` | Ribbon buttons, moved onto the Manage tab (falls back to its own tab if that fails) |
| `SetDatum.cs` | Set Datum command and window |
| `Report.cs` | Coordinates Report command and window |
| `Geo.cs` | Snapshot / verify, worksharing, UTM maths |
| `Ui.cs` | Shared WPF styling and icons |
| `src/Setup/Setup.cs` | The installer: one exe with the add-in for every Revit version embedded |

## Status and honesty

Built with a lot of AI help and tested hard, mostly on **Revit 2022** with real project models (detached copies). The 2023-2026 builds use the same code and build cleanly, but haven't been run in those Revit versions yet; please report anything odd.

The behaviour described above comes from testing, not from Autodesk documentation, except where quoted. If you know better or find a case where it breaks, please [open an issue](../../issues). Pull requests are welcome.

## Licence

[MIT](LICENSE): free to use, change and share. No warranty.
