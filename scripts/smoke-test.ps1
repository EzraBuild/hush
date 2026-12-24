# Installer smoke test (CI): install 0.1.0 silently, check it runs, update it to 0.1.1 from a local feed,
# then uninstall and check it's gone. Exits non-zero on the first failure.
#   scripts/smoke-test.ps1 [-Releases Releases]
param([string]$Releases = "Releases")
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$app = Join-Path $env:LOCALAPPDATA "Hush"
$exe = Join-Path $app "current\Hush.exe"
$log = Join-Path $app "logs\hush.log"
$feed = (Resolve-Path $Releases).Path

function Fail($why) { Write-Host "FAIL: $why"; if (Test-Path $log) { Get-Content $log | Select-Object -Last 40 }; exit 1 }
function Wait-For($what, [scriptblock]$test, $seconds = 60) {
    $until = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $until) { if (& $test) { Write-Host "ok: $what"; return }; Start-Sleep -Milliseconds 500 }
    Fail "timed out waiting for: $what"
}
function Version-Of($path) { (Get-Item $path).VersionInfo.ProductVersion.Split('+')[0] }

# 1. Install 0.1.0. A silent install doesn't launch the app, so start it. The test feed makes Hush check
#    for updates 5 s after start.
$env:HUSH_UPDATE_URL = $feed
$setup = Get-ChildItem $feed -Filter "*Setup.exe" | Select-Object -First 1
& $setup.FullName --silent
Wait-For "Hush installed to $exe" { Test-Path $exe }
Wait-For "Setup finished" { -not (Get-Process -Name ($setup.BaseName) -ErrorAction SilentlyContinue) }
Start-Process $exe
Wait-For "Hush 0.1.0 running from the install folder" { Get-Process Hush -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } }
if ((Version-Of $exe) -ne "0.1.0") { Fail "installed version is $(Version-Of $exe), expected 0.1.0" }
Wait-For "log says Hush started" { (Test-Path $log) -and (Select-String -Path $log -Pattern "Hush 0.1.0 starting" -Quiet) }

# 2. Quit 0.1.0 first, then publish 0.1.1 into the same feed, then start 0.1.0 again: it finds and downloads it.
#    (Publishing while 0.1.0 runs raced its own first check, which then got cut off by the quit.)
& $exe --quit
Wait-For "0.1.0 quit" { -not (Get-Process Hush -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }) }
& (Join-Path $PSScriptRoot "package.ps1") -Version 0.1.1 -Output $feed
Start-Process $exe
Wait-For "update 0.1.1 downloaded" { Select-String -Path $log -Pattern "Update 0.1.1 downloaded" -Quiet } 90

# 3. Quit: the update installs after Hush exits. Start again: it's 0.1.1.
& $exe --quit
Wait-For "files updated to 0.1.1" { (Test-Path $exe) -and ((Version-Of $exe) -eq "0.1.1") } 90
# The new files can land before Velopack's updater has finished; start only once it has exited.
Wait-For "updater finished" { -not (Get-Process -Name Update -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$app*" }) } 90
Start-Sleep -Seconds 1
Start-Process $exe
Wait-For "Hush 0.1.1 starting" { Select-String -Path $log -Pattern "Hush 0.1.1 starting" -Quiet }
& $exe --quit
Wait-For "0.1.1 quit" { -not (Get-Process Hush -ErrorAction SilentlyContinue) }

# 4. Uninstall: files and the startup entry are gone.
& (Join-Path $app "Update.exe") uninstall --silent
Wait-For "app files removed" { -not (Test-Path $exe) } 60
$run = (Get-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name Hush -ErrorAction SilentlyContinue).Hush
if ($run) { Fail "startup entry left behind: $run" }
Write-Host "PASS: install, update 0.1.0 -> 0.1.1, uninstall"
