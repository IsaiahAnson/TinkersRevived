<#
Makes the "Revived Test" profile: a copy of a Thunderstore Mod Manager profile (Default), so Tinkers Revived is
tested without touching Default.
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\make_test_profile.ps1 [-From Default] [-To "Revived Test"] [-Refresh] [-DryRun]
New profile: robocopy copies the whole profile folder, except LogOutput.log.
-Refresh (the target exists): mirrors the source's BepInEx\plugins, BepInEx\patchers, BepInEx\config and mods.yml
into it, keeping Tinkers Revived's own folders (plugins\Mentalize-TinkersRevived and patchers\Mentalize-TinkersRevived)
and both of its config files (Mentalize.TinkersRevived.cfg and Mentalize.TinkersSatchelUnofficialPatch.cfg).
Refuses while Risk of Rain 2 is running, and inside the Claude desktop package (start it through Win32_Process Create).
-DryRun lists what it would copy (robocopy /L) and changes nothing.
Log: dist\install.log; the run's last line is "RESULT ok", "RESULT dry run ok" or "RESULT failed: <why>".
#>
param(
    [string]$From = "Default",
    [string]$To = "Revived Test",
    [switch]$Refresh,
    [switch]$DryRun
)
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
$logFile = Join-Path $repo "dist\install.log"
New-Item -ItemType Directory -Force -Path (Split-Path $logFile) | Out-Null
$keepFolder = "Mentalize-TinkersRevived"
$keepConfigs = @("Mentalize.TinkersRevived.cfg", "Mentalize.TinkersSatchelUnofficialPatch.cfg")

function Write-Log([string]$msg) {
    $line = "{0}  {1}" -f (Get-Date -Format "yyyy-MM-dd h:mm:ss tt"), $msg
    Add-Content -LiteralPath $logFile -Value $line -Encoding UTF8
    Write-Output $line
}

# Inside the Claude package a file made in its LocalCache shows up under %APPDATA% too.
function Test-InsideClaudePackage {
    $cache = Join-Path $env:LOCALAPPDATA "Packages\Claude_pzs8sxrjxfjjc\LocalCache\Roaming"
    if (-not (Test-Path -LiteralPath $cache)) { return $false }
    $name = "tinkers-revived-probe-" + [guid]::NewGuid().ToString("N") + ".tmp"
    $probe = Join-Path $cache $name
    Set-Content -LiteralPath $probe -Value "probe"
    try { return (Test-Path -LiteralPath (Join-Path $env:APPDATA $name)) }
    finally { Remove-Item -LiteralPath $probe -Force -ErrorAction SilentlyContinue }
}

function Test-GameRunning { [bool](Get-Process -Name "Risk of Rain 2" -ErrorAction SilentlyContinue) }

# robocopy exit codes 0-7 are success (bit flags for copied, extra, mismatched); 8 and up is a failure.
function Invoke-Robocopy([string]$source, [string]$target, [string[]]$options) {
    $rcArgs = @($source, $target) + $options + @("/R:1", "/W:1", "/NFL", "/NDL", "/NJH", "/NP")
    if ($DryRun) { $rcArgs += "/L" }
    $out = @(& robocopy @rcArgs)
    $code = $LASTEXITCODE
    if ($code -ge 8) { throw "robocopy failed with code $code copying $source" }
    $summary = @($out | Where-Object { $_ -match '^\s*(Dirs|Files|Bytes)\s*:' } | ForEach-Object { ($_ -replace '\s+', ' ').Trim() })
    Write-Log ("robocopy '" + $source.Substring($profiles.Length + 1) + "' -> '$To': " + ($summary -join " | "))
}

try {
    $profiles = Join-Path $env:APPDATA "Thunderstore Mod Manager\DataFolder\RiskOfRain2\profiles"
    $src = Join-Path $profiles $From
    $dst = Join-Path $profiles $To
    Write-Log ("make profile: '$From' -> '$To', pid $PID" + $(if ($Refresh) { ", refresh" } else { "" }) + $(if ($DryRun) { ", dry run" } else { "" }))
    if ($To -eq $From) { throw "the target is the source" }
    if ($To -eq "Default") { throw "refusing to write into Default" }

    $inside = Test-InsideClaudePackage
    if ($inside -and -not $DryRun) { throw "running inside the Claude desktop package; start this through Win32_Process Create" }
    if ($inside) { Write-Log "note: inside the Claude package (fine for a dry run only)" }
    if (Test-GameRunning) {
        if (-not $DryRun) { throw "Risk of Rain 2 is running; close it first" }
        Write-Log "note: Risk of Rain 2 is running (fine for a dry run only)"
    }
    if (-not (Test-Path -LiteralPath (Join-Path $src "BepInEx\core\BepInEx.Preloader.dll"))) { throw "no BepInEx in profile '$From'" }

    $exists = Test-Path -LiteralPath $dst
    if ($exists -and -not $Refresh) { throw "profile '$To' already exists; pass -Refresh to update its mods from '$From'" }
    if (-not $exists) {
        Invoke-Robocopy $src $dst @("/E", "/XF", "LogOutput.log")
    }
    else {
        foreach ($sub in "BepInEx\plugins", "BepInEx\patchers") {
            Invoke-Robocopy (Join-Path $src $sub) (Join-Path $dst $sub) @("/MIR", "/XD", $keepFolder)
        }
        Invoke-Robocopy (Join-Path $src "BepInEx\config") (Join-Path $dst "BepInEx\config") (@("/MIR", "/XF") + $keepConfigs)
        Invoke-Robocopy $src $dst @("mods.yml")
    }

    if ($DryRun) {
        Write-Log "RESULT dry run ok"
        exit 0
    }
    if (-not (Test-Path -LiteralPath (Join-Path $dst "BepInEx\core\BepInEx.Preloader.dll"))) { throw "the copy has no BepInEx core" }
    $plugins = @(Get-ChildItem -LiteralPath (Join-Path $dst "BepInEx\plugins") -Directory).Count
    Write-Log "profile '$To' ready: $plugins plugin folders"
    Write-Log "RESULT ok"
    exit 0
}
catch {
    Write-Log ("RESULT failed: " + $_.Exception.Message)
    exit 1
}
