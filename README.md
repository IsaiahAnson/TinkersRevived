<p align="center">
  <img src="icon.png" alt="Tinkers Revived icon: a terracotta tinkerer satchel with a golden wrench and spark" width="160" height="160" />
</p>

<h1 align="center">Tinkers Revived</h1>

<p align="center">
  <strong>Keeps deprecated TinkersSatchel 6.0.1 working on Risk of Rain 2 1.5.x and brings back its five removed pieces of content.</strong>
</p>

<p align="center">
  <img alt="Version 0.4.0" src="https://img.shields.io/badge/Version-0.4.0-7c3aed?style=flat-square" />
  <img alt="Game: Risk of Rain 2 1.5.x" src="https://img.shields.io/badge/Game-Risk%20of%20Rain%202%201.5.x-0891b2?style=flat-square" />
  <img alt="Requires: TinkersSatchel 6.0.1" src="https://img.shields.io/badge/Requires-TinkersSatchel%206.0.1-1e3a5f?style=flat-square" />
  <a href="LICENSE"><img alt="License: All Rights Reserved" src="https://img.shields.io/badge/License-All%20Rights%20Reserved-d97706?style=flat-square" /></a>
  <br />
  <img alt="Framework: BepInEx 5" src="https://img.shields.io/badge/Framework-BepInEx%205-0f766e?style=flat-square" />
  <img alt="Harmony 2" src="https://img.shields.io/badge/Harmony-2-b45309?style=flat-square" />
  <img alt="C# netstandard2.1" src="https://img.shields.io/badge/C%23-netstandard2.1-%23512BD4.svg?style=flat-square&logo=dotnet&logoColor=white" />
  <img alt="Offline checks: 1350 passing" src="https://img.shields.io/badge/Offline%20Checks-1350%20Passing-15803d?style=flat-square" />
</p>

> **Unofficial.** Not made by, affiliated with, or endorsed by ThinkInvis. All credit for TinkersSatchel goes to them.
> **Takedown promise:** if ThinkInvis asks for this mod to be taken down, I will take it down.
> **Requires [TinkersSatchel](https://thunderstore.io/c/riskofrain2/p/ThinkInvis/TinkersSatchel/) 6.0.1.** None of TinkersSatchel's code, art, or files are included, and nothing on disk is modified.

**Status:** `0.4.0`. Verified offline and in automated RunPilot / same-PC loopback lab runs (see [TESTING.md](TESTING.md)).

---

## Revived Content (Plugin)

All four items/drones are **on by default** and have their own `Enabled` toggle in config. Art is borrowed at runtime from your installed TinkersSatchel bundle. If TinkersSatchel ever brings back its own version, ours automatically steps aside.

| Content | What it does |
|---|---|
| **Artifact of Reconfiguration** | Start with **3 equipment slots**; equipment is consumed on use instead of recharging (players only; drones and monsters keep theirs), and stages spawn extra equipment barrels/shops. Hold interact + press equipment to switch. Toggle in the lobby. |
| **Mostly-Tame Mimic** *(white item)* | Holds a temporary copy of 1 random item you own, reshuffling every **15 s** (favors commons; skips scrap, consumables, used-up items, and summons). Minions don't get Mimics. |
| **Scavenger's Rucksack** *(boss item)* | Drops only from Scavenger backpacks (**5%** per item). Adds an equipment set and auto-switches to the next charged set when your active equipment runs out. Hold interact + press equipment to switch sets. |
| **Gup Ray** *(void red item)* | Corrupts TinkersSatchel's **Shrink Ray**. Hitting an enemy splits it into **2 smaller copies** (`25%` HP/damage, `50%` size/speed per split; respects cooldown `5 s`, monster cap `20`, boss exclusions, and `CombatSquad` propagation with no death event / Sacrifice farm). |
| **Item Drone** | Broken drone spawning in the Drones pool (weight `2`, Equipment Drone cost). Feed it up to **5 white / 3 green / 1 red or boss** permanent item to activate. Shares items within **60 m** to players (minions optional), persists across stages, stays out of drone scrappers/combiners, and returns stored items to the feeder on death. |

---

## Compatibility Patcher (TinkersSatchel 6.0.1 → RoR2 1.5.x)

Applied in memory as TinkersSatchel loads. Everything below is **on by default** unless marked *(off by default)*.

### Loading, Text & Crash Fixes
- **Outdated hook skipping & handler lookup:** skips incompatible 1.5.x hooks and isolates each item's setup loop so one broken hook never stops TinkersSatchel from loading (keeps Timelost Rum's void link to Mug working).
- **Item text & config update:** restores item names/descriptions after language changes (no raw `TINKERSSATCHEL_..._RENDERED` tokens) and replaces the broken per-frame config update.
- **Removed-hook replacements:** moves **Golden Gear**, **Wrangler** (speeds skill recharge up **x1.4** per stack by default), **Pack Box**, **Go Faster**, **Mug**, **Timelost Rum** (including melee copies on `PerformDamageServer`), and **Unstable Bomb** (`MapZone.TryZoneStart`) onto current 1.5.x hooks.
- **Missing-target guards:** clears stale Taunt targets with no body, treats missing attacker masters in Icarus ignite rolls as 0 luck, and offers an optional **Headset** no-inventory fast-path *(off by default)*.

