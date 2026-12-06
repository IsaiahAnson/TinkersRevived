<#
Turns TinkersSatchel items on or off in a Thunderstore Mod Manager profile once Risk of Rain 2 has closed, by setting
"Enabled = true|false" under each named section of BepInEx\config\com.ThinkInvisible.TinkersSatchel.cfg.
Only those Enabled lines change; the file keeps its encoding and line endings. A copy of the file goes to
dist\cfg-backups\<time>\ first.

Run it outside the Claude desktop package, or the edit lands in Claude's private copy of AppData:
  Invoke-CimMethod Win32_Process Create with
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\set_items_on_close.ps1 -ProfileName "Default" -Value true
-Sections defaults to the seven items 0.2.0 gives replacement hooks (Unstable Bomb included; it is on by default).
-DryRun reports what would change, without waiting or writing.
Log: dist\install.log; the run's last line is "RESULT ok" or "RESULT failed: <why>".
#>
param(
    [string]$ProfileName = "Default",
    [string[]]$Sections = @("Items.GoldenGear", "Items.Wrangler", "Equipments.PackBox", "Items.GoFaster", "Items.Mug", "Items.TimelostRum", "Equipments.UnstableBomb"),
    [ValidateSet("true", "false")][string]$Value = "true",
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

function Test-InsideClaudePackage {
    $cache = Join-Path $env:LOCALAPPDATA "Packages\Claude_pzs8sxrjxfjjc\LocalCache\Roaming"
    if (-not (Test-Path -LiteralPath $cache)) { return $false }
    $name = "tinkers-cfg-probe-" + [guid]::NewGuid().ToString("N") + ".tmp"
    $probe = Join-Path $cache $name
    Set-Content -LiteralPath $probe -Value "probe"
    try { return (Test-Path -LiteralPath (Join-Path $env:APPDATA $name)) }
    finally { Remove-Item -LiteralPath $probe -Force -ErrorAction SilentlyContinue }
}

function Test-GameRunning { [bool](Get-Process -Name "Risk of Rain 2" -ErrorAction SilentlyContinue) }

# Returns the new text and, per section, its old value ("missing" when the section or its Enabled line isn't there).
function Set-Enabled([string]$text, [string[]]$names, [string]$val) {
    $nl = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
    $lines = $text -split "\r?\n", -1
    $found = @{}
    $current = $null
    for ($i = 0; $i -lt $lines.Length; $i++) {
        if ($lines[$i] -match '^\[(.+)\]\s*$') { $current = $Matches[1]; continue }
        if ($current -and ($names -contains $current) -and -not $found.ContainsKey($current) -and $lines[$i] -match '^Enabled\s*=\s*(\S+)\s*$') {
            $found[$current] = $Matches[1]
            $lines[$i] = "Enabled = $val"
        }
    }
    foreach ($n in $names) { if (-not $found.ContainsKey($n)) { $found[$n] = "missing" } }
    return @(($lines -join $nl), $found)
}

try {
    $profileDir = Join-Path $env:APPDATA "Thunderstore Mod Manager\DataFolder\RiskOfRain2\profiles\$ProfileName"
    $cfg = Join-Path $profileDir "BepInEx\config\com.ThinkInvisible.TinkersSatchel.cfg"
    Write-Log ("cfg start: profile '$ProfileName', Enabled = $Value for " + ($Sections -join ", ") + ", pid $PID" + $(if ($DryRun) { ", dry run" } else { "" }))
    $inside = Test-InsideClaudePackage
    if ($inside -and -not $DryRun) { throw "running inside the Claude desktop package; start this through Win32_Process Create" }
    if (-not (Test-Path -LiteralPath $cfg)) { throw "no TinkersSatchel config in profile '$ProfileName' (start the game once with TinkersSatchel)" }

    if ($DryRun) {
        $plan = Set-Enabled ([IO.File]::ReadAllText($cfg)) $Sections $Value
        foreach ($n in $Sections) { Write-Log ("would set [$n] Enabled: " + $plan[1][$n] + " -> $Value") }
        if ($plan[1].Values -contains "missing") { throw "a section or its Enabled line is missing" }
        Write-Log "RESULT dry run ok"
        exit 0
    }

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

    $bytes = [IO.File]::ReadAllBytes($cfg)
    $bom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
    $enc = New-Object System.Text.UTF8Encoding($bom)
    $text = $enc.GetString($bytes, $(if ($bom) { 3 } else { 0 }), $bytes.Length - $(if ($bom) { 3 } else { 0 }))
    $result = Set-Enabled $text $Sections $Value
    if ($result[1].Values -contains "missing") {
        throw ("not changed, a section or its Enabled line is missing: " + (($Sections | Where-Object { $result[1][$_] -eq "missing" }) -join ", "))
    }

    $stamp = Get-Date -Format "yyyy-MM-dd_HH-mm-ss"
    $bak = Join-Path $repo "dist\cfg-backups\$stamp"
    New-Item -ItemType Directory -Force -Path $bak | Out-Null
    Copy-Item -LiteralPath $cfg -Destination $bak -Force
    Write-Log "backed up the config to $bak"

    [IO.File]::WriteAllText($cfg, $result[0], $enc)
    $check = Set-Enabled ([IO.File]::ReadAllText($cfg)) $Sections $Value
    $wrong = @($Sections | Where-Object { $check[1][$_] -ne $Value })
    if ($wrong.Count) { throw ("written, but these don't read back as $Value" + ": " + ($wrong -join ", ")) }
    foreach ($n in $Sections) { Write-Log ("[$n] Enabled: " + $result[1][$n] + " -> $Value") }
    Write-Log "RESULT ok"
    exit 0
}
catch {
    Write-Log ("RESULT failed: " + $_.Exception.Message)
    exit 1
}
