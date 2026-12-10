# Builds WallSleeve for every supported Revit version into .\dist\<version>\
# Needs the .NET 10 SDK (it also builds the net48 and net8 targets) on Windows.
param(
    [string[]]$Versions = @("2024", "2025", "2026", "2027"),
    [string]$Configuration = "Release"
)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$proj = Join-Path $root "src\WallSleeve\WallSleeve.csproj"

foreach ($v in $Versions) {
    Write-Host "=== Revit $v ===" -ForegroundColor Cyan
    dotnet build $proj -c $Configuration -p:RevitVersion=$v
    if ($LASTEXITCODE -ne 0) { throw "Build failed for Revit $v" }

    $out  = Join-Path $root "src\WallSleeve\bin\$Configuration\$v"
    $dist = Join-Path $root "dist\$v"
    $dll  = Join-Path $dist "WallSleeve"
    New-Item -ItemType Directory -Force -Path $dll | Out-Null
    Copy-Item (Join-Path $out "WallSleeve.dll") $dll -Force
    Copy-Item (Join-Path $out "WallSleeve.pdb") $dll -Force -ErrorAction SilentlyContinue
    Copy-Item (Join-Path $root "deploy\WallSleeve_SharedParameters.txt") $dll -Force
    Copy-Item (Join-Path $root "deploy\WallSleeve.addin") $dist -Force
}
Write-Host "Done. Output in $root\dist" -ForegroundColor Green
