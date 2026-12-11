# Builds the add-in for every Revit version into .\dist\<version>\ (Release).
# Usage:  .\build.ps1                 (all versions)
#         .\build.ps1 -Versions 2024  (one version)
# Revit 2027 needs the .NET 10 SDK (Visual Studio 2026). Without it, build only 2024-2026.
param([string[]]$Versions = @("2024", "2025", "2026", "2027"))
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$proj = Join-Path $root "src\WallPenetration\WallPenetration.csproj"

foreach ($v in $Versions) {
    $short = $v.Substring(2)              # 2024 -> 24
    $config = "Release R$short"
    Write-Host "=== Revit $v ($config) ===" -ForegroundColor Cyan
    dotnet build $proj -c $config -p:Platform=x64
    if ($LASTEXITCODE -ne 0) { throw "Build failed for Revit $v" }

    $out  = Join-Path $root "src\WallPenetration\bin\$config"
    $dist = Join-Path $root "dist\$v"
    $sub  = Join-Path $dist "WallPenetration"
    New-Item -ItemType Directory -Force -Path $sub | Out-Null
    Copy-Item (Join-Path $out "WallPenetration.dll") $sub -Force
    Copy-Item (Join-Path $out "WallPenetration.pdb") $sub -Force -ErrorAction SilentlyContinue
    Copy-Item (Join-Path $root "deploy\WallPenetration_SharedParameters.txt") $sub -Force
    Copy-Item (Join-Path $root "deploy\WallPenetration.addin") $dist -Force
}
Write-Host "Done. Output in $root\dist" -ForegroundColor Green
