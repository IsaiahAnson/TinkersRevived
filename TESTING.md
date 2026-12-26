# Testing log

Offline checks (both plugin and preloader patcher): `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1` (pass `-Only plugin` or `-Only patcher` to run one side, `-Detailed` for every line).

Live rounds: solo on the `Revived Test` profile first, then one multiplayer round with a friend when a batch goes to Default. Each round has a checklist issue; plugin rounds are logged here, and the preloader patcher's historical test logs (`0.1.0`–`0.2.8`) and pending live checklists (Rounds 3 and 4) live in [docs/PATCHER_TESTING.md](docs/PATCHER_TESTING.md).

## Test profile and install

The install scripts refuse to run while the game is open or from inside the Claude desktop package, so start them with `Invoke-CimMethod Win32_Process Create`. Each logs to `dist\install.log` and ends with `RESULT ok` or `RESULT failed: <why>`. `-DryRun` checks and lists without changing anything.

- `tools\make_test_profile.ps1`: copies the Default profile to `Revived Test`. `-Refresh` mirrors Default's plugins, patchers, config and `mods.yml` into an existing `Revived Test`, keeping Tinkers Revived's folders (`plugins\Mentalize-TinkersRevived`, `patchers\Mentalize-TinkersRevived`) and both config files (`Mentalize.TinkersRevived.cfg`, `Mentalize.TinkersSatchelUnofficialPatch.cfg`).
- `tools\install_on_close.ps1 -ProfileName "Revived Test" [-DebugLog] [-Enable "<section>"] [-Set "<Section>:<Key>=<Value>"] [-RemoveOldPatcher] [-RemovePluginFolder "A,B"]`: waits for the game to close, then copies `TinkersSatchelUnofficialPatch.dll` to `BepInEx\patchers\Mentalize-TinkersRevived` and `TinkersRevived.dll`, `manifest.json`, `README.md` and `CHANGELOG.md` to `BepInEx\plugins\Mentalize-TinkersRevived`.
  - `-DebugLog` turns on `DebugLog` in `Mentalize.TinkersRevived.cfg`.
  - `-Enable` sets `Enabled = true` in the named config section, such as `"Mostly-Tame Mimic"`.
  - `-Set "<Section>:<Key>=<Value>"` sets any value the same way, such as `"Scavengers Rucksack:DropChance=1"`; for two entries start it with `-Command "& '<script>' -Set 'a','b'"`, since `-File` passes them as one. A section or key with `= tab \ " ' [ ]` (BepInEx refuses them) stops it before any change.
  - `-RemoveOldPatcher` backs up and removes the legacy standalone `Mentalize-TinkersSatchel_Unofficial_Patch` folders so the patcher DLL cannot load twice.
  - Refuses `Default` unless `-AllowDefault` is passed.
- `tools\set_items_on_close.ps1`: toggles `Enabled = true|false` for TinkersSatchel's own items in `com.ThinkInvisible.TinkersSatchel.cfg` after the game closes, with a backup first.

## 2026-12-26: 0.4.0 revived content RunPilot bot round (isolated minimal profile)

