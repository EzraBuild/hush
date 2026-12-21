# Builds the Hush installer with Velopack.
#   scripts/package.ps1 -Version 0.1.0 [-Output Releases]
# Framework-dependent (small); Setup installs the .NET 8 Desktop Runtime if it's missing.
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$Output = "Releases"
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$publish = Join-Path $root "out/publish-$Version"

dotnet publish (Join-Path $root "src/Hush.App") -c Release -r win-x64 --no-self-contained "-p:Version=$Version" -p:DebugType=none -o $publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

vpk pack --packId Hush --packVersion $Version --packDir $publish --mainExe Hush.exe --packTitle Hush `
    --icon (Join-Path $root "src/Hush.App/Assets/hush.ico") --framework net8.0-x64-desktop `
    --shortcuts StartMenuRoot --outputDir $Output
if ($LASTEXITCODE -ne 0) { throw "vpk pack failed" }

$setup = Get-ChildItem $Output -Filter "*Setup.exe" | Select-Object -First 1
"Installer: {0} ({1:N1} MB)" -f $setup.FullName, ($setup.Length / 1MB)
