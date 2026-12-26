# Testing log

Offline checks: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`.

Live rounds: solo on the `Revived Test` profile first, then one multiplayer round with a friend when a batch goes to Default. Each round has a checklist issue; results are logged here.

## Test profile and install

Both scripts refuse to run while the game is open or from inside the Claude desktop package, so start them with `Invoke-CimMethod Win32_Process Create`. Each logs to `dist\install.log` and ends with `RESULT ok` or `RESULT failed: <why>`. `-DryRun` checks and lists without changing anything.

- `tools\make_test_profile.ps1`: copies the Default profile to `Revived Test`. `-Refresh` mirrors Default's plugins, patchers, config and `mods.yml` into an existing `Revived Test`, keeping Tinkers Revived's folder and config.
- `tools\install_on_close.ps1 -ProfileName "Revived Test" [-DebugLog] [-Enable "<section>"]`: waits for the game to close, then copies the built DLL, `manifest.json`, `README.md` and `CHANGELOG.md` to `BepInEx\plugins\Mentalize-TinkersRevived`. `-DebugLog` turns on `DebugLog` in that profile's config. `-Enable` sets `Enabled = true` in the named config section, such as `"Mostly-Tame Mimic"`. `-Set "<Section>:<Key>=<Value>"` sets any value the same way, such as `"Scavengers Rucksack:DropChance=1"`; for two entries start it with `-Command "& '<script>' -Set 'a','b'"`, since `-File` passes them as one. A section or key with `= tab \ " ' [ ]` (BepInEx refuses them) stops it before any change. It refuses Default unless `-AllowDefault` is passed.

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
- 5:32 AM: the game closed and 0.2.0 installed, `RESULT ok`: DLL and docs hashes match, `DebugLog = true` and `[Mostly-Tame Mimic] Enabled = true` set in that profile's config. Old copy backed up to `dist\backups\2026-12-07_05-32-04`.
- 2:41 to 2:53 PM: two short runs in the Bazaar with the Mimic on. The results are in the comment on #14, and 11 of its 15 boxes are checked.
  - Pass: the startup lines, the copies right away and every 15 s, the reshuffle the moment a copied item goes to the scrapper, all copies gone after scrapping every Mimic, the scrapper offering only real items, no errors from TinkersRevived.
  - Engineer turrets pass. Two turrets were out for 3.5 minutes while Mentalize held 6 Mimics, and only the player's copier logged `now copies` lines.
  - Drifter's Hoard can't be reached in normal play. The game's 1.5.1 code has the Hoard as a Drifter special with no name or description, and it isn't in the loadout. The Drone Upgrade Station takes one item per offer and lists only items you really hold, so copies can't become real items there. No GameGuards fix needed.
  - Still open: the Mimic-off run, the printer check, the white chest drop.

## Round 3: 0.3.0, solo on Revived Test

- Checklist: #16. Build: PR #15 (dc67124), offline checks 397 pass, 0 fail, 0 skip.
- 2026-12-07, 4:07 PM: with the game closed, 0.3.0 installed with `-DebugLog -Enable "Scavengers Rucksack" -Set "Scavengers Rucksack:DropChance=1"`, `RESULT ok`. DLL and docs hashes match. The config now has `[Scavengers Rucksack] Enabled = true` and `DropChance = 1`, and `[Mostly-Tame Mimic] Enabled = true` stays from round 2. Old copy backed up to `dist\backups\2026-12-07_16-07-08`. Default not touched.
- After the drop check, `DropChance` goes back to 0.05 the same way.
