# TinkersSatchel Unofficial Patch

> **Unofficial.** Not made by, affiliated with or endorsed by ThinkInvis. All credit for TinkersSatchel goes to them.
>
> **Takedown promise:** if ThinkInvis doesn't want this patch up, I'll take it down.
>
> **None of TinkersSatchel is in here.** No code, art or files from it. You still need the original [TinkersSatchel](https://thunderstore.io/c/riskofrain2/p/ThinkInvis/TinkersSatchel/) 6.0.1.

**Status:** private test build (0.1.0). Not published anywhere.

TinkersSatchel 6.0.1 is deprecated on Thunderstore and was written for the game before 1.5.0. This patch lets it finish loading on Risk of Rain 2 1.5.x.

It was made for one large pack (about 190 mods) and our runs on game 1.5.1. It may not apply to another pack.

## What it changes

Everything happens in memory while the game loads; no file on disk changes. Each change is its own setting in `BepInEx\config\Mentalize.TinkersSatchelUnofficialPatch.cfg`.

**A startup hook written for the game before 1.5.0**
What we saw: in our runs on 2026-12-05, TinkersSatchel's startup stopped at its first hook (`Parameter #0 of hook for Void SetCurrentLanguage(System.String, Boolean) doesn't match`), so none of its items loaded. Two more of its hooks don't match game 1.5.1 either: Timelost Rum's item link and Unstable Bomb's zone hook.
What this changes: when one of TinkersSatchel's hooks doesn't match the game, that one hook is skipped and logged, and TinkersSatchel's setup keeps going. Removing a hook that was skipped is ignored the same way. Hooks from every other mod pass through untouched.
What a skipped hook means: Timelost Rum isn't linked to Mug as its void version, and Unstable Bomb's bombs meet out-of-bounds zones the way other projectiles do. The language hook's work is done by the next change.
Made for: game 1.5.1 with TinkersSatchel 6.0.1. Tested: not tested in game yet.
Turn it off: `SkipOutdatedHooks = false`.

**Item text set after a language change**
TinkersSatchel sets its item names and descriptions from inside the language hook above, which can't attach to game 1.5.x. Without it, they show as `TINKERSSATCHEL_..._RENDERED` tokens.
What this changes: the same work runs right after the game's own language change.
Tested: not tested in game yet.
Turn it off: `ItemTextRefresh = false`.

**A per-frame config update that calls a removed method**
TinkersSatchel's update, which applies config changes made during a run, calls a language method that game 1.5.x no longer has. Once the game has loaded, that update can't run at all and throws an error each frame.
What this changes: the update is replaced with one that does the same work (stats, drop tables, language) through the game's current method.
Tested: not tested in game yet.
Turn it off: `AutoConfigUpdate = false`.

**One item's setup stopping the rest**
TinkersSatchel sets up its items in loops, and the first item that throws stops the loop for every item after it.
What this changes: each item's setup steps run on their own. A step that throws is logged and skipped, and the next items still load.
In our pack: six items use hooks the game no longer has (Mug, Timelost Rum, Golden Gear, Wrangler, Pack Box and Go Faster). They're turned off in our config, so we don't know how they behave on 1.5.1. If one of them is on and its setup throws, this logs it and the other items still load.
Tested: not tested in game yet.
Turn it off: `ItemSetupIsolation = false`.

**A taunted enemy whose target has no body**
While an enemy is taunted, TinkersSatchel's taunt tick looks up the body of the enemy's current target. When that target is still there but has no body, the lookup fails on every physics tick.
What this changes: before the tick, a taunted enemy's target with no body is cleared, the same way the tick itself clears a target. Enemies that aren't taunted keep their target.
Who needs it: the host, where enemy AI runs. Tested: not tested in game yet.
Turn it off: `TauntStaleTarget = false`.

**An Icarus ignite roll with no attacker master**
Icarus's ignite roll reads the attacker master's luck. A hit from an attacker with a body but no master throws there.
What this changes: a missing master's luck is read as zero.
Who needs it: the host, where damage events run. Tested: not tested in game yet.
Turn it off: `IcarusMissingMaster = false`.

**Headset on bodies with no inventory** (off by default)
Headset runs on every body's update. For bodies with no inventory it has nothing to do.
What this changes: those bodies skip Headset's part of the update. The saving hasn't been measured, so it's off by default.
Turn it on: `HeadsetNoInventory = true`.

## Settings

| Setting | Default | What it does |
|---|---|---|
| `SkipOutdatedHooks` | true | Skips and logs a TinkersSatchel hook that doesn't match this game version. |
| `ItemSetupIsolation` | true | Runs each item's setup steps on their own. |
| `ItemTextRefresh` | true | Sets item names and descriptions after a language change. |
| `AutoConfigUpdate` | true | Runs the per-frame config update through the game's current language method. |
| `TauntStaleTarget` | true | Clears a taunted enemy's target that has no body. Host only. |
| `IcarusMissingMaster` | true | Reads a missing attacker master's luck as zero. Host only. |
| `HeadsetNoInventory` | false | Skips Headset's update work for bodies with no inventory. |

## What it doesn't do

- It doesn't include, copy or redistribute any of TinkersSatchel's code, art or files.
- It doesn't change any file on disk, apart from its own settings file.
- It doesn't change TinkersSatchel's items, balance or settings.
- It doesn't touch other mods' hooks or code.
- It makes no network requests and collects no data.

## Install

- Put `TinkersSatchelUnofficialPatch.dll` in `BepInEx\patchers\` (a mod manager does this from a release zip). It's a preloader patcher, not a plugin.
- In multiplayer, every player needs it, because TinkersSatchel's items have to load the same way on each PC.
- To remove it, delete the DLL. Nothing is left behind except its settings file.

If the author's earlier patcher CompatShield is installed with its matching settings on, this patch leaves those changes to it and logs one line for each.

## Problems

Report them on this patch's GitHub issues page, **not to ThinkInvis**. Say your game version and attach `BepInEx\LogOutput.log`.

In the log, look for `[TinkersSatchel Unofficial Patch]`. When it works, you'll see:

- `Settings: ...` and `TinkersSatchel found`
- `Outdated hooks: a TinkersSatchel hook that doesn't match this game version is skipped and logged`
- `Item setup isolation: each item runs ...'s steps on its own`, once for each of the two setup loops
- `Config update: ...` and `Icarus missing master: ...`
- `Skipped a hook that doesn't match this game version: ...`, once for each skipped hook
- `Item text: ...`
- `Taunt stale target: ...`, at the first run start

A line with "not applied" means your TinkersSatchel or game isn't the version this patch expects, and it left that part alone.

It's free and comes as is, without warranty.

## License

[GPL-3.0](LICENSE). TinkersSatchel itself is GPL-3.0; this patch contains none of its code.

## Credits

- ThinkInvis, for TinkersSatchel.
- This patch's code was written with AI assistance (Claude, by Anthropic).

Not affiliated with, endorsed by or sponsored by Gearbox, Take-Two or Hopoo Games. Risk of Rain 2 and TinkersSatchel belong to their owners.
