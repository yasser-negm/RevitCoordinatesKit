# Same as Visual Studio "Build Solution" in Release: builds the add-in for every Revit version and the Setup.
#   .\build.ps1                       all versions (2022-2026)
#   .\build.ps1 -Versions 2022,2025   only those
# Output in .\dist:  RevitCoordinatesKit-Setup-<version>.exe  and  RevitCoordinatesKit-<version>.zip
param(
    [string[]]$Versions = @('2022', '2023', '2024', '2025', '2026'),
    [string]$Configuration = 'Release'
)
$ErrorActionPreference = 'Stop'
$setup = Join-Path $PSScriptRoot 'src\Setup\Setup.csproj'
dotnet build $setup -c $Configuration "-p:RevitVersions=$($Versions -join ',')" --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
