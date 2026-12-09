# Revit Coordinates Kit - installer (no admin rights needed)
#   install.cmd                 opens a window: tick the Revit versions, then Install or Remove
#   install.cmd 2024 2025       installs for those versions without the window
# Files go to %AppData%\RevitCoordinatesKit\<year>, the manifest to %AppData%\Autodesk\Revit\Addins\<year>.
param([Parameter(ValueFromRemainingArguments = $true)][string[]]$Versions)

$ErrorActionPreference = 'Stop'
$here    = $PSScriptRoot
$Name    = 'Revit Coordinates Kit'
$AddInId = 'B60A5266-8C61-41E8-AED9-FC7FE2B8A8BC'
$Class   = 'RevitCoordinatesKit.App'
$Dll     = 'RevitCoordinatesKit.dll'
$PackageVersion = if (Test-Path (Join-Path $here 'version.txt')) { (Get-Content (Join-Path $here 'version.txt') -Raw).Trim() } else { '' }
$Years   = @(Get-ChildItem $here -Directory | Where-Object { $_.Name -match '^\d{4}$' } | Sort-Object Name | ForEach-Object { $_.Name })

function Get-AppFolder([string]$year) { Join-Path $env:APPDATA "RevitCoordinatesKit\$year" }
function Get-Manifest([string]$year)  { Join-Path $env:APPDATA "Autodesk\Revit\Addins\$year\RevitCoordinatesKit.addin" }

# Is this Revit version installed on the PC?
$script:uninstallEntries = $null
function Test-Revit([string]$year) {
    if (Test-Path "$env:ProgramFiles\Autodesk\Revit $year\Revit.exe") { return $true }
    if ($null -eq $script:uninstallEntries) {
        $script:uninstallEntries = @(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue |
                                     Where-Object { $_.DisplayName } | ForEach-Object { $_.DisplayName })
    }
    return [bool]($script:uninstallEntries | Where-Object { $_ -match "^(Autodesk )?Revit $year(\.\d+)*$" })
}

# Which version of the kit is installed for this Revit version ('' = none)
function Get-KitVersion([string]$year) {
    if (-not (Test-Path (Get-Manifest $year))) { return '' }
    $v = Join-Path (Get-AppFolder $year) 'version.txt'
    if (Test-Path $v) { return (Get-Content $v -Raw).Trim() } else { return '?' }
}

function Test-RevitRunning { [bool](Get-Process Revit -ErrorAction SilentlyContinue) }

# Returns $null when OK, else an error text
function Install-Year([string]$year) {
    $target = Get-AppFolder $year
    try {
        New-Item -ItemType Directory -Force -Path $target | Out-Null
        Copy-Item (Join-Path (Join-Path $here $year) '*') $target -Recurse -Force
        if ($PackageVersion) { Set-Content -Path (Join-Path $target 'version.txt') -Value $PackageVersion }
        # Files from a downloaded zip are marked as "from the internet"; .NET may refuse to load them
        Get-ChildItem $target -Recurse -File | Unblock-File
    } catch { return "Revit ${year}: could not copy the files ($($_.Exception.Message))" }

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
    try {
        New-Item -ItemType Directory -Force -Path (Split-Path (Get-Manifest $year)) | Out-Null
        Set-Content -Path (Get-Manifest $year) -Value $manifest -Encoding UTF8
    } catch { return "Revit ${year}: could not write the add-in manifest ($($_.Exception.Message))" }
    return $null
}

function Uninstall-Year([string]$year) {
    try {
        if (Test-Path (Get-Manifest $year)) { Remove-Item (Get-Manifest $year) -Force }
        if (Test-Path (Get-AppFolder $year)) { Remove-Item (Get-AppFolder $year) -Recurse -Force }
    } catch { return "Revit ${year}: could not remove ($($_.Exception.Message))" }
    return $null
}

# ================= Command-line mode: install.cmd 2024 2025 =================
if ($Versions) {
    if (Test-RevitRunning) { Write-Host 'Close Revit first, then run this again.' -ForegroundColor Yellow; exit 1 }
    $bad = @($Versions | Where-Object { $Years -notcontains $_ })
    if ($bad.Count) { Write-Host "This package has no build for: $($bad -join ', '). Available: $($Years -join ', ')" -ForegroundColor Yellow; exit 1 }
    foreach ($y in $Versions) {
        $err = Install-Year $y
        if ($err) { Write-Host $err -ForegroundColor Red; exit 1 }
    }
    Write-Host "$Name $PackageVersion installed for Revit $($Versions -join ', ')." -ForegroundColor Green
    Write-Host 'Start Revit and choose "Always Load". The buttons are on the Manage tab, next to Project Location.'
    exit 0
}

# ================= Window mode =================
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
try {
    Add-Type -TypeDefinition 'using System.Runtime.InteropServices; public static class RckDpi { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); }'
    [RckDpi]::SetProcessDPIAware() | Out-Null
} catch { }
[System.Windows.Forms.Application]::EnableVisualStyles()

