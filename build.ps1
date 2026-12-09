# Builds Revit Coordinates Kit for every Revit version and makes the one-file Setup.
#   .\build.ps1                      all versions (2022-2026), Release
#   .\build.ps1 -Versions 2022       one version
# Output in .\dist:
#   RevitCoordinatesKit-Setup-<version>.exe   the installer (add-in for every version embedded)
#   RevitCoordinatesKit-<version>.zip         the same Setup + README + LICENSE
param(
    [string[]]$Versions = @('2022', '2023', '2024', '2025', '2026'),
    [string]$Configuration = 'Release'
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$addin = Join-Path $root 'src\RevitCoordinatesKit\RevitCoordinatesKit.csproj'
$setup = Join-Path $root 'src\Setup\Setup.csproj'
$payload = Join-Path $root 'src\Setup\payload'
$version = (Select-Xml -Path (Join-Path $root 'Directory.Build.props') -XPath '//Version').Node.InnerText
$dist = Join-Path $root 'dist'

# payload\ and dist\ are this script's own output
if (Test-Path $payload) { Remove-Item $payload -Recurse -Force }
New-Item -ItemType Directory -Force -Path $dist | Out-Null

foreach ($v in $Versions) {
    Write-Host "=== Revit $v ===" -ForegroundColor Cyan
    dotnet build $addin -c $Configuration -p:RevitVersion=$v --nologo -v minimal
    if ($LASTEXITCODE -ne 0) { throw "Build failed for Revit $v" }
    $target = Join-Path $payload $v
    New-Item -ItemType Directory -Force -Path $target | Out-Null
    Copy-Item (Join-Path $root "src\RevitCoordinatesKit\bin\$Configuration\$v\RevitCoordinatesKit.dll") $target
}

Write-Host "=== Setup ===" -ForegroundColor Cyan
dotnet build $setup -c $Configuration --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw "Build failed for Setup" }

$exe = Join-Path $dist "RevitCoordinatesKit-Setup-$version.exe"
Copy-Item (Join-Path $root "src\Setup\bin\$Configuration\RevitCoordinatesKit-Setup.exe") $exe -Force

$stage = Join-Path $dist "RevitCoordinatesKit-$version"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stage | Out-Null
Copy-Item $exe $stage
Copy-Item (Join-Path $root 'installer\README.txt') $stage
Copy-Item (Join-Path $root 'LICENSE') $stage
$zip = Join-Path $dist "RevitCoordinatesKit-$version.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip

Write-Host ""
Write-Host "Done:" -ForegroundColor Green
Write-Host "  $exe"
Write-Host "  $zip"
