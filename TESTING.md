# Testing log

Offline checks: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`.

Live rounds: solo on the `Revived Test` profile first, then one multiplayer round with a friend when a batch goes to Default. Each round has a checklist issue; results are logged here.

## Test profile and install

Both scripts refuse to run while the game is open or from inside the Claude desktop package, so start them with `Invoke-CimMethod Win32_Process Create`. Each logs to `dist\install.log` and ends with `RESULT ok` or `RESULT failed: <why>`. `-DryRun` checks and lists without changing anything.

- `tools\make_test_profile.ps1`: copies the Default profile to `Revived Test`. `-Refresh` mirrors Default's plugins, patchers, config and `mods.yml` into an existing `Revived Test`, keeping Tinkers Revived's folder and config.
- `tools\install_on_close.ps1 -ProfileName "Revived Test" [-DebugLog]`: waits for the game to close, then copies the built DLL, `manifest.json`, `README.md` and `CHANGELOG.md` to `BepInEx\plugins\Mentalize-TinkersRevived`. `-DebugLog` turns on `DebugLog` in that profile's config. It refuses Default unless `-AllowDefault` is passed.

## Round 1: 0.1.0, solo on Revived Test

- Checklist: #8. Build: PR #7, offline checks 133 pass, 0 fail, 0 skip.
- 2026-12-06, 7:42 PM: `Revived Test` made from Default (189 plugin folders), 0.1.0 installed with `DebugLog = true`, both `RESULT ok`. Default not touched.
- 2026-12-06, about 8:00 to 8:11 PM, part 1 (Sacrifice on; Bazaar, then Shattered Abodes): startup lines, lobby, extra slots given, used-up equipment, Tricorn and no barrels in the Bazaar all passed; no errors name TinkersRevived. Shattered Abodes spawned 2 of 3: under Sacrifice the multishop pick was refused on a stage that doesn't offer one (#12).
- 8:25 PM: #12 fixed (a refused multishop becomes a barrel; 144 offline checks) and reinstalled on `Revived Test`, `RESULT ok`.
- Still to test: switching slots, Totem of Sacrifice, Equipment Drone, saved lobby artifacts, a run with the artifact off, and `spawned 3 of 3` on a Sacrifice stage.
