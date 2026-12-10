# Copies the built add-in into each installed Revit version's per-user Addins folder.
# Run build.ps1 first. Close Revit before installing.
param([string[]]$Versions = @("2024", "2025", "2026", "2027"))
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot

foreach ($v in $Versions) {
    $dist = Join-Path $root "dist\$v"
    if (-not (Test-Path $dist)) { Write-Host "Skip $v (not built)"; continue }
    $target = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$v"
    if (-not (Test-Path $target)) { Write-Host "Skip $v (Revit $v not found)"; continue }
    Copy-Item (Join-Path $dist "WallSleeve.addin") $target -Force
    Copy-Item (Join-Path $dist "WallSleeve") $target -Recurse -Force
    Write-Host "Installed for Revit $v -> $target" -ForegroundColor Green
}

# Families: copy any .rfa files in .\families to the default family folder the add-in loads from.
$fam = Join-Path $root "families"
if (Test-Path $fam) {
    $famTarget = Join-Path $env:APPDATA "WallSleeve\Families"
    New-Item -ItemType Directory -Force -Path $famTarget | Out-Null
    Copy-Item (Join-Path $fam "*.rfa") $famTarget -Force -ErrorAction SilentlyContinue
    Write-Host "Families copied to $famTarget"
}
