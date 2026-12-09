# Builds Revit Coordinates Kit for every Revit version and makes the installer zip.
#   .\build.ps1                      all versions (2022-2026), Release
#   .\build.ps1 -Versions 2022       one version
# Output: dist\RevitCoordinatesKit-<version>\  and  dist\RevitCoordinatesKit-<version>.zip
param(
    [string[]]$Versions = @('2022', '2023', '2024', '2025', '2026'),
    [string]$Configuration = 'Release'
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$proj = Join-Path $root 'src\RevitCoordinatesKit\RevitCoordinatesKit.csproj'
$version = (Select-Xml -Path $proj -XPath '//Version').Node.InnerText
$name = "RevitCoordinatesKit-$version"
$dist = Join-Path $root "dist\$name"

if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }     # only the build's own output
New-Item -ItemType Directory -Force -Path $dist | Out-Null

foreach ($v in $Versions) {
    Write-Host "=== Revit $v ===" -ForegroundColor Cyan
    dotnet build $proj -c $Configuration -p:RevitVersion=$v --nologo -v minimal
    if ($LASTEXITCODE -ne 0) { throw "Build failed for Revit $v" }
    $out = Join-Path $root "src\RevitCoordinatesKit\bin\$Configuration\$v"
    $target = Join-Path $dist $v
    New-Item -ItemType Directory -Force -Path $target | Out-Null
    Copy-Item (Join-Path $out 'RevitCoordinatesKit.dll') $target
}

Copy-Item (Join-Path $root 'installer\*') $dist
Set-Content -Path (Join-Path $dist 'version.txt') -Value $version
Copy-Item (Join-Path $root 'LICENSE') $dist

$zip = Join-Path $root "dist\$name.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $dist '*') -DestinationPath $zip
Write-Host ""
Write-Host "Done: $zip" -ForegroundColor Green
