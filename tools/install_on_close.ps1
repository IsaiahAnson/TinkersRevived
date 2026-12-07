<#
Installs this patch into a Thunderstore Mod Manager profile once Risk of Rain 2 has closed,
in the same layout a mod manager uses for a release zip:
  BepInEx\patchers\<Folder>\TinkersSatchelUnofficialPatch.dll
  BepInEx\plugins\<Folder>\manifest.json, README.md, CHANGELOG.md
mods.yml is not touched, so the manager does not list it (BepInEx still loads the patcher).
Nothing else in the profile changes: no other mod's files and no config file, except the
folders named in -RemovePluginFolder.

Run it outside the Claude desktop package, or the files land in Claude's private copy of AppData:
  Invoke-CimMethod Win32_Process Create with
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\install_on_close.ps1 -ProfileName "Default"
-ProfileName "Displays Test" installs to that test profile instead.
-RemovePluginFolder "A,B" removes BepInEx\plugins\A and \B in the same install (a test helper this
install replaces). Each is copied to dist\backups\<time>\removed-plugins first and checked file by file.
-DryRun runs the checks now, without waiting or copying.
Log: dist\install.log; the run's last line is "RESULT ok" or "RESULT failed: <why>".
#>
param(
    [string]$ProfileName = "Default",
    [string]$Folder = "Mentalize-TinkersSatchel_Unofficial_Patch",
    [string[]]$RemovePluginFolder = @(),
    [double]$MaxHours = 12,
    [switch]$DryRun
)
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
$logFile = Join-Path $repo "dist\install.log"
New-Item -ItemType Directory -Force -Path (Split-Path $logFile) | Out-Null

function Write-Log([string]$msg) {
    $line = "{0}  {1}" -f (Get-Date -Format "yyyy-MM-dd h:mm:ss tt"), $msg
    Add-Content -LiteralPath $logFile -Value $line -Encoding UTF8
    Write-Output $line
}

# Inside the Claude package a file made in its LocalCache shows up under %APPDATA% too.
function Test-InsideClaudePackage {
    $cache = Join-Path $env:LOCALAPPDATA "Packages\Claude_pzs8sxrjxfjjc\LocalCache\Roaming"
    if (-not (Test-Path -LiteralPath $cache)) { return $false }
    $name = "tinkers-patch-probe-" + [guid]::NewGuid().ToString("N") + ".tmp"
    $probe = Join-Path $cache $name
    Set-Content -LiteralPath $probe -Value "probe"
    try { return (Test-Path -LiteralPath (Join-Path $env:APPDATA $name)) }
    finally { Remove-Item -LiteralPath $probe -Force -ErrorAction SilentlyContinue }
}

function Test-GameRunning { [bool](Get-Process -Name "Risk of Rain 2" -ErrorAction SilentlyContinue) }

