# Builds the plugin and the offline checks, runs every check mode in its own process, and totals the results.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1 [-Detailed]
# Exit code 0 only when every mode ran to its RESULT line with no FAIL. SKIP lines are checks on a real DLL that wasn't
# found (a mod that isn't installed, or is disabled); they don't fail the run, but compare the count with the last run.
param([switch]$Detailed)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$harnessProj = Join-Path $root 'tests\revivetest\revivetest.csproj'
$exe = Join-Path $root 'tests\revivetest\bin\Release\net472\revivetest.exe'

function Invoke-Build([string]$project) {
    $out = @(& dotnet build $project -c Release -nologo 2>&1)
    if ($LASTEXITCODE -ne 0) {
        $out | Where-Object { $_ -match ' error ' } | Select-Object -Unique | ForEach-Object { Write-Host $_ }
        throw "Build failed: $project"
    }
}

Write-Host 'Building the plugin and the checks...'
Invoke-Build (Join-Path $root 'TinkersRevived.csproj')
Invoke-Build $harnessProj

$modeList = @(& $exe modes)
if ($LASTEXITCODE -ne 0 -or $modeList.Count -eq 0) { throw 'revivetest.exe could not list its modes' }
$modes = $modeList[0].Split(' ', [System.StringSplitOptions]::RemoveEmptyEntries)

$script:pass = 0; $script:fail = 0; $script:skip = 0; $script:broken = @()
function Add-ModeResult([string]$mode, [string[]]$lines, [int]$code) {
    $p = @($lines | Where-Object { $_ -like 'PASS *' }).Count
    $f = @($lines | Where-Object { $_ -like 'FAIL *' }).Count
    $s = @($lines | Where-Object { $_ -like 'SKIP *' }).Count
    $finished = @($lines | Where-Object { $_ -like "RESULT ${mode}:*" }).Count -gt 0
    $script:pass += $p; $script:fail += $f; $script:skip += $s
    if (-not $finished -or ($code -ne 0 -and $f -eq 0)) { $script:broken += $mode; $script:fail++ }
    Write-Host ('{0,-11} {1,3} pass  {2,2} fail  {3,2} skip{4}' -f $mode, $p, $f, $s, $(if (-not $finished) { '  (crashed before its RESULT line)' } else { '' }))
    foreach ($line in $lines) {
        if ($Detailed -or $line -like 'FAIL *' -or $line -like 'SKIP *' -or -not $finished) { Write-Host "    $line" }
    }
}

foreach ($mode in $modes) {
    $lines = @(& $exe $mode 2>&1 | ForEach-Object { "$_" })
    Add-ModeResult $mode $lines $LASTEXITCODE
}

# assets: the bundle paths and Addressables keys in tools\asset-paths.txt, checked in the installed TinkersSatchel.dll
# and the game's catalog by tools\check_assets.py. Needs Python with UnityPy; -P -E rather than -I keeps the user site.
$profileDir = if ($env:REVIVETEST_PROFILE) { $env:REVIVETEST_PROFILE } else { Join-Path $env:APPDATA 'Thunderstore Mod Manager\DataFolder\RiskOfRain2\profiles\Default\BepInEx' }
$managedDir = if ($env:REVIVETEST_MANAGED) { $env:REVIVETEST_MANAGED } else { 'C:\Program Files (x86)\Steam\steamapps\common\Risk of Rain 2\Risk of Rain 2_Data\Managed' }
$tinkersDir = Join-Path $profileDir 'plugins\ThinkInvis-TinkersSatchel'
$tinkersDll = @(if (Test-Path $tinkersDir) { Get-ChildItem $tinkersDir -Recurse -Filter 'TinkersSatchel.dll' | ForEach-Object { $_.FullName } })
$tinkersArg = if ($tinkersDll.Count -gt 0) { $tinkersDll[0] } else { Join-Path $tinkersDir 'TinkersSatchel.dll' }
$catalog = Join-Path (Split-Path -Parent $managedDir) 'StreamingAssets\aa\catalog.json'
$python = Get-Command python -ErrorAction SilentlyContinue
if (-not $python) {
    Add-ModeResult 'assets' @('SKIP  Python not found on PATH', 'RESULT assets: 0 failed, 1 skipped') 0
} else {
    $saved = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    $lines = @(& $python.Source -P -E (Join-Path $PSScriptRoot 'check_assets.py') $tinkersArg $catalog (Join-Path $PSScriptRoot 'asset-paths.txt') 2>&1 | ForEach-Object { "$_" })
    $code = $LASTEXITCODE
    $ErrorActionPreference = $saved
    Add-ModeResult 'assets' $lines $code
}
$pass = $script:pass; $fail = $script:fail; $skip = $script:skip; $broken = $script:broken

Write-Host ''
Write-Host ("TOTAL: {0} pass, {1} fail, {2} skip" -f $pass, $fail, $skip)
if ($broken.Count -gt 0) { Write-Host ('Modes that crashed: ' + ($broken -join ', ')) }
if ($fail -gt 0) { exit 1 }
exit 0