Evidence level: **RunPilot bot round, isolated minimal lab profile** (game 1.5.1.1, TinkersSatchel 6.0.1, stock NavYoink, `TinkersRevived.dll` 0.4.0 + `TinkersSatchelUnofficialPatch.dll`). Does **not** replace human playtesting, `tested-in-game` labels, or a live multiplayer session with a friend (#46). All saves, registry keys, and Steam cloud files were confirmed unchanged after every run.

- Offline checks across plugin + patcher (`tools\run_tests.ps1`): clean Release build `0 warnings, 0 errors`; **1336 pass, 0 fail, 11 skip** (Plugin 465/0/11 — 11 `assets` bundle checks skipped because `UnityPy` is not installed; `gupray` 31/0/0, `itemdrone` 16/0/0; Patcher 871/0/0 alongside the separate Taunt ring fix branch, #33).
- **Combined verification (`tinkers-v04-revived`, `20261226-035927-tinkers-v04-revived`):** **PASS (14/18 + 4 LOOK)**, `0` `NullReferenceException`s, `0` TinkersRevived/Patcher errors.
  - **Defaults (#2, #3, #4, #5):** `Mostly-Tame Mimic`, `Scavenger's Rucksack`, `Gup Ray`, and `Item Drone` all logged `registered (Enabled = true ...)`.
  - **Gup Ray (#4):** `TKSATShrinkRay` corrupted into `TKREVGupRay x2`. Shooting a `LemurianBody` (`80 HP` -> `68 HP`, `0.85` fraction) split it into **2 shrunken alive copies** (`hp: 17, hpFrac: 0.85` at both `+0.4s` and `+2.0s`). Fixed during live testing: (1) `SetItemRelationships` parameter renamed to `newProviders`, (2) split copies read synchronously from `BodySplitter.spawnedBodyVelocity`, (3) `MinionOwnership.SetOwner` detaches copies before removing the original, (4) `CharacterBody.onBodyStartGlobal` reapplies the original HP fraction after `CharacterBody.Start()` resets `Networkhealth = maxHealth`, and (5) `CaptureHealthBeforeRecalc` prefix + clamp prevents `RecalculateStats()` from healing split copies by `origMax - cutMax`.
  - **Item Drone (#5):** `iscTKREVItemDroneBroken` spawned cleanly at `0.65` scale (`E Feed an item to Item Drone`). Interacting and choosing `ItemIndex.Hoof` (`options: 1`, `TKREVGupRay` excluded as VoidTier3) took `2x Hoof`, spawned the living `TKREVItemDroneBody` (`250/250 HP`), and shared `Hoof x2` visibly onto the player's HUD and model. Fixed during live testing: (1) `ItemDroneShareController` keeps `isSharing = true` while items are stored and calls `UpdateShare()` immediately in `SyncFromLedger()`, (2) `TrySwapModel` applies `visual`'s `CharacterModel.baseRendererInfos` materials (with fallback to `ItemDroneBroken` / `EquipmentDrone`) and sets `forceRenderingOff = true` on hidden vanilla renderers (eliminating magenta missing-material meshes), and (3) `TrySwapModel` strips unwired `AimAnimator`, `HurtBox`, `HurtBoxGroup`, `HealthComponent`, `CharacterModel`, and `UnityEngine.*Collider` components (eliminating `612` NREs -> `0`).
  - **Visual eye review (`LOOK` frames):** `gup-ray-split` shows both shrunken copies alive; `item-drone-broken` shows the broken drone cleanly at Equipment Drone scale (flat pale TinkersSatchel `Standard` shading); `item-drone-living` shows the non-magenta white tri-rotor drone flying with `Item Drone` portrait/HP bar and `Hoof x2` active on Commando's HUD and leg (note: subtle grey vanilla ring sits inside the drone band).
  - **Item Drone death return (`tinkers-itemdrone-death`, `20261226-041626-tinkers-itemdrone-death`):** **PASS (8/9 + 1 LOOK)**, saves unchanged. Fed `Hoof x2` (permanent `Hoof` dropped `2 -> 0`), advanced clock to `3600 s` on `Hard` with `Vagrant`/`Golem`/`Wisp` spawns until `allies.count == 0`. Confirmed `Item Drone: returned 1 stored stack(s) to owner(s)` and permanent `Hoof x2` returned to Commando's inventory (1 unrelated `RoR2.EquipmentSlot.MyFixedUpdate` NRE on quit). Still not tested live: stage transition persistence and live friend multiplayer (#46).

## 2026-12-26: combined 0.3.0 RunPilot bot rounds (isolated minimal profile)

Evidence level: **RunPilot bot round, isolated minimal lab profile** (game 1.5.1.1, TinkersSatchel 6.0.1, stock NavYoink, `TinkersRevived.dll` + `TinkersSatchelUnofficialPatch.dll` built from `main` `93871f4`). Does **not** replace human playtesting, `tested-in-game` labels, or a multiplayer session with a friend (#46). All saves, registry keys, and Steam cloud files were confirmed unchanged after every run.

- Offline checks re-run on `main` (`93871f4`): clean Release build 0 errors (2 pre-existing CS0169 warnings for unused `IceWallLaunchPad.cs` field `forceUnground`, removed in this PR); `tools\run_tests.ps1` **1255 pass, 0 fail, 11 skip** (Plugin 386/0/11 — 11 `assets` bundle checks skipped because `UnityPy` is not installed; Patcher 869/0/0).
- **v0.3.0 scope calls:** non-Seeker item displays (#32) deferred to 0.4.0+ (31 Seeker displays verified, Spare Drone Parts on Bulwark Drone confirmed visible); `HeadsetNoInventory` (#47) kept `false` (off by default, unmeasured saving); Defibrillator's other 3 heal sources (#24) ship covered by `patchtest` only (Remote Caffeinator passed live); Taunt ring color washout (#33) logged for a post-0.3.0 visual polish tweak; live friend multiplayer (#46) noted in `README.md` / `CHANGELOG.md` as not yet tested.
- **Boot (`tinkers-boot`, `20261226-020316-tinkers-boot`):** **PASS (11/11).** `Tinkers Revived 0.3.0 loaded`, `Extra equipment slots: applied`, `rebuilt 12 item setup steps`, `Seeker gets 31 of TinkersSatchel's item displays`, 0 startup/patcher/plugin errors.
- **Core plugin & patcher checks (`tinkers-checks`, `20261226-020611-tinkers-checks`):** **PASS (17/17).** Mimic copies, Rucksack set-switching (no switch when empty) and Scavenger backpack drop replacement at `DropChance=1`, `Taunt stale target:`, `Icarus missing master:`, `Config update:`, 0 `MissingMethodException`.
- **Reconfiguration & Mimic edge cases (`tinkers-plugin-reconfig`, `20261226-021243-tinkers-plugin-reconfig`):** **PASS (13/15 + 2 LOOK).** Artifact gave 2 extra slots, spawned 3 of 3 extra equipment interactables, consumed `Saw`, `Fruit`, and `CommandMissile`. Removing the sole real copied item dropped Mimic to `0 item(s)` immediately; adding one back restored `3 item(s)` after the 15 s scramble window. Printer and scrapper spawned cleanly for visual review (UI popups were not clicked by the bot).
- **Disabled-by-default check (`tinkers-plugin-off`, `20261226-023147-tinkers-plugin-off`):** **PASS (11/11).** With both `[Mostly-Tame Mimic] Enabled = false` and `[Scavengers Rucksack] Enabled = false` (even with `DropChance=1`), both logged `off, kept out of this run's drops`, with 0 Mimic copies, 0 set switches, and 0 Scavenger backpack drops.
- **Patcher Rounds 3 and 4 bot rounds:** logged in [docs/PATCHER_TESTING.md](docs/PATCHER_TESTING.md).
- **Same-PC 2-player multiplayer lab (Second Seat, for #46 — run `tinkers-pair-20261226-030319-d1945b`):**
  - Evidence level: **Second Seat same-PC 2-player lab** (loopback `127.0.0.1:7777`, noninteractive isolated desktop, `0` cursor restrictions / `0` leaked windows, `min_free_gb = 6.745`, clean GUEST-then-HOST shutdown with exit `0`, saves/settings/registry/Steam cloud confirmed unchanged before and after).
  - **Handshake & startup (both HOST and GUEST):** `Tinkers Revived 0.3.0 loaded`, `Extra equipment slots: applied`, `Removed hooks: rebuilt 12 item setup steps`, `Seeker gets 31 of TinkersSatchel's item displays`, `Item text:`, `Config update:`, `Icarus missing master:`, `Taunt visuals:`, `Chestplate material:`, `Cardboard Box icon:` all passed with `0` patcher failures, `0` plugin errors, `0` exceptions naming TinkersRevived/Patcher, and `0` version mismatches or disconnects. Both joined `golemplains` with `players=2 distinctNetIds=2` (`SeekerBody` x2, `TKREVArtifactReconfig` enabled).
  - **Replication checks (21/21 real checks passed):**
    - Artifact of Reconfiguration: both HOST and GUEST received `extraSlotItem=2` (`sets=3`), HOST logged `spawned 6 of 6 extra equipment interactables` (3 per player), and tapping equipment on GUEST consumed `Fruit` cleanly on both GUEST and HOST (`set0=None charges=0`).
    - Mostly-Tame Mimic & Scavenger's Rucksack: granting `TKREVMimic` x2 + `TKREVRucksack` x1 to both gave `sets=4` and `channeled=2` on both HOST and GUEST, while `MimicCopier` ran **only on HOST** (`copiers=1` on HOST, `copiers=0` on GUEST) with no client-side server log lines. Consuming set 0 `Fruit` on GUEST switched GUEST cleanly to set 1 (`Rucksack: PlayerMaster(Clone) switched from set 1 to set 2 of 4`, `activeSet=1 set0=None set1=Fruit` on both HOST and GUEST).
    - Client language tokens & displays: GUEST resolved `"Artifact of Reconfiguration"`, `"Mostly-Tame Mimic"`, `"Scavenger's Rucksack"`, and `37/37` TinkersSatchel item names. (The test probe's display-count assertion checked `ItemCatalog` only and read `24` items, omitting the `7` equipment displays in `SeekerDisplays.cs`; `24 + 7 = 31`, matching the `Seeker gets 31 of TinkersSatchel's item displays` log line on both HOST and GUEST.)
  - **What one PC cannot test (still needs a friend session for #46):** internet latency, packet loss, Steam lobby invites, and two separate Steam accounts.

## 2026-12-25: combined repo offline checks (0.3.0, plugin + patcher)

- Branch: `combine-unofficial-patch` (combines `main`, PR #15 Scavenger's Rucksack 0.3.0, and `TinkersSatchelUnofficialPatch` 0.2.8).
- Clean solution build (`dotnet build TinkersRevived.sln -c Release --no-incremental`): 0 errors across `plugin\TinkersRevived.csproj`, `patcher\TinkersSatchelUnofficialPatch.csproj`, `tests\revivetest\revivetest.csproj`, and `tests\patchtest\patchtest.csproj`.
- `tools\run_tests.ps1`: **1255 pass, 0 fail, 11 skip**.
  - Plugin (`revivetest` + `assets`): 386 pass, 0 fail, 11 skip (the 11 `assets` bundle checks skipped only because `UnityPy` is not installed in the Python environment; all 4 catalog key checks passed).
  - Patcher (`patchtest`, all 19 modes): 869 pass, 0 fail, 0 skip.
- `tools\install_on_close.ps1 -ProfileName "Revived Test" -RemoveOldPatcher -DryRun`: `RESULT dry run ok`; without `-RemoveOldPatcher`, safely refused because of the legacy standalone patcher DLL in `Revived Test`.
- Live testing for the combined build is still open: Round 3 for Scavenger's Rucksack (#16) and the patcher's planned Rounds 3 and 4 (see [docs/PATCHER_TESTING.md](docs/PATCHER_TESTING.md)).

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
