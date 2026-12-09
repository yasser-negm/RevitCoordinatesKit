# Revit Coordinates Kit - installer (no admin rights needed)
# Installs for every Revit version on this PC that the package has a build for (2022-2026).
# Files go to %AppData%\RevitCoordinatesKit\<year>, the manifest to %AppData%\Autodesk\Revit\Addins\<year>.
# Only one year:  install.cmd 2024
param([string[]]$Versions)

$ErrorActionPreference = 'Stop'
$here     = $PSScriptRoot
$Name     = 'Revit Coordinates Kit'
$AddInId  = 'B60A5266-8C61-41E8-AED9-FC7FE2B8A8BC'
$Class    = 'RevitCoordinatesKit.App'
$Dll      = 'RevitCoordinatesKit.dll'

if (Get-Process Revit -ErrorAction SilentlyContinue) {
    Write-Host 'Close Revit first, then run this again.' -ForegroundColor Yellow
    exit 1
}

$available = Get-ChildItem $here -Directory | Where-Object { $_.Name -match '^\d{4}$' } | Sort-Object Name
if ($Versions) { $available = $available | Where-Object { $Versions -contains $_.Name } }

$done = @()
foreach ($v in $available) {
    $year = $v.Name
    $addins = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$year"
    $revitInstalled = (Test-Path "C:\Program Files\Autodesk\Revit $year") -or (Test-Path "$env:ProgramData\Autodesk\Revit\Addins\$year") -or (Test-Path $addins)
    if (-not $revitInstalled -and -not $Versions) { continue }

    $target = Join-Path $env:APPDATA "RevitCoordinatesKit\$year"
    try {
        New-Item -ItemType Directory -Force -Path $target | Out-Null
        Copy-Item (Join-Path $v.FullName '*') $target -Recurse -Force
        # Files from a downloaded zip are marked as "from the internet"; .NET may refuse to load them
        Get-ChildItem $target -Recurse -File | Unblock-File
    } catch {
        Write-Host "Could not copy the files for Revit $year - they may be in use. Close Revit and try again." -ForegroundColor Red
        Write-Host ("Details: " + $_.Exception.Message)
        exit 1
    }

    New-Item -ItemType Directory -Force -Path $addins | Out-Null
    $manifest = @"
<?xml version="1.0" encoding="utf-8"?>
<RevitAddIns>
  <AddIn Type="Application">
    <Name>$Name</Name>
    <Assembly>$(Join-Path $target $Dll)</Assembly>
    <FullClassName>$Class</FullClassName>
    <AddInId>$AddInId</AddInId>
    <VendorId>RevitCoordinatesKit</VendorId>
    <VendorDescription>Revit Coordinates Kit - github.com/yasser-negm/RevitCoordinatesKit</VendorDescription>
  </AddIn>
</RevitAddIns>
"@
    Set-Content -Path (Join-Path $addins 'RevitCoordinatesKit.addin') -Value $manifest -Encoding UTF8
    $done += $year
}

if ($done.Count -eq 0) {
    Write-Host 'No supported Revit version (2022-2026) found on this PC.' -ForegroundColor Yellow
    Write-Host 'To install anyway for a specific year:  install.cmd 2024'
    exit 1
}

$ver = if (Test-Path (Join-Path $here 'version.txt')) { (Get-Content (Join-Path $here 'version.txt') -Raw).Trim() } else { '' }
Write-Host ""
Write-Host "$Name $ver installed for Revit $($done -join ', ')." -ForegroundColor Green
Write-Host 'Start Revit and choose "Always Load" when asked. The buttons are on the Manage tab, next to Project Location.'
