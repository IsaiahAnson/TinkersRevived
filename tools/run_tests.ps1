# Builds the plugin, the preloader patcher, and both offline check suites, runs every check mode in its own process,
# and totals the results.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1 [-Detailed] [-Only all|plugin|patcher]
# Exit code 0 only when every mode ran to its RESULT line with no FAIL. SKIP lines are checks on a real DLL or optional
# Python package that wasn't found; they don't fail the run, but compare the count with the last run.
param(
    [switch]$Detailed,
    [ValidateSet('all', 'plugin', 'patcher')][string]$Only = 'all'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Invoke-Build([string]$project) {
    $out = @(& dotnet build $project -c Release -nologo 2>&1)
    if ($LASTEXITCODE -ne 0) {
        $out | Where-Object { $_ -match ' error ' } | Select-Object -Unique | ForEach-Object { Write-Host $_ }
        throw "Build failed: $project"
    }
}

$script:pass = 0; $script:fail = 0; $script:skip = 0; $script:broken = @()
function Add-ModeResult([string]$suite, [string]$mode, [string[]]$lines, [int]$code) {
    $p = @($lines | Where-Object { $_ -like 'PASS *' }).Count
    $f = @($lines | Where-Object { $_ -like 'FAIL *' }).Count
    $s = @($lines | Where-Object { $_ -like 'SKIP *' }).Count
    $finished = @($lines | Where-Object { $_ -like "RESULT ${mode}:*" }).Count -gt 0
    $script:pass += $p; $script:fail += $f; $script:skip += $s
    if (-not $finished -or ($code -ne 0 -and $f -eq 0)) { $script:broken += "$suite/$mode"; $script:fail++ }
    Write-Host ('{0,-11} {1,3} pass  {2,2} fail  {3,2} skip{4}' -f $mode, $p, $f, $s, $(if (-not $finished) { '  (crashed before its RESULT line)' } else { '' }))
    foreach ($line in $lines) {
        if ($Detailed -or $line -like 'FAIL *' -or $line -like 'SKIP *' -or -not $finished) { Write-Host "    $line" }
    }
}

if ($Only -in @('all', 'plugin')) {
    $pluginProj = Join-Path $root 'plugin\TinkersRevived.csproj'
    $reviveProj = Join-Path $root 'tests\revivetest\revivetest.csproj'
    $reviveExe = Join-Path $root 'tests\revivetest\bin\Release\net472\revivetest.exe'

    Write-Host '=== Plugin (TinkersRevived / revivetest) ==='
    Write-Host 'Building the plugin and revivetest...'
    Invoke-Build $pluginProj
    Invoke-Build $reviveProj

    $beforeP = $script:pass; $beforeF = $script:fail; $beforeS = $script:skip
    $modeList = @(& $reviveExe modes)
    if ($LASTEXITCODE -ne 0 -or $modeList.Count -eq 0) { throw 'revivetest.exe could not list its modes' }
    $modes = $modeList[0].Split(' ', [System.StringSplitOptions]::RemoveEmptyEntries)
    foreach ($mode in $modes) {
        $lines = @(& $reviveExe $mode 2>&1 | ForEach-Object { "$_" })
        Add-ModeResult 'revivetest' $mode $lines $LASTEXITCODE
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
        Add-ModeResult 'revivetest' 'assets' @('SKIP  Python not found on PATH', 'RESULT assets: 0 failed, 1 skipped') 0
    } else {
        $saved = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
        $lines = @(& $python.Source -P -E (Join-Path $PSScriptRoot 'check_assets.py') $tinkersArg $catalog (Join-Path $PSScriptRoot 'asset-paths.txt') 2>&1 | ForEach-Object { "$_" })
        $code = $LASTEXITCODE
        $ErrorActionPreference = $saved
        Add-ModeResult 'revivetest' 'assets' $lines $code
    }
    Write-Host ("Plugin subtotal: {0} pass, {1} fail, {2} skip" -f ($script:pass - $beforeP), ($script:fail - $beforeF), ($script:skip - $beforeS))
    if ($Only -eq 'all') { Write-Host '' }
}

if ($Only -in @('all', 'patcher')) {
    $patcherProj = Join-Path $root 'patcher\TinkersSatchelUnofficialPatch.csproj'
    $patchProj = Join-Path $root 'tests\patchtest\patchtest.csproj'
    $patchExe = Join-Path $root 'tests\patchtest\bin\Release\net472\patchtest.exe'

    Write-Host '=== Patcher (TinkersSatchelUnofficialPatch / patchtest) ==='
    Write-Host 'Building the patcher and patchtest...'
    Invoke-Build $patcherProj
    Invoke-Build $patchProj

    $beforeP = $script:pass; $beforeF = $script:fail; $beforeS = $script:skip
    $modeList = @(& $patchExe modes)
    if ($LASTEXITCODE -ne 0 -or $modeList.Count -eq 0) { throw 'patchtest.exe could not list its modes' }
    $modes = $modeList[0].Split(' ', [System.StringSplitOptions]::RemoveEmptyEntries)
    foreach ($mode in $modes) {
        $lines = @(& $patchExe $mode 2>&1 | ForEach-Object { "$_" })
        Add-ModeResult 'patchtest' $mode $lines $LASTEXITCODE
    }
    Write-Host ("Patcher subtotal: {0} pass, {1} fail, {2} skip" -f ($script:pass - $beforeP), ($script:fail - $beforeF), ($script:skip - $beforeS))
}

Write-Host ''
Write-Host ("TOTAL: {0} pass, {1} fail, {2} skip" -f $script:pass, $script:fail, $script:skip)
if ($script:broken.Count -gt 0) { Write-Host ('Modes that crashed: ' + ($script:broken -join ', ')) }
if ($script:fail -gt 0) { exit 1 }
exit 0
