# Tinkers Revived

Brings back content that TinkersSatchel 6.0 removed, as a separate plugin for Risk of Rain 2 1.5.x. It uses the game's own 1.5 systems and loads the original art from your installed TinkersSatchel at runtime.

It contains none of TinkersSatchel's code or files, and it never changes them.

## What's in it

| Content | Status |
|---|---|
| Artifact of Reconfiguration | 0.1.0, being tested |
| Mostly-Tame Mimic | planned |
| Scavenger's Rucksack | planned |
| Gup Ray | planned |
| Item Drone | planned |

**Artifact of Reconfiguration:** start with 3 equipment slots. Equipment is used up instead of recharging, and equipment barrels are more common. Hold interact and press your equipment key to switch slots.
- Only players' equipment is used up. Equipment Drones and monsters keep theirs.
- Equipment that changes into something else when used (like Trophy Hunter's Tricorn) still changes.
- Gesture of the Drowned fires equipment at once, so it's used up at once.

## Multiplayer

**Every player needs it, at the same version.** It adds content, so the lobby checks it. The host runs the gameplay.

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

The artifact itself is turned on in the lobby, like any artifact.

## Log lines

At startup: `Tinkers Revived 0.1.0 loaded`, `Art: TinkersSatchel bundle found`, `Extra equipment slots: applied`, `Artifact of Reconfiguration: registered (the lobby's artifact toggle turns it on)`.

Lines that mean something is off:
- **"not applied"** (`Extra equipment slots`, `used-up equipment`, `extra barrels`): the game or TinkersSatchel isn't the version this plugin expects, and it left that part alone.
- **`Art: missing <path>; placeholder used`**: TinkersSatchel's art moved. The game's mystery icon stands in.
- **`TinkersSatchel's own version is back; ours stays off`**: a newer TinkersSatchel has its own artifact again, so this one does nothing.

With `DebugLog` on: `Reconfiguration: gave 2 extra slots to a player`, `Reconfiguration: used up equipment <name>`, and each stage `Reconfiguration: spawned <n> of <wanted> extra equipment interactables`. Under Sacrifice the line can end with `(under Sacrifice: multishops swapped for barrels <n>, skipped <n>)`.

It's free and comes as is, without warranty.

## License

[GPL-3.0](LICENSE). TinkersSatchel itself is GPL-3.0; this plugin contains none of its code.

## Credits

- ThinkInvis, for TinkersSatchel and the original designs and art.
- This plugin's code was written with AI assistance (Claude, by Anthropic).

Not affiliated with, endorsed by or sponsored by Gearbox, Take-Two or Hopoo Games. Risk of Rain 2 and TinkersSatchel belong to their owners.
