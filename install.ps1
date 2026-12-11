# Copies .\dist\<version>\ (from build.ps1 or the GitHub download) into Revit's Addins folder
# for every installed version. Close Revit first.
param([string[]]$Versions = @("2024", "2025", "2026", "2027"))
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot

foreach ($v in $Versions) {
    $dist = Join-Path $root "dist\$v"
    if (-not (Test-Path $dist)) { Write-Host "Skip $v (not built)"; continue }
    $target = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$v"
    if (-not (Test-Path $target)) { Write-Host "Skip $v (Revit $v not installed)"; continue }
    Copy-Item (Join-Path $dist "WallPenetration.addin") $target -Force
    Copy-Item (Join-Path $dist "WallPenetration") $target -Recurse -Force
    Write-Host "Installed for Revit $v -> $target" -ForegroundColor Green
}
