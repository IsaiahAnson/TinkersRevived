# Testing log

Offline checks: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`.

Live rounds: solo on the `Revived Test` profile first, then one multiplayer round with a friend when a batch goes to Default. Each round has a checklist issue; results are logged here.

## Test profile and install

Both scripts refuse to run while the game is open or from inside the Claude desktop package, so start them with `Invoke-CimMethod Win32_Process Create`. Each logs to `dist\install.log` and ends with `RESULT ok` or `RESULT failed: <why>`. `-DryRun` checks and lists without changing anything.

- `tools\make_test_profile.ps1`: copies the Default profile to `Revived Test`. `-Refresh` mirrors Default's plugins, patchers, config and `mods.yml` into an existing `Revived Test`, keeping Tinkers Revived's folder and config.
- `tools\install_on_close.ps1 -ProfileName "Revived Test" [-DebugLog] [-Enable "<section>"]`: waits for the game to close, then copies the built DLL, `manifest.json`, `README.md` and `CHANGELOG.md` to `BepInEx\plugins\Mentalize-TinkersRevived`. `-DebugLog` turns on `DebugLog` in that profile's config. `-Enable` sets `Enabled = true` in the named config section, such as `"Mostly-Tame Mimic"`. It refuses Default unless `-AllowDefault` is passed.

## Round 1: 0.1.0, solo on Revived Test

- Checklist: #8. Build: PR #7, offline checks 133 pass, 0 fail, 0 skip.
- 2026-12-06, 7:42 PM: `Revived Test` made from Default (189 plugin folders), 0.1.0 installed with `DebugLog = true`, both `RESULT ok`. Default not touched.
- 2026-12-06, about 8:00 to 8:11 PM, part 1 (Sacrifice on; Bazaar, then Shattered Abodes): startup lines, lobby, extra slots given, used-up equipment, Tricorn and no barrels in the Bazaar all passed; no errors name TinkersRevived. Shattered Abodes spawned 2 of 3: under Sacrifice the multishop pick was refused on a stage that doesn't offer one (#12).
- 8:25 PM: #12 fixed (a refused multishop becomes a barrel; 144 offline checks) and reinstalled on `Revived Test`, `RESULT ok`.
- 2026-12-07, about 3:30 to 3:47 AM, part 2 (build b4af9ee; Sacrifice on; Bazaar, Shattered Abodes, then a short run with the artifact off). Everything passed, and no errors name TinkersRevived.
  - Switching: Interact plus Equipment cycles through all three. Both HUDs (the game's and RiskUI) show only the current and the next equipment, by the game's design.
  - Totem of Sacrifice: kept on the first press and used up when placed. The game turns it into nothing, so no `used up` line is logged.
  - Equipment Drone: kept its equipment.
  - Shattered Abodes: logged `spawned 3 of 3 ... (under Sacrifice: multishops swapped for barrels 1, skipped 0)`.
  - Bazaar: no `spawned` line.
  - Saved lobby artifacts: unchanged.
  - Artifact-off run: no slots given and no Reconfiguration lines (about 35 seconds in the Bazaar).
- Result: round 1 passed. #8 is closed, #1 and #12 are labeled `tested-in-game`, and tag `round-1` is on b4af9ee.

## Round 2: 0.2.0, solo on Revived Test

- Checklist: #14. Build: PR #13, offline checks 308 pass, 0 fail, 0 skip.
- 2026-12-07, 4:56 AM: install armed with `-DebugLog -Enable "Mostly-Tame Mimic"`. It waits for the game to close, then copies 0.2.0 into `Revived Test` and turns the Mimic on there. Default not touched.
- 5:32 AM: the game closed and 0.2.0 installed, `RESULT ok`: DLL and docs hashes match, `DebugLog = true` and `[Mostly-Tame Mimic] Enabled = true` set in that profile's config. Old copy backed up to `dist\backups\2026-12-07_05-32-04`. Not played yet.