$font     = New-Object System.Drawing.Font('Segoe UI', 10)
$fontBold = New-Object System.Drawing.Font('Segoe UI Semibold', 10)
$muted    = [System.Drawing.Color]::FromArgb(100, 116, 139)
$green    = [System.Drawing.Color]::FromArgb(21, 128, 61)

$form = New-Object System.Windows.Forms.Form
$form.Text = "$Name $PackageVersion - Setup"
$form.Font = $font
$form.AutoScaleMode = 'Dpi'
$form.FormBorderStyle = 'FixedDialog'
$form.MaximizeBox = $false
$form.MinimizeBox = $false
$form.StartPosition = 'CenterScreen'
$form.BackColor = [System.Drawing.Color]::White
$form.ClientSize = New-Object System.Drawing.Size(480, (190 + 34 * $Years.Count))

$title = New-Object System.Windows.Forms.Label
$title.Text = $Name
$title.Font = New-Object System.Drawing.Font('Segoe UI Semibold', 14)
$title.AutoSize = $true
$title.Location = New-Object System.Drawing.Point(20, 16)
$form.Controls.Add($title)

$sub = New-Object System.Windows.Forms.Label
$sub.Text = 'Tick the Revit versions, then Install or Remove. No admin rights needed.'
$sub.ForeColor = $muted
$sub.AutoSize = $true
$sub.Location = New-Object System.Drawing.Point(22, 50)
$form.Controls.Add($sub)

$boxes = @{}
$labels = @{}
$y0 = 86
foreach ($yr in $Years) {
    $cb = New-Object System.Windows.Forms.CheckBox
    $cb.Text = "Revit $yr"
    $cb.Font = $fontBold
    $cb.AutoSize = $true
    $cb.Location = New-Object System.Drawing.Point(24, $y0)
    $form.Controls.Add($cb)
    $boxes[$yr] = $cb

    $lb = New-Object System.Windows.Forms.Label
    $lb.AutoSize = $true
    $lb.Location = New-Object System.Drawing.Point(150, ($y0 + 2))
    $form.Controls.Add($lb)
    $labels[$yr] = $lb
    $y0 += 34
}

function Update-Status([bool]$setChecks) {
    foreach ($yr in $Years) {
        $revit = Test-Revit $yr
        $kit = Get-KitVersion $yr
        $parts = @()
        if (-not $revit) { $parts += 'Revit not found' }
        if ($kit) { $parts += "kit $kit installed" } else { $parts += 'not installed' }
        $labels[$yr].Text = $parts -join '  -  '
        $labels[$yr].ForeColor = if ($kit) { $green } else { $muted }
        if ($setChecks) { $boxes[$yr].Checked = $revit }
    }
}

$status = New-Object System.Windows.Forms.Label
$status.ForeColor = $muted
$status.AutoSize = $false
$status.Size = New-Object System.Drawing.Size(440, 40)
$status.Location = New-Object System.Drawing.Point(22, ($y0 + 6))
$form.Controls.Add($status)

function New-Button([string]$text, [int]$x) {
    $b = New-Object System.Windows.Forms.Button
    $b.Text = $text
    $b.Size = New-Object System.Drawing.Size(110, 34)
    $b.Location = New-Object System.Drawing.Point($x, ($form.ClientSize.Height - 52))
    $b.FlatStyle = 'System'
    $form.Controls.Add($b)
    return $b
}
$btnInstall = New-Button 'Install' 120
$btnRemove  = New-Button 'Remove' 240
$btnClose   = New-Button 'Close' 360
$form.AcceptButton = $btnInstall
$form.CancelButton = $btnClose

function Get-Selected { @($Years | Where-Object { $boxes[$_].Checked }) }

function Invoke-ForSelected([string]$verb) {
    $sel = Get-Selected
    if ($sel.Count -eq 0) { $status.Text = 'Tick at least one Revit version.'; return }
    if (Test-RevitRunning) {
        [System.Windows.Forms.MessageBox]::Show($form, 'Close Revit first, then try again.', $Name, 'OK', 'Warning') | Out-Null
        return
    }
    $errors = @()
    foreach ($yr in $sel) {
        $e = if ($verb -eq 'install') { Install-Year $yr } else { Uninstall-Year $yr }
        if ($e) { $errors += $e }
    }
    Update-Status $false
    if ($errors.Count) {
        [System.Windows.Forms.MessageBox]::Show($form, ($errors -join "`n"), $Name, 'OK', 'Error') | Out-Null
        $status.Text = 'Some versions failed, see the message.'
    } elseif ($verb -eq 'install') {
        $status.Text = "Installed for Revit $($sel -join ', '). Start Revit and choose ""Always Load"". The buttons are on the Manage tab."
    } else {
        $status.Text = "Removed from Revit $($sel -join ', ')."
    }
}

$btnInstall.Add_Click({ Invoke-ForSelected 'install' })
$btnRemove.Add_Click({ Invoke-ForSelected 'remove' })
$btnClose.Add_Click({ $form.Close() })

Update-Status $true
$status.Text = 'Versions found on this PC are ticked.'
[void]$form.ShowDialog()