### Unfinished Author-Noted Fixes
- **Go-Faster Stripes on REX:** applies the full launch speed boost in air (`2x` speed / `4x` height at 1 stack, matching the item's config text instead of `sqrt`).
- **Defibrillator heal sources:** lets Drone command healing nova, minion-hit heals, Remote Caffeinator sodas, and Nameless boss bar heals roll Defib crit properly.
- **Lemurian's Claw:** fires the global purchase event when opening chests.
- **Broken Bulwark Drone:** adds vanilla broken-drone smoke and sparks.
- **Nautilus Protocol:** deals an exact **50% max health** self-hit (ignores the drone's Crowbars/Focus Crystals/debuffs).
- **Pinball Wizard on Phase Round:** starts bullet bounces from the first enemy Phase Round pierces instead of rolling a separate melee ball.

### Go-Faster Stripes on Huntress & Newer Survivors
- **Huntress:** prevents Blink and Phase Blink from double-dipping into the generic speed buff.
- **Newer survivors:** adds custom movement boosts (no generic speed buff) for **Railgunner** (Concussion Device), **Void Fiend** (Trespass), **Seeker** (Sojourn, Reprieve), **CHEF** (Roll, Oil Spill), **False Son** (Step of the Brothers, Meridian's Will), **Drifter** (Repossess, Tornado Slam), and **Operator** (Ascent Protocol). Per-skill multipliers are configurable (`0` disables a skill's boost).
- **Artificer Ice Wall launch pad** *(off by default)*: turns Ice Wall pillars into directional launch pads while Artificer holds Go-Faster Stripes.

### Missing Visuals & Displays
- **Taunt:** replaces the white crossed swords with an orange-red **War Cry** icon and adds a warm **orange-amber ring** around taunted enemies (distinct from Merc's blue Expose ring).
- **Chestplate:** removes forced shiny glare from the plate material.
- **Cardboard Box:** draws the closed-box icon over the vanilla equipment background.
- **Seeker item displays:** adds **31** TinkersSatchel item and equipment display rules on Seeker (other newer survivors not included yet).

### Optional Ideas *(all off by default)*
Enable in `[8. Optional ideas]` inside `Mentalize.TinkersSatchelUnofficialPatch.cfg`:
- **`RecombobulatorStagePrice`:** prices Quantum Recombobulator rerolls (and multishops) at the stage's entry difficulty.
- **`SpeedispenserTopUp`:** lets Engineer's Speedispenser refresh an active speed boost for the partial charge used (minimum `0.1`).
- **`AntiAirDeathQuotes`:** adds 3 custom death quotes for airborne deaths while Artifact of Suppression is on.
- **`PackBoxGhost`:** shows an Engineer-blueprint placement preview while placing with Cardboard Box.
- **`PinballVelocityLead`:** Pinball Wizard bounces lead moving targets using their velocity (capped at `2 s`, original speed preserved).
- **`WranglerAimAssist`:** RC Controller snaps boosted drones/turrets to enemies within `8°` and `200 m` of your aim with clear line of sight.

---

## Configuration

- **Plugin (`BepInEx\config\Mentalize.TinkersRevived.cfg`):**
  - `[General] DebugLog` (`false`)
  - `[Artifact of Reconfiguration] ExtraSlots` (`2`), `ExtraEquipmentSpawns` (`3`), `MultishopChance` (`0.2`)
  - `[Mostly-Tame Mimic] Enabled` (`true`), `ScrambleSeconds` (`15`), `Spikiness` (`0.8`), tier weights (`0.8, 0.2, 0.1, 0.05, 0.05, 0`), `Exclude`
  - `[Scavengers Rucksack] Enabled` (`true`), `DropChance` (`0.05`)
  - `[Gup Ray] Enabled` (`true`), `SplitCooldown` (`5`), `SplitLimit` (`20`)
  - `[Item Drone] Enabled` (`true`), `ShareRange` (`60`), `ShareCheckFrequency` (`1`), `ShareWithMinions` (`false`), `ReturnItemsOnDeath` (`true`)
- **Patcher (`BepInEx\config\Mentalize.TinkersSatchelUnofficialPatch.cfg`):**
  - Every fix, visual, Go-Faster skill multiplier, and optional idea has its own documented toggle and describes whether it applies on the host or every PC. Defaults are on except `HeadsetNoInventory`, `GoFasterIceWallLaunchPad`, and the six keys in `[8. Optional ideas]`.

---

## Install & Multiplayer

- **Every player needs the exact same version** (the plugin registers networked content and the patcher keeps TinkersSatchel's setup identical across PCs). Host settings control gameplay.
- **Upgrading from standalone `TinkersSatchel_Unofficial_Patch`:** remove the old `BepInEx\patchers\Mentalize-TinkersSatchel_Unofficial_Patch` folder so the patcher doesn't load twice. Your existing `Mentalize.TinkersSatchelUnofficialPatch.cfg` carries over automatically.
- **Issues:** report bugs on this repository's [GitHub Issues](https://github.com/IsaiahAnson/TinkersRevived/issues) with your game version and `BepInEx\LogOutput.log`, **not to ThinkInvis**.

---

## License

Copyright © 2026 Isaiah Anson (Mentalize). **All Rights Reserved.**
You are permitted to download and use this mod to play Risk of Rain 2 (including installing it through Thunderstore, mod managers, and modpacks). You may **not** modify, adapt, redistribute modified versions, or reuse the source code without written permission from the author. See [LICENSE](LICENSE) for full terms.

## Credits

- **ThinkInvis**, for TinkersSatchel and its original designs and art.
- This project's code was written with AI assistance.

Not affiliated with, endorsed by, or sponsored by Gearbox, Take-Two, or Hopoo Games.
