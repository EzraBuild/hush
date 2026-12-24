<#
.SYNOPSIS
    Guided live check: you make the calls, this records what Hush saw.

.DESCRIPTION
    For each app: start a call with your phone as the other person, press the mute key, say whether your phone
    hears you, click the app's own unmute, press the key again, share your screen, end the call. Detection, the bar, mute, unmute and clearing are read from Hush's
    log (%LOCALAPPDATA%\Hush\logs\hush.log); only your two yes/no answers are typed. Results are added to
    docs/live-check-results.md.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\live-check.ps1
    powershell -ExecutionPolicy Bypass -File scripts\live-check.ps1 -Apps Teams,Discord
#>
param(
    [string[]]$Apps = @('Zoom', 'Teams', 'Meet in Chrome', 'Meet in Edge', 'Discord', 'Slack', 'WhatsApp'),
    [string]$LogFolder = (Join-Path $env:LOCALAPPDATA 'Hush\logs'),
    [string]$Out = (Join-Path $PSScriptRoot '..\docs\live-check-results.md'),
    [int]$TimeoutSeconds = 120
)

$ErrorActionPreference = 'Stop'
# "-Apps Teams,Discord" arrives as one string when run with -File.
$Apps = @($Apps | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$log = Join-Path $LogFolder 'hush.log'
$script:seen = 0
$script:buf = New-Object System.Collections.Generic.List[string]

# [Console]::ReadLine rather than Read-Host, so answers can also be piped in (used to test this script).
function Read-Answer([string]$Prompt) {
    Write-Host -NoNewline "$Prompt "
    $answer = [Console]::ReadLine()
    if ($null -eq $answer) { return '' }
    return $answer.Trim()
}

function Read-YesNo([string]$Prompt) {
    while ($true) {
        $a = (Read-Answer "$Prompt (y/n)").ToLowerInvariant()
        if ($a -in 'y', 'yes') { return $true }
        if ($a -in 'n', 'no') { return $false }
        if ($a -eq '') { return $null } # no answer (input ended)
    }
}

# Complete lines added to the log since the last call. Hush may be mid-write, so the text after the last newline waits.
function Get-NewLines {
    if (-not (Test-Path $log)) { return @() }
    $stream = [IO.File]::Open($log, 'Open', 'Read', 'ReadWrite')
    try { $text = (New-Object IO.StreamReader($stream, [Text.Encoding]::UTF8)).ReadToEnd() } finally { $stream.Dispose() }
    $lines = $text -split "`n"
    $complete = $lines.Count - 1
    if ($complete -lt $script:seen) { $script:seen = 0 } # the log rolled over to a new file
    $new = @()
    if ($complete -gt $script:seen) { $new = $lines[$script:seen..($complete - 1)] }
    $script:seen = $complete
    return @($new | ForEach-Object { $_.TrimEnd("`r") })
}

function Update-Buffer { foreach ($line in Get-NewLines) { $script:buf.Add($line) } }

# Waits for a log line (from index $From on) for which $Test returns something; returns that, or $null on timeout.
function Wait-For([scriptblock]$Test, [int]$From, [int]$Seconds) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    do {
        Update-Buffer
        for ($i = $From; $i -lt $script:buf.Count; $i++) {
            $value = & $Test $script:buf[$i]
            if ($value) { return $value }
        }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    return $null
}

function Get-Pattern([string]$App) {
    if ($App -match '^Meet in (\w+)$') { return "Meet|$($Matches[1])" }
    return [regex]::Escape($App)
}

function Format-Answer($Value, [string]$Good, [string]$Bad) {
    if ($null -eq $Value) { return 'not checked' }
    if ($Value) { return $Good }
    return $Bad
}

if (-not (Get-Process Hush -ErrorAction SilentlyContinue)) {
    Write-Host 'Hush is not running. Start it, then run this again.' -ForegroundColor Yellow
    exit 1
}

Update-Buffer
$key = 'the mute key'
$version = 'unknown version'
foreach ($line in $script:buf) {
    if ($line -match 'Mute key(?::| changed to| fell back to) (?<k>\S+)$') { $key = $Matches.k }
    if ($line -match 'INFO (?<v>\S+ \S+) starting') { $version = $Matches.v }
}

Write-Host "Hush live check ($version). Mute key: $key." -ForegroundColor Cyan
Write-Host 'For each app: start a call with your phone as the other person, then follow the prompts. Type s to skip an app.'

$rows = @()
foreach ($app in $Apps) {
    Write-Host "`n== $app ==" -ForegroundColor Cyan
    Update-Buffer
    $start = $script:buf.Count
    if ((Read-Answer "Start a call in $app with your phone, then press Enter (s = skip):") -eq 's') {
        $rows += "| $app | skipped | | | | | | | | |"
        continue
    }

    $pattern = Get-Pattern $app
    Write-Host 'Waiting for Hush to see the call...'
    $seeCall = {
        param($l)
        if ($l -match 'Live: call=True mic=\[(?<m>[^\]]*)\] camera=\[(?<c>[^\]]*)\]') {
            $mic = $Matches.m; $camera = $Matches.c # copy first: the next -match replaces $Matches
            if ($mic -match $pattern -or $camera -match $pattern) { "mic: $mic; camera: $(if ($camera) { $camera } else { 'none' })" }
        }
    }
    $shown = Wait-For $seeCall $start $TimeoutSeconds
    if (-not $shown) {
        Write-Host "Hush didn't show $app within $TimeoutSeconds s." -ForegroundColor Yellow
        $note = Read-Answer 'What did the bar show, if anything? (Enter = nothing)'
        $rows += "| $app | **not seen** | | | | | | | | $note |"
        continue
    }

    if ($shown) {
        # The name can sharpen a moment later (a browser first, then "Meet in Chrome" from the tab title): keep the latest.
        Start-Sleep -Seconds 3
        Update-Buffer
        for ($i = $start; $i -lt $script:buf.Count; $i++) { $v = & $seeCall $script:buf[$i]; if ($v) { $shown = $v } }
    }

    Write-Host "Hush shows $shown" -ForegroundColor Green
    $bar = [bool](Wait-For { param($l) $l -match 'INFO Bar shown$' } $start 5)

    Update-Buffer
    $before = $script:buf.Count
    Read-Answer "Press $key now (Enter when done):" | Out-Null
    $muted = [bool](Wait-For { param($l) $l -match 'INFO Mic: Muted$' } $before 15)
    if ($muted) { Write-Host 'Hush muted the mic.' -ForegroundColor Green } else { Write-Host "Hush didn't log a mute." -ForegroundColor Yellow }
    $heardMuted = Read-YesNo 'Say something. Does your phone hear you?'

    # Keep muted: the app's own unmute must not get you heard.
    Update-Buffer
    $before = $script:buf.Count
    $kept = 'skipped'
    $heardKept = $null
    if ((Read-Answer "Still muted: click $app's own unmute button (Enter when done, s = skip):") -ne 's') {
        $kept = if (Wait-For { param($l) $l -match 'Mute changed outside Hush: ReMuted$' } $before 5) { 'Hush re-muted' } else { "app didn't touch the mic" }
        Write-Host "Keep muted: $kept."
        $heardKept = Read-YesNo 'Say something. Does your phone hear you?'
    }

    Update-Buffer
    $before = $script:buf.Count
    Read-Answer "Press $key again (Enter when done):" | Out-Null
    $unmuted = [bool](Wait-For { param($l) $l -match 'INFO Mic: Live$' } $before 15)
    if ($unmuted) { Write-Host 'Hush unmuted the mic.' -ForegroundColor Green } else { Write-Host "Hush didn't log an unmute." -ForegroundColor Yellow }
    $heardLive = Read-YesNo 'Say something. Does your phone hear you now?'
    $inShare = Read-YesNo 'Share your screen. Can your phone see the bar in the share? (Enter = skip)'
    $note = Read-Answer "Anything odd in $app (its own mute button, a warning)? (Enter = no)"

    Update-Buffer
    $before = $script:buf.Count
    Write-Host 'End the call. Waiting for the bar to go away...'
    $cleared = [bool](Wait-For { param($l) $l -match 'Live: call=False' } $before $TimeoutSeconds)
    if ($cleared) { Write-Host 'The bar cleared.' -ForegroundColor Green } else { Write-Host "Hush still thinks you're in a call." -ForegroundColor Yellow }

    $rows += "| $app | $shown | $(Format-Answer $bar 'yes' 'no') | $(Format-Answer $muted 'yes' 'no') | $(Format-Answer $heardMuted '**heard**' 'silent') | $kept, $(Format-Answer $heardKept '**heard**' 'silent') | $(Format-Answer $unmuted 'yes' 'no') | $(Format-Answer $heardLive 'heard' '**silent**') | $(Format-Answer $inShare '**visible**' 'hidden') | $(Format-Answer $cleared 'yes' '**no**')$(if ($note) { "; $note" }) |"
}

$table = @(
    "## $(Get-Date -Format 'yyyy-MM-dd HH:mm') ($version, mute key $key)",
    '',
    '| App | Hush showed | Bar | Key muted | Phone while muted | App''s own unmute | Key unmuted | Phone after unmute | Bar in a share | Cleared, notes |',
    '| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |'
) + $rows + ''

$utf8 = New-Object Text.UTF8Encoding($false) # no byte-order mark
if (-not (Test-Path $Out)) { [IO.File]::WriteAllText($Out, "# Live check results`n`nWritten by scripts/live-check.ps1.`n`n", $utf8) }
[IO.File]::AppendAllText((Resolve-Path $Out).Path, ($table -join "`n") + "`n", $utf8)
Write-Host "`n$($table -join "`n")"
Write-Host "Saved to $((Resolve-Path $Out).Path)" -ForegroundColor Cyan
