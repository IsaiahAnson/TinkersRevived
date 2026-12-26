<#
Installs Tinkers Revived (both the plugin and its TinkersSatchel preloader patcher) into a Thunderstore Mod Manager
profile once Risk of Rain 2 has closed, in the layout a mod manager uses for a release zip:
  BepInEx\patchers\Mentalize-TinkersRevived\TinkersSatchelUnofficialPatch.dll
  BepInEx\plugins\Mentalize-TinkersRevived\TinkersRevived.dll, manifest.json, README.md, CHANGELOG.md
mods.yml is not touched, so the manager does not list it (BepInEx still loads both DLLs).
Nothing else in the profile changes, except Tinkers Revived's own config file with -DebugLog, -Enable or -Set,
folders named in -RemovePluginFolder, and the legacy separate patcher folder when -RemoveOldPatcher is passed.

Run it outside the Claude desktop package, or the files land in Claude's private copy of AppData:
  Invoke-CimMethod Win32_Process Create with
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\install_on_close.ps1 -ProfileName "Revived Test" [-DebugLog] [-Enable "Mostly-Tame Mimic"] [-Set "Scavengers Rucksack:DropChance=1"] [-RemoveOldPatcher]
-DebugLog sets [General] DebugLog = true in that profile's Mentalize.TinkersRevived.cfg (made if missing).
-Enable sets Enabled = true under each named [section] of that file, adding the section if it's missing. Nothing else changes.
-Set "<Section>:<Key>=<Value>" sets Key = Value under [Section] the same way, after -Enable. An entry with no ":" or no "="
  stops the run before any change, and so does a section or key BepInEx refuses (= tab \ " ' [ ]): write
  "Scavengers Rucksack", not "Scavenger's Rucksack". For more than one -Set entry, start it with -Command "& '<script>' -Set 'a','b'":
  -File passes "a,b" as one entry.
-RemovePluginFolder "A,B" removes BepInEx\plugins\A and \B in the same install (for example a test helper). Each is copied
  to dist\backups\<time>\removed-plugins first and checked file by file.
-RemoveOldPatcher backs up and removes the legacy standalone Mentalize-TinkersSatchel_Unofficial_Patch folders from
  BepInEx\patchers and BepInEx\plugins so the patcher DLL cannot load twice.
-ProfileName Default is refused unless -AllowDefault is passed.
-DryRun runs the checks now, without waiting or copying. A profile that doesn't exist yet is only a note then.
Log: dist\install.log; the run's last line is "RESULT ok", "RESULT dry run ok" or "RESULT failed: <why>".
#>
param(
    [string]$ProfileName = "Revived Test",
    [string]$Folder = "Mentalize-TinkersRevived",
    [double]$MaxHours = 12,
    [switch]$DebugLog,
    [string[]]$Enable = @(),
    [string[]]$Set = @(),
    [string[]]$RemovePluginFolder = @(),
    [switch]$RemoveOldPatcher,
    [switch]$AllowDefault,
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
    $name = "tinkers-revived-probe-" + [guid]::NewGuid().ToString("N") + ".tmp"
    $probe = Join-Path $cache $name
    Set-Content -LiteralPath $probe -Value "probe"
    try { return (Test-Path -LiteralPath (Join-Path $env:APPDATA $name)) }
    finally { Remove-Item -LiteralPath $probe -Force -ErrorAction SilentlyContinue }
}

function Test-GameRunning { [bool](Get-Process -Name "Risk of Rain 2" -ErrorAction SilentlyContinue) }

# Sets DebugLog = true, keeping every other line. BepInEx fills in the rest of the file on the next launch.
function Set-DebugLog([string]$cfg) {
    $utf8 = New-Object System.Text.UTF8Encoding($false)
    if (Test-Path -LiteralPath $cfg) {
        $text = [IO.File]::ReadAllText($cfg)
        if ($text -match '(?m)^DebugLog\s*=') { $text = $text -replace '(?m)^DebugLog\s*=.*$', 'DebugLog = true' }
        else { $text = $text.TrimEnd() + "`r`n`r`n[General]`r`nDebugLog = true`r`n" }
    }
    else {
        New-Item -ItemType Directory -Force -Path (Split-Path $cfg) | Out-Null
        $text = "[General]`r`nDebugLog = true`r`n"
    }
    [IO.File]::WriteAllText($cfg, $text, $utf8)
}

# Sets key = value under [section] only, adding the key or the section if missing. Every other line stays as it is.
function Set-SectionValue([string]$cfg, [string]$section, [string]$key, [string]$value) {
    $utf8 = New-Object System.Text.UTF8Encoding($false)
    $lines = New-Object System.Collections.Generic.List[string]
    if (Test-Path -LiteralPath $cfg) { $lines.AddRange([string[]]([IO.File]::ReadAllLines($cfg))) }
    else { New-Item -ItemType Directory -Force -Path (Split-Path $cfg) | Out-Null }
    $header = -1
    for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i].Trim() -eq "[$section]") { $header = $i; break } }
    if ($header -lt 0) {
        while ($lines.Count -gt 0 -and $lines[$lines.Count - 1].Trim() -eq "") { $lines.RemoveAt($lines.Count - 1) }
        if ($lines.Count -gt 0) { $lines.Add("") }
        $lines.Add("[$section]")
        $lines.Add("$key = $value")
    }
    else {
        $found = $false
        $pattern = '^\s*' + [regex]::Escape($key) + '\s*='
        for ($i = $header + 1; $i -lt $lines.Count -and -not $lines[$i].TrimStart().StartsWith("["); $i++) {
            if ($lines[$i] -match $pattern) { $lines[$i] = "$key = $value"; $found = $true; break }
        }
        if (-not $found) { $lines.Insert($header + 1, "$key = $value") }
    }
    [IO.File]::WriteAllText($cfg, (($lines -join "`r`n") + "`r`n"), $utf8)
}

