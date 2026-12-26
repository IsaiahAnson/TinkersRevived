# Changelog

## 0.4.0

- Gup Ray is back (#4), enabled by default (turn it off with `[Gup Ray] Enabled = false`): a void red item corrupting TinkersSatchel's Shrink Ray. Hitting an enemy splits it into 2 smaller, weaker copies (`25%` health/damage, `50%` size/speed per split) via `BodySplitter`, propagating `CombatSquad` membership before quietly removing the original (no death event / Sacrifice farm).
- New settings: `[Gup Ray] Enabled` (true), `SplitCooldown` (5), `SplitLimit` (20).
- Item Drone is back (#5), enabled by default (turn it off with `[Item Drone] Enabled = false`): clones Equipment Drone with a scrapper-style item picker (`up to 5 white, 3 green, or 1 other allowed permanent item`), shares fed items within `60 m` via a safe `ItemShareController` subclass, registers `canScrap = false` and `canCombine = false` for Alloyed Collective safety, persists across stages, and returns fed items to the player on death.
- New settings: `[Item Drone] Enabled` (true), `ShareRange` (60), `ShareCheckFrequency` (1), `ShareWithMinions` (false), `ReturnItemsOnDeath` (true).
- Adds `R2API.Prefab` and `R2API.Director` hard dependencies.
- **Taunt ring color fix (`#33`):** keeps `MercExposeEffect`'s original `_RemapTex` (`texRampHuntress`), lowers `_Boost` to `0.6`, and applies a saturated orange-red tint (`RingR=1, RingG=0.12, RingB=0`) so the ring reads orange-amber instead of cream/white with zero square artifact.
- **New opt-in ideas (off by default in `[8. Optional ideas]`):**
  - `PinballVelocityLead` (`#24`): Pinball Wizard bouncing projectiles lead moving targets using their velocity (capped at `2 s` ahead, original speed preserved).
  - `WranglerAimAssist` (`#26`): RC Controller snaps boosted drones and turrets onto living enemies within `8°` and `200 m` of your aim ray with clear world line of sight.
- **Note:** 0.4.0 hasn't been tested in live multiplayer with another player yet (see [TESTING.md](TESTING.md)).
- Version bumped to `0.4.0` because new registered content changes the multiplayer compatibility check.

## 0.3.0

### Combined repository and preloader patcher
- Merged `TinkersSatchelUnofficialPatch` (through `0.2.8`) into `TinkersRevived` as a single repo and package, with full git history preserved under `patcher/` and `tests/patchtest/`. See [docs/PATCHER_CHANGELOG.md](docs/PATCHER_CHANGELOG.md) for the complete `0.1.0`–`0.2.8` patcher history.
- Unified solution (`TinkersRevived.sln`), offline test runner (`tools/run_tests.ps1`), and profile installer (`tools/install_on_close.ps1`, now installing both `TinkersSatchelUnofficialPatch.dll` to `BepInEx\patchers\Mentalize-TinkersRevived` and `TinkersRevived.dll` to `BepInEx\plugins\Mentalize-TinkersRevived`, with `-RemoveOldPatcher` to clean up legacy standalone installs).
- Includes all patcher features through `0.2.8`: outdated-hook skipping, item setup isolation, handler lookup, item text refresh, config update fix, removed-hook replacements (Golden Gear, Wrangler with x1.4 recharge boost, Pack Box, Go Faster, Mug, Timelost Rum including melee copies, Unstable Bomb), missing-target guards (Taunt, Icarus, optional Headset), unfinished item parts (REX Go-Faster launch, Defibrillator heal sources, Lemurian's Claw global purchase event, broken Bulwark Drone smoke/sparks, Nautilus Protocol exact 50% self-hit, Pinball Wizard on Commando Phase Round), Go-Faster Stripes on Huntress + 7 newer survivors + optional Artificer Ice Wall launch pad, missing visuals (Taunt icon & ring, matte Chestplate, Cardboard Box closed icon, 31 Seeker item displays), and 4 opt-in ideas (Recombobulator stage price, Speedispenser top-up, Suppression death quotes, Cardboard Box preview).
- Removed unused `forceUnground` field warning (CS0169) in `IceWallLaunchPad.cs` (no behavior change).
- Note: 0.3.0 hasn't been tested in live multiplayer with another player yet (same-PC loopback 2-player lab only; see [TESTING.md](TESTING.md)).

### Revived content (plugin)
- Scavenger's Rucksack is back, enabled by default (turn it off with `[Scavengers Rucksack] Enabled = false`). It's a boss item, and each one adds an equipment set (hold interact and press your equipment key to switch sets).
- When your active equipment runs out of charges, you switch to the next set with a charged equipment a moment later. Equipment with a charge left doesn't switch, and with no other charged set you stay put.
- It drops only from a Scavenger's backpack: each item the backpack drops can become a Rucksack. Chests and printers never roll it.
- New settings: `Enabled` (true) and `DropChance` (0.05, the chance per backpack item).
- The section name has no apostrophe, because BepInEx doesn't allow one in a section name.
- When it's off, Rucksacks never drop, and Rucksacks already held add no sets and don't switch.
- If TinkersSatchel brings back its own Rucksack, this one switches itself off.

## 0.2.0

- Mostly-Tame Mimic is back, enabled by default (turn it off with `[Mostly-Tame Mimic] Enabled = false`). Each Mimic holds a temporary copy of a random item you own. The copies change every 15 seconds and favor common items.
- New settings: `ScrambleSeconds` (15), `Spikiness` (0.8), one weight per tier (white 0.8, green 0.2, red 0.1, boss 0.05, lunar 0.05, any other tier 0) and `Exclude`.
- `Exclude` by default lists consumables and their used-up versions, items that summon allies or drones, keys, and hand-in quest items. An item the game marks as used up is never copied, even if it's missing from the list.
- When it's off, Mimic never drops, and Mimics already held do nothing.
- Turrets and minions that copy their owner's items don't get Mimics.
- If TinkersSatchel brings back its own Mimic, this one switches itself off.

## 0.1.0

- Artifact of Reconfiguration is back: 3 equipment slots, equipment used up instead of recharging, more equipment barrels.
- Only players' equipment is used up. Equipment Drones keep theirs, and equipment that changes on use still changes.
- The Totem of Sacrifice is used up when you place it, not on the first press that starts placing it.
- No extra barrels on stages the game gives no chests or barrels, such as the Bazaar.
- Under Sacrifice, an extra multishop the game won't allow becomes an equipment barrel, and an extra Sacrifice won't allow at all is skipped instead of retried.
- Extra barrels and multishops are priced like the game's own, scaled by difficulty once.
- A hidden item adds the extra equipment slots, so the banned Functional Coupler isn't needed.
- Art loads from the installed TinkersSatchel at runtime.