try {
    $profileDir = Join-Path $env:APPDATA "Thunderstore Mod Manager\DataFolder\RiskOfRain2\profiles\$ProfileName"
    $dll = Join-Path $repo "bin\Release\netstandard2.1\TinkersSatchelUnofficialPatch.dll"
    $extras = @("manifest.json", "README.md", "CHANGELOG.md" | ForEach-Object { Join-Path $repo $_ })
    $patcherDir = Join-Path $profileDir "BepInEx\patchers\$Folder"
    $pluginDir = Join-Path $profileDir "BepInEx\plugins\$Folder"

    # Plugin folders to remove in the same install: plain folder names only, never this patch's own.
    $removeNames = @($RemovePluginFolder | ForEach-Object { $_ -split "," } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    foreach ($rn in $removeNames) {
        if ($rn -match '[\\/:*?"<>|]' -or $rn -eq "." -or $rn -eq "..") { throw "not a plain folder name: $rn" }
        if ($rn -eq $Folder) { throw "won't remove this patch's own folder: $rn" }
    }
    $removeDirs = @($removeNames | ForEach-Object { Join-Path $profileDir "BepInEx\plugins\$_" })

    function Assert-Fresh {
        $sources = @(Get-ChildItem -LiteralPath (Join-Path $repo "src") -Filter *.cs) + @(Get-Item -LiteralPath (Join-Path $repo "TinkersSatchelUnofficialPatch.csproj"))
        $newest = ($sources | Measure-Object -Property LastWriteTime -Maximum).Maximum
        if ((Get-Item -LiteralPath $dll).LastWriteTime -lt $newest) { throw "the DLL is older than the source; rebuild" }
    }

    Write-Log ("start: profile '$ProfileName', pid $PID" + $(if ($DryRun) { ", dry run" } else { "" }))
    $inside = Test-InsideClaudePackage
    if ($inside -and -not $DryRun) { throw "running inside the Claude desktop package; start this through Win32_Process Create" }
    if ($inside) { Write-Log "note: inside the Claude package (fine for a dry run only)" }

    if (-not (Test-Path -LiteralPath (Join-Path $profileDir "BepInEx\core\BepInEx.Preloader.dll"))) { throw "no BepInEx in profile '$ProfileName'" }
    if (-not (Test-Path -LiteralPath $dll)) { throw "build first: dotnet build -c Release" }
    foreach ($f in $extras) { if (-not (Test-Path -LiteralPath $f)) { throw "missing $f" } }
    Assert-Fresh

    $others = @(Get-ChildItem -LiteralPath (Join-Path $profileDir "BepInEx") -Recurse -Filter "TinkersSatchelUnofficialPatch.dll*" -ErrorAction SilentlyContinue |
        Where-Object { $_.DirectoryName -ne $patcherDir })
    if ($others.Count) { throw ("another copy is in the profile: " + (($others | ForEach-Object { $_.FullName }) -join "; ")) }

    $cs = @(Get-ChildItem -LiteralPath (Join-Path $profileDir "BepInEx\patchers") -Recurse -Filter "CompatShield.dll" -ErrorAction SilentlyContinue)
    Write-Log $(if ($cs.Count) { "note: CompatShield is enabled in this profile; each change whose CompatShield setting is on is left to it" } else { "CompatShield: not enabled in this profile, so the patch makes every change" })
    $mod = @(Get-ChildItem -LiteralPath (Join-Path $profileDir "BepInEx\plugins") -Recurse -Filter "TinkersSatchel.dll*" -ErrorAction SilentlyContinue)
    Write-Log $(if (-not $mod.Count) { "TinkersSatchel: not installed" } elseif ($mod[0].Name -like "*.old") { "TinkersSatchel: disabled in this profile" } else { "TinkersSatchel: installed in " + $mod[0].DirectoryName })

    if ($DryRun) {
        Write-Log "would copy the DLL to $patcherDir and the docs to $pluginDir"
        foreach ($rd in $removeDirs) {
            Write-Log $(if (Test-Path -LiteralPath $rd) { "would back up and remove $rd (" + @(Get-ChildItem -LiteralPath $rd -Recurse -File).Count + " files)" } else { "nothing to remove at $rd" })
        }
        Write-Log "RESULT dry run ok"
        exit 0
    }

    # Wait until the game has been closed for two checks in a row.
    $deadline = (Get-Date).AddHours($MaxHours)
    $waited = $false
    while ($true) {
        if (Test-GameRunning) {
            if (-not $waited) { Write-Log "waiting for Risk of Rain 2 to close"; $waited = $true }
            if ((Get-Date) -gt $deadline) { throw "the game was still running after $MaxHours h" }
            Start-Sleep -Seconds 5
            continue
        }
        Start-Sleep -Seconds 3
        if (-not (Test-GameRunning)) { break }
    }
    if ($waited) { Write-Log "game closed" }
    Assert-Fresh

    $stamp = Get-Date -Format "yyyy-MM-dd_HH-mm-ss"
    $existing = @($patcherDir, $pluginDir | Where-Object { Test-Path -LiteralPath $_ })
    if ($existing.Count) {
        $bak = Join-Path $repo "dist\backups\$stamp"
        foreach ($d in $existing) {
            $to = Join-Path $bak (Split-Path -Leaf (Split-Path -Parent $d))
            New-Item -ItemType Directory -Force -Path $to | Out-Null
            Copy-Item -LiteralPath $d -Destination $to -Recurse -Force
        }
        Write-Log "backed up the old copy to $bak"
    }

    New-Item -ItemType Directory -Force -Path $patcherDir | Out-Null
    New-Item -ItemType Directory -Force -Path $pluginDir | Out-Null
    Copy-Item -LiteralPath $dll -Destination $patcherDir -Force
    foreach ($f in $extras) { Copy-Item -LiteralPath $f -Destination $pluginDir -Force }

    $checks = [ordered]@{}
    $checks[$dll] = Join-Path $patcherDir "TinkersSatchelUnofficialPatch.dll"
    foreach ($f in $extras) { $checks[$f] = Join-Path $pluginDir (Split-Path -Leaf $f) }
    foreach ($src in @($checks.Keys)) {
        $dst = $checks[$src]
        if ((Get-FileHash -LiteralPath $src).Hash -ne (Get-FileHash -LiteralPath $dst).Hash) { throw "copy does not match: $dst" }
    }
    Write-Log ("installed: " + $checks[$dll] + " (" + (Get-Item -LiteralPath $dll).Length + " bytes) and 3 docs in $pluginDir, all hashes match")

    # Removed last, after the patch is in place; each folder is backed up and checked file by file first.
    foreach ($rd in $removeDirs) {
        if (-not (Test-Path -LiteralPath $rd)) { Write-Log "nothing to remove at $rd"; continue }
        $bakRoot = Join-Path $repo "dist\backups\$stamp\removed-plugins"
        New-Item -ItemType Directory -Force -Path $bakRoot | Out-Null
        Copy-Item -LiteralPath $rd -Destination $bakRoot -Recurse -Force
        $copy = Join-Path $bakRoot (Split-Path -Leaf $rd)
        $files = @(Get-ChildItem -LiteralPath $rd -Recurse -File)
        foreach ($f in $files) {
            $rel = $f.FullName.Substring($rd.Length).TrimStart("\")
            $b = Join-Path $copy $rel
            if (-not (Test-Path -LiteralPath $b) -or (Get-FileHash -LiteralPath $f.FullName).Hash -ne (Get-FileHash -LiteralPath $b).Hash) { throw "backup of $rd does not match at $rel; nothing removed" }
        }
        Remove-Item -LiteralPath $rd -Recurse -Force
        if (Test-Path -LiteralPath $rd) { throw "could not remove $rd" }
        Write-Log ("removed $rd (" + $files.Count + " files; backup in $copy)")
    }
    Write-Log "RESULT ok"
    exit 0
}
catch {
    Write-Log ("RESULT failed: " + $_.Exception.Message)
    exit 1
}