function Remove-FolderBackedUp([string]$targetDir, [string]$bakParent) {
    if (-not (Test-Path -LiteralPath $targetDir)) { Write-Log "nothing to remove at $targetDir"; return }
    New-Item -ItemType Directory -Force -Path $bakParent | Out-Null
    Copy-Item -LiteralPath $targetDir -Destination $bakParent -Recurse -Force
    $copy = Join-Path $bakParent (Split-Path -Leaf $targetDir)
    $files = @(Get-ChildItem -LiteralPath $targetDir -Recurse -File)
    foreach ($f in $files) {
        $rel = $f.FullName.Substring($targetDir.Length).TrimStart("\")
        $b = Join-Path $copy $rel
        if (-not (Test-Path -LiteralPath $b) -or (Get-FileHash -LiteralPath $f.FullName).Hash -ne (Get-FileHash -LiteralPath $b).Hash) {
            throw "backup of $targetDir does not match at $rel; nothing removed"
        }
    }
    Remove-Item -LiteralPath $targetDir -Recurse -Force
    if (Test-Path -LiteralPath $targetDir) { throw "could not remove $targetDir" }
    Write-Log ("removed $targetDir (" + $files.Count + " files; backup in $copy)")
}

try {
    $profileDir = Join-Path $env:APPDATA "Thunderstore Mod Manager\DataFolder\RiskOfRain2\profiles\$ProfileName"
    $pluginDll = Join-Path $repo "plugin\bin\Release\netstandard2.1\TinkersRevived.dll"
    $patcherDll = Join-Path $repo "patcher\bin\Release\netstandard2.1\TinkersSatchelUnofficialPatch.dll"
    $extras = @("manifest.json", "README.md", "CHANGELOG.md" | ForEach-Object { Join-Path $repo $_ })
    $pluginDir = Join-Path $profileDir "BepInEx\plugins\$Folder"
    $patcherDir = Join-Path $profileDir "BepInEx\patchers\$Folder"
    $legacyFolder = "Mentalize-TinkersSatchel_Unofficial_Patch"
    $legacyPatcherDir = Join-Path $profileDir "BepInEx\patchers\$legacyFolder"
    $legacyPluginDir = Join-Path $profileDir "BepInEx\plugins\$legacyFolder"
    $cfg = Join-Path $profileDir "BepInEx\config\Mentalize.TinkersRevived.cfg"

    # Plugin folders to remove in the same install: plain folder names only, never this mod's own.
    $removeNames = @($RemovePluginFolder | ForEach-Object { $_ -split "," } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    foreach ($rn in $removeNames) {
        if ($rn -match '[\\/:*?"<>|]' -or $rn -eq "." -or $rn -eq "..") { throw "not a plain folder name: $rn" }
        if ($rn -eq $Folder) { throw "won't remove this mod's own folder: $rn" }
    }
    $removeDirs = @($removeNames | ForEach-Object { Join-Path $profileDir "BepInEx\plugins\$_" })

    function Assert-Fresh {
        $pluginSources = @(Get-ChildItem -LiteralPath (Join-Path $repo "plugin\src") -Filter *.cs) + @(Get-Item -LiteralPath (Join-Path $repo "plugin\TinkersRevived.csproj"))
        $pluginNewest = ($pluginSources | Measure-Object -Property LastWriteTime -Maximum).Maximum
        if ((Get-Item -LiteralPath $pluginDll).LastWriteTime -lt $pluginNewest) { throw "TinkersRevived.dll is older than its source; rebuild (dotnet build -c Release)" }

        $patcherSources = @(Get-ChildItem -LiteralPath (Join-Path $repo "patcher\src") -Filter *.cs) + @(Get-Item -LiteralPath (Join-Path $repo "patcher\TinkersSatchelUnofficialPatch.csproj"))
        $patcherNewest = ($patcherSources | Measure-Object -Property LastWriteTime -Maximum).Maximum
        if ((Get-Item -LiteralPath $patcherDll).LastWriteTime -lt $patcherNewest) { throw "TinkersSatchelUnofficialPatch.dll is older than its source; rebuild (dotnet build -c Release)" }
    }

    Write-Log ("install: profile '$ProfileName', pid $PID" + $(if ($DebugLog) { ", debug log on" } else { "" }) + $(if ($Enable.Count) { ", enable " + ($Enable -join ", ") } else { "" }) + $(if ($Set.Count) { ", set " + ($Set -join ", ") } else { "" }) + $(if ($RemoveOldPatcher) { ", remove old patcher" } else { "" }) + $(if ($DryRun) { ", dry run" } else { "" }))
    if ($ProfileName -eq "Default" -and -not $AllowDefault) { throw "refusing to install into Default without -AllowDefault" }
    # BepInEx refuses these in section and key names, and a cfg holding one stops the whole plugin from loading.
    $badName = '[=\t\\"''\[\]\r\n]'
    foreach ($section in $Enable) { if ($section -match $badName -or -not $section.Trim()) { throw "not a section name BepInEx accepts (no = tab \ "" ' [ ]): '$section'" } }
    # -Enable first, then -Set, so a -Set entry for the same key wins.
    $values = New-Object System.Collections.Generic.List[object]
    foreach ($section in $Enable) { $values.Add([pscustomobject]@{ Section = $section; Key = "Enabled"; Value = "true" }) }
    foreach ($entry in $Set) {
        $colon = $entry.IndexOf(":")
        $equals = if ($colon -ge 0) { $entry.IndexOf("=", $colon) } else { -1 }
        if ($colon -lt 0 -or $equals -lt 0) { throw "not a -Set entry (want <Section>:<Key>=<Value>): '$entry'" }
        $section = $entry.Substring(0, $colon).Trim()
        $key = $entry.Substring($colon + 1, $equals - $colon - 1).Trim()
        $value = $entry.Substring($equals + 1).Trim()
        if (-not $section -or $section -match $badName) { throw "not a section name BepInEx accepts (no = tab \ "" ' [ ]) in -Set entry: '$entry'" }
        if (-not $key -or $key -match $badName -or $value -match '[\r\n]') { throw "not a key and value BepInEx accepts in -Set entry: '$entry'" }
        $values.Add([pscustomobject]@{ Section = $section; Key = $key; Value = $value })
    }
    $enableNote = ($values | ForEach-Object { " and set [$($_.Section)] $($_.Key) = $($_.Value)" }) -join ""
    $inside = Test-InsideClaudePackage
    if ($inside -and -not $DryRun) { throw "running inside the Claude desktop package; start this through Win32_Process Create" }
    if ($inside) { Write-Log "note: inside the Claude package (fine for a dry run only)" }

    if (-not (Test-Path -LiteralPath $pluginDll)) { throw "build first: dotnet build -c Release (missing $pluginDll)" }
    if (-not (Test-Path -LiteralPath $patcherDll)) { throw "build first: dotnet build -c Release (missing $patcherDll)" }
    foreach ($f in $extras) { if (-not (Test-Path -LiteralPath $f)) { throw "missing $f" } }
    Assert-Fresh

    $profileReady = Test-Path -LiteralPath (Join-Path $profileDir "BepInEx\core\BepInEx.Preloader.dll")
    if (-not $profileReady) {
        if (-not $DryRun) { throw "no BepInEx in profile '$ProfileName' (make it with tools\make_test_profile.ps1)" }
        Write-Log "note: profile '$ProfileName' doesn't exist yet; tools\make_test_profile.ps1 makes it"
    }
    else {
        $otherPlugins = @(Get-ChildItem -LiteralPath (Join-Path $profileDir "BepInEx") -Recurse -Filter "TinkersRevived.dll*" -ErrorAction SilentlyContinue |
            Where-Object { $_.DirectoryName -ne $pluginDir })
        if ($otherPlugins.Count) { throw ("another copy of TinkersRevived.dll is in the profile: " + (($otherPlugins | ForEach-Object { $_.FullName }) -join "; ")) }

        $otherPatchers = @(Get-ChildItem -LiteralPath (Join-Path $profileDir "BepInEx") -Recurse -Filter "TinkersSatchelUnofficialPatch.dll*" -ErrorAction SilentlyContinue |
            Where-Object { $_.DirectoryName -ne $patcherDir -and -not ($RemoveOldPatcher -and $_.DirectoryName -eq $legacyPatcherDir) })
        if ($otherPatchers.Count) {
            $hint = if ($otherPatchers | Where-Object { $_.DirectoryName -eq $legacyPatcherDir }) { " (pass -RemoveOldPatcher to back up and replace the legacy standalone patcher folder)" } else { "" }
            throw ("another copy of TinkersSatchelUnofficialPatch.dll is in the profile: " + (($otherPatchers | ForEach-Object { $_.FullName }) -join "; ") + $hint)
        }

        $cs = @(Get-ChildItem -LiteralPath (Join-Path $profileDir "BepInEx\patchers") -Recurse -Filter "CompatShield.dll" -ErrorAction SilentlyContinue)
        Write-Log $(if ($cs.Count) { "note: CompatShield is enabled in this profile; each patcher change whose CompatShield setting is on is left to it" } else { "CompatShield: not enabled in this profile, so the patcher makes every change" })

        $plugins = Join-Path $profileDir "BepInEx\plugins"
        $mod = @(Get-ChildItem -LiteralPath $plugins -Recurse -Filter "TinkersSatchel.dll*" -ErrorAction SilentlyContinue)
        Write-Log $(if (-not $mod.Count) { "TinkersSatchel: not installed; BepInEx will skip Tinkers Revived" } elseif ($mod[0].Name -like "*.old") { "TinkersSatchel: disabled in this profile; BepInEx will skip Tinkers Revived" } else { "TinkersSatchel: installed in " + $mod[0].DirectoryName })
        $missing = @("Core", "ContentManagement", "Items", "Language" | Where-Object { -not (Test-Path -LiteralPath (Join-Path $plugins "RiskofThunder-R2API_$_\R2API.$_\R2API.$_.dll")) })
        Write-Log $(if ($missing.Count) { "note: R2API modules missing: " + ($missing -join ", ") + "; BepInEx will skip Tinkers Revived" } else { "R2API: Core, ContentManagement, Items and Language installed" })
    }

    if ($DryRun) {
        Write-Log ("would copy TinkersSatchelUnofficialPatch.dll to $patcherDir, TinkersRevived.dll and 3 docs to $pluginDir" + $(if ($DebugLog) { " and set DebugLog = true" } else { "" }) + $enableNote + $(if ($DebugLog -or $values.Count) { " in $cfg" } else { "" }))
        if ($RemoveOldPatcher) {
            foreach ($ld in @($legacyPatcherDir, $legacyPluginDir)) {
                Write-Log $(if (Test-Path -LiteralPath $ld) { "would back up and remove legacy folder $ld (" + @(Get-ChildItem -LiteralPath $ld -Recurse -File).Count + " files)" } else { "no legacy folder at $ld" })
            }
        }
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
    Copy-Item -LiteralPath $patcherDll -Destination $patcherDir -Force
    Copy-Item -LiteralPath $pluginDll -Destination $pluginDir -Force
    foreach ($f in $extras) { Copy-Item -LiteralPath $f -Destination $pluginDir -Force }

    $checks = [ordered]@{}
    $checks[$patcherDll] = Join-Path $patcherDir "TinkersSatchelUnofficialPatch.dll"
    $checks[$pluginDll] = Join-Path $pluginDir "TinkersRevived.dll"
    foreach ($f in $extras) { $checks[$f] = Join-Path $pluginDir (Split-Path -Leaf $f) }
    foreach ($src in @($checks.Keys)) {
        $dst = $checks[$src]
        if ((Get-FileHash -LiteralPath $src).Hash -ne (Get-FileHash -LiteralPath $dst).Hash) { throw "copy does not match: $dst" }
    }
    Write-Log ("installed: " + $checks[$patcherDll] + " (" + (Get-Item -LiteralPath $patcherDll).Length + " bytes), " + $checks[$pluginDll] + " (" + (Get-Item -LiteralPath $pluginDll).Length + " bytes) and 3 docs, all hashes match")

    if ($RemoveOldPatcher) {
        Remove-FolderBackedUp $legacyPatcherDir (Join-Path $repo "dist\backups\$stamp\legacy-patchers")
        Remove-FolderBackedUp $legacyPluginDir (Join-Path $repo "dist\backups\$stamp\legacy-plugins")
    }
    foreach ($rd in $removeDirs) {
        Remove-FolderBackedUp $rd (Join-Path $repo "dist\backups\$stamp\removed-plugins")
    }

    if ($DebugLog) {
        Set-DebugLog $cfg
        Write-Log "set DebugLog = true in $cfg"
    }
    foreach ($v in $values) {
        Set-SectionValue $cfg $v.Section $v.Key $v.Value
        Write-Log "set [$($v.Section)] $($v.Key) = $($v.Value) in $cfg"
    }
    Write-Log "RESULT ok"
    exit 0
}
catch {
    Write-Log ("RESULT failed: " + $_.Exception.Message)
    exit 1
}
