# Tinkers Revived

Brings back content that TinkersSatchel 6.0 removed, as a separate plugin for Risk of Rain 2 1.5.x. It uses the game's own 1.5 systems and loads the original art from your installed TinkersSatchel at runtime.

It contains none of TinkersSatchel's code or files, and it never changes them.

## What's in it

| Content | Status |
|---|---|
| Artifact of Reconfiguration | 0.1.0, tested in game |
| Mostly-Tame Mimic | 0.2.0, being tested (off by default) |
| Scavenger's Rucksack | 0.3.0, being tested (off by default) |
| Gup Ray | planned |
| Item Drone | planned |

**Artifact of Reconfiguration:** start with 3 equipment slots. Equipment is used up instead of recharging, and equipment barrels are more common. Hold interact and press your equipment key to switch slots.
- Only players' equipment is used up. Equipment Drones and monsters keep theirs.
- Equipment that changes into something else when used (like Trophy Hunter's Tricorn) still changes.
- Gesture of the Drowned fires equipment at once, so it's used up at once.

**Mostly-Tame Mimic:** a white item. Each Mimic holds a temporary copy of one random item you own, and the copies change every 15 seconds. It favors common items and never copies scrap, consumables or items that summon allies (see `Exclude`). When the Mimic goes, its copies go too.
- Off by default. With `Enabled = false` it never drops, and Mimics you already hold do nothing.
- Turrets and minions that copy their owner's items don't get Mimics.
- Void items count as their base tier.

**Scavenger's Rucksack:** a boss item. Each Rucksack adds an equipment set: hold interact and press your equipment key to switch sets. When your active equipment runs out of charges, a moment later you switch to the next set that holds a charged equipment, in the same slot.
- Off by default. With `Enabled = false` it never drops, and Rucksacks you already hold add no sets and don't switch.
- It drops only from a Scavenger's backpack: each item the backpack drops has a `DropChance` chance (5%) to be a Rucksack. Chests and printers never roll it.
- Equipment with a charge left (from Fuel Cells, say) doesn't switch. If no other set has a charged equipment, you stay where you are.
- With the Artifact of Reconfiguration on, used-up equipment empties its set, then the Rucksack moves you to a charged one.
- Losing a Rucksack removes a set, the same as losing the game's Functional Coupler.

## Multiplayer

**Every player needs it, at the same version.** It adds content, so the lobby checks it. The host runs the gameplay, and the host's settings decide how it plays. A player's own copy of a gameplay setting doesn't matter when they join someone else's game.

## Install

Needs TinkersSatchel 6.0.1 and the R2API modules listed in `manifest.json`. Put the folder in `BepInEx\plugins\Mentalize-TinkersRevived`.

## Settings

`BepInEx\config\Mentalize.TinkersRevived.cfg`:

| Setting | Default | What it does |
|---|---|---|
| `[General] DebugLog` | false | One log line per event (slots given, equipment used up, extra barrels spawned) |
| `[Artifact of Reconfiguration] ExtraSlots` | 2 | Extra equipment slots per player |
| `[Artifact of Reconfiguration] ExtraEquipmentSpawns` | 3 | Extra equipment barrels or shops per player per stage |
| `[Artifact of Reconfiguration] MultishopChance` | 0.2 | Chance an extra spawn is a multishop |
| `[Mostly-Tame Mimic] Enabled` | false | Off: Mimic never drops and Mimics already held do nothing |
| `[Mostly-Tame Mimic] ScrambleSeconds` | 15 | Seconds between reshuffles (1 to 600) |
| `[Mostly-Tame Mimic] Spikiness` | 0.8 | How much of each tier sits out a reshuffle: 0 keeps every item you own in the running, 1 keeps one item type per tier |
| `[Mostly-Tame Mimic] WeightWhite`, `WeightGreen`, `WeightRed`, `WeightBoss`, `WeightLunar`, `WeightOther` | 0.8, 0.2, 0.1, 0.05, 0.05, 0 | How likely each copy is to come from that tier. 0 never picks it |
| `[Mostly-Tame Mimic] Exclude` | see below | Internal item names Mimic never copies, comma-separated |
| `[Scavengers Rucksack] Enabled` | false | Off: the Rucksack never drops, and Rucksacks already held add no sets and don't switch |
| `[Scavengers Rucksack] DropChance` | 0.05 | Chance each item a Scavenger's backpack drops becomes a Rucksack (0 to 1) |

The artifact itself is turned on in the lobby, like any artifact. The Rucksack's section has no apostrophe, because BepInEx doesn't allow one in a section name.

Mimic's default `Exclude`: `ExtraLife, ExtraLifeConsumed, ExtraLifeVoid, ExtraLifeVoidConsumed, FragileDamageBonus, FragileDamageBonusConsumed, HealingPotion, HealingPotionConsumed, RegeneratingScrap, RegeneratingScrapConsumed, BeetleGland, RoboBallBuddy, MinorConstructOnKill, TitanGoldDuringTP, DroneWeapons, DronesDropDynamite, TreasureCache, TreasureCacheVoid, LowerPricedChests, LowerPricedChestsConsumed, TeleportOnLowHealth, TeleportOnLowHealthConsumed, LowHealthOrbSpawner, LowHealthOrbSpawnerConsumed, VoidMegaCrabItem, VengefulSpirit, PowerCube, PowerOrbSphere, PowerPyramid, MasterBattery, MasterCore, HelpWake`. Scrap, items you only hold for a while, and items the game marks as used up are never copied either.

## Log lines

At startup: `Tinkers Revived 0.3.0 loaded`, `Art: TinkersSatchel bundle found`, `Extra equipment slots: applied`, `Artifact of Reconfiguration: registered (the lobby's artifact toggle turns it on)`, `Mostly-Tame Mimic: registered (Enabled = false in this PC's config; the host's setting decides)`, `Scavenger's Rucksack: registered (Enabled = false in this PC's config; the host's setting decides)`, `Scavenger's Rucksack: backpack drop applied`, `Scavenger's Rucksack: rummage applied`.

Lines that mean something is off:
- **"not applied"** (`Extra equipment slots`, `used-up equipment`, `extra barrels`, `Scavenger's Rucksack: backpack drop not applied (<error>)`, `Scavenger's Rucksack: rummage not applied (<error>)`): the game or TinkersSatchel isn't the version this plugin expects, and it left that part alone.
- **`Art: missing <path>; placeholder used`**: TinkersSatchel's art moved. The game's mystery icon stands in.
- **`TinkersSatchel's own version is back; ours stays off`** (after `Artifact of Reconfiguration:`, `Mostly-Tame Mimic:` or `Scavenger's Rucksack:`): a newer TinkersSatchel has its own version again, so this one does nothing.
- **`Mostly-Tame Mimic: Exclude names no item uses: <names>`**: a typo in `Exclude`, or an item from a mod that isn't installed. The other names still work.
- **`Mostly-Tame Mimic: <step> failed; shown once`** or **`Mimic: reshuffle failed; shown once`**: something unexpected went wrong. Mimic still knows which copies it made, and tries again at the next reshuffle.
- **`Scavenger's Rucksack: <step> failed; shown once`**, **`Rucksack: backpack drop failed; shown once`**, **`Rucksack: use check failed; shown once`** or **`Rucksack: rummage failed; shown once`**: something unexpected went wrong. That drop keeps the item it rolled, or that switch doesn't happen; the next one tries again.

With `DebugLog` on: `Reconfiguration: gave 2 extra slots to a player`, `Reconfiguration: used up equipment <name>`, and each stage `Reconfiguration: spawned <n> of <wanted> extra equipment interactables`. Under Sacrifice the line can end with `(under Sacrifice: multishops swapped for barrels <n>, skipped <n>)`. With Mimic on: `Mimic: <holder> now copies <n> item(s), <n> change(s)` at each reshuffle. With Mimic off: `Mostly-Tame Mimic: off, kept out of this run's drops` once per run. With the Rucksack on: `Rucksack: a Scavenger backpack drop became a Scavenger's Rucksack` and `Rucksack: <holder> switched from set <n> to set <n> of <n>`. With the Rucksack off: `Scavenger's Rucksack: off, kept out of this run's drops` once per run.

It's free and comes as is, without warranty.

## License

[GPL-3.0](LICENSE). TinkersSatchel itself is GPL-3.0; this plugin contains none of its code.

## Credits

- ThinkInvis, for TinkersSatchel and the original designs and art.
- This plugin's code was written with AI assistance (Claude, by Anthropic).

Not affiliated with, endorsed by or sponsored by Gearbox, Take-Two or Hopoo Games. Risk of Rain 2 and TinkersSatchel belong to their owners.
