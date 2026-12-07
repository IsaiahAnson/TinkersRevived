# TinkersSatchel Unofficial Patch

> **Unofficial.** Not made by, affiliated with or endorsed by ThinkInvis. All credit for TinkersSatchel goes to them.
>
> **Takedown promise:** if ThinkInvis doesn't want this patch up, I'll take it down.
>
> **None of TinkersSatchel is in here.** No code, art or files from it. You still need the original [TinkersSatchel](https://thunderstore.io/c/riskofrain2/p/ThinkInvis/TinkersSatchel/) 6.0.1.

**Status:** private test build (0.2.3). Not published anywhere.

TinkersSatchel 6.0.1 is deprecated on Thunderstore and was written for the game before 1.5.0. This patch lets it finish loading on Risk of Rain 2 1.5.x, and since 0.2.0 it brings back the items whose hooks the game removed.

It was made for one large pack (about 190 mods) and our runs on game 1.5.1. It may not apply to another pack.

## What it changes

Everything happens in memory while the game loads; no file on disk changes. Each change is its own setting in `BepInEx\config\Mentalize.TinkersSatchelUnofficialPatch.cfg`.

**A startup hook written for the game before 1.5.0**
What we saw: in our runs on 2026-12-05, TinkersSatchel's startup stopped at its first hook (`Parameter #0 of hook for Void SetCurrentLanguage(System.String, Boolean) doesn't match`), so none of its items loaded. Two more of its hooks don't match game 1.5.1 either: Timelost Rum's item link and Unstable Bomb's zone hook.
What this changes: when one of TinkersSatchel's hooks doesn't match the game, that one hook is skipped and logged, and TinkersSatchel's setup keeps going. Removing a hook that was skipped is ignored the same way. Hooks from every other mod pass through untouched.
What a skipped hook means: the language hook's work is done by the item text change below, and Unstable Bomb's zone hook gets a replacement (see "Items that use hooks the game removed"). In 0.1.0, Timelost Rum's item link was skipped too; the handler lookup below brings it back.
Made for: game 1.5.1 with TinkersSatchel 6.0.1. Tested in game, round 1 (2026-12-06): TinkersSatchel finished loading, with three hooks skipped and logged.
Turn it off: `SkipOutdatedHooks = false`.

**Item text set after a language change**
TinkersSatchel sets its item names and descriptions from inside the language hook above, which can't attach to game 1.5.x. Without it, they show as `TINKERSSATCHEL_..._RENDERED` tokens.
What this changes: the same work runs right after the game's own language change.
Tested in game, round 1 (2026-12-06): Bramble Ring's pickup showed its name, not the token.
Turn it off: `ItemTextRefresh = false`.

**A per-frame config update that calls a removed method**
TinkersSatchel's update, which applies config changes made during a run, calls a language method that game 1.5.x no longer has. Once the game has loaded, that update can't run at all and throws an error each frame.
What this changes: the update is replaced with one that does the same work (stats, drop tables, language) through the game's current method.
Tested: applied in game in round 1 (2026-12-06); a config change during a run hasn't been tried yet.
Turn it off: `AutoConfigUpdate = false`.

**One item's setup stopping the rest**
TinkersSatchel sets up its items in loops, and the first item that throws stops the loop for every item after it.
What this changes: each item's setup steps run on their own. A step that throws is logged and skipped, and the next items still load.
In our pack: six items used hooks the game no longer has (Mug, Timelost Rum, Golden Gear, Wrangler, Pack Box and Go Faster). 0.2.0 rebuilds their setup (below). If an item's setup still throws, this logs it and the other items still load.
Tested: applied in game in round 1 (2026-12-06), with those six items off.
Turn it off: `ItemSetupIsolation = false`. This also turns off the removed-hook replacements below.

**One method that can't load stopping the other hooks in its item**
What we saw: in round 1, Timelost Rum's item link hook failed with `Could not resolve type ... orig_FireProjectile`, although that hook still fits game 1.5.1. To attach a hook, MonoMod walks every method of the handler's class. Timelost Rum's class also holds its flower handler, whose hook type game 1.5.x removed, and reading that one method throws. So every hook in the class whose handler came later in the walk failed too.
What this changes: for TinkersSatchel's handlers, the lookup tries the methods with the handler's name first, skips one that can't load and logs it once. If nothing matches, and for every other mod, MonoMod's own lookup runs unchanged.
Tested: offline checks only; not tested in game yet.
Turn it off: `HandlerLookup = false`. This also turns off the removed-hook replacements below.

**Items that use hooks the game removed**
What we saw: six TinkersSatchel items hook game methods that game 1.5.x removed or moved, so their setup can't run at all: Golden Gear, Wrangler, Pack Box, Go Faster, Mug and Timelost Rum. Unstable Bomb's zone hook doesn't fit either, because the method now returns a value.
What this changes: at TinkersSatchel's first install, each of the six items' install and uninstall is rebuilt without its removed hook. That hook's work runs from a patch on the method the game uses now, and only while the item is installed:
- Golden Gear: its gold count runs after `CharacterMaster.GiveMoney(uint, bool)`, which replaced `GiveMoney(uint)`.
- Wrangler: its recharge change runs before `GenericSkill.RunRecharge(float, bool)`, which replaced `RunRecharge(float)`. By default it speeds recharge up instead of slowing it (`WranglerRechargeBoost`, below).
- Pack Box: its closed-box icon is set from `EquipmentIcon.LateUpdate`, which replaced `Update`. The game puts the open box back by itself.
- Go Faster: its stripes on the utility skill icon come from `SkillIcon.LateUpdate`, which replaced `Update`.
- Mug and Timelost Rum: their handling of Rex's flower runs in `AimThrowableBase.FireProjectile`, which fires it now.
- Unstable Bomb: a bomb in an out-of-bounds zone is skipped the same way through `MapZone.TryZoneStart`, which returns bool since 1.5.0.
- Timelost Rum's melee copies: game 1.5.1 moved melee damage from `OverlapAttack.PerformDamage` to `PerformDamageServer`, so the IL hook that queues the copies no longer fits. TinkersSatchel's own melee step runs in `PerformDamageServer` instead, right before each hit's damage, where the hook placed it, and leaves the hit's own code as it was, so other patches that look for it still find it. This only happens where the game's `PerformDamage` no longer deals the damage itself. This part runs on the host, as before. If `PerformDamageServer` isn't the expected shape, one line says melee hits don't get Rum copies, and the rest of Timelost Rum still loads.

The items' effects and numbers are TinkersSatchel's own; this only moves each hook to the method the game uses now. The items still have to be turned on in TinkersSatchel's own config, and turning one on or off during a game uses the same rebuilt setup.
Who needs it: every PC, because the items have to load the same way on each. Tested: offline checks only; not tested in game yet.
Turn it off: `RemovedHookReplacements = false`. It needs `ItemSetupIsolation` and `HandlerLookup`, and turns itself off (with a log line) when either is off. Unstable Bomb's part also needs `SkipOutdatedHooks`.
If a replacement throws 10 times, it switches itself off until the game restarts and logs that. A hook in one of these items that no longer fits the game is skipped and logged, the same way `SkipOutdatedHooks` does, and the rest of the item still loads. So is an IL hook that fails as it applies.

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

**Parts of four items the author left unfinished** (since 0.2.3)
Found by reading TinkersSatchel 6.0.1, the game's code and the author's own to-do notes; not seen in game. Each part has its own setting and is set up at the first run start.
- **Go-Faster Stripes on REX.** The item's config text says it multiplies the launch speed of DIRECTIVE: Disperse and Bramble Volley by 1 + BuffFrac x TreebotSonicBoomFrac x stacks. Its hook multiplies the skill's launch distances instead, and the game turns a distance into a speed with a square root, so one stack gave 1.41 times the speed, not 2. What this changes: the hook's boost is applied to the distance twice, so the speed grows by the whole boost. Only REX's own launch in the air changes: the game gives no launch from the ground (its ground distance is 0), and the push on enemies doesn't use these values. Who needs it: every PC, because each REX's launch runs on its player's PC. Turn it off: `GoFasterRexLaunch = false`.
- **Defibrillator's heal sources.** Defibrillator lets "any healing caused by you" crit. It rolls with the body its hooks set around each heal source they know. Of the game's heals that go through `HealFraction`, four have none of those hooks: a Drone command's healing nova, a minion that heals its owner by hitting, Remote Caffeinator sodas and the Nameless boss health bar healing itself. Those heals never crit, or rolled with whichever body was set at the time (inside a hit, the body that was hit). What this changes: each sets the body that caused the heal for the length of the call: the drone, the minion, the body that bought the soda (for every soda that purchase sends) and the bar's own body. Left as they are: Lepton Daisy's pulse (no one body causes it), the developer console's full heal, and the MUL-T heal drone that one of Defibrillator's hooks handles, which nothing in the game spawns. Who needs it: the host, where heals run. Turn it off: `DefibHealSources = false`.
- **Lemurian's Claw's purchase.** The Claw pays a chest's cost itself and runs the chest's two purchase events, but not the game's global purchase event, which a normal purchase runs right after them. Anything that reacts to every purchase missed the Claw's. What this changes: the global event runs once, right after the chest's own two, with the same values. A listener that throws is logged once and the others still run, so the chest still opens. Who needs it: the host, where the purchase runs. Turn it off: `ClawPurchaseEvent = false`.
- **The broken Bulwark Drone's smoke and sparks.** The game's broken drones smoke and spark. TinkersSatchel's broken Bulwark Drone is its own model and has neither. What this changes: each broken Bulwark Drone that spawns gets a copy of the game's own broken-drone smoke and sparks, taken from the broken Gunner Drone, with the sparks that spread over the model moved onto the Bulwark Drone's mesh. No new art; visuals only. Who needs it: every PC, because each PC spawns its own copy of the drone. Turn it off: `BrokenDroneEffects = false`.

Looked at and left as they are: Nautilus Protocol's self-hit is doubled on purpose (the game halves damage between allies, so the drone loses the 50% of its health the item text gives), and Pinball Wizard doesn't bounce piercing projectiles such as Commando's Phase Round (how they should bounce is still open).

Tested: offline checks only; not tested in game yet.

## Settings

| Setting | Default | What it does |
|---|---|---|
| `SkipOutdatedHooks` | true | Skips and logs a TinkersSatchel hook that doesn't match this game version. |
| `ItemSetupIsolation` | true | Runs each item's setup steps on their own. |
| `HandlerLookup` | true | Finds TinkersSatchel's hook handlers by name, so one method that can't load doesn't stop the other hooks in its item. |
| `ItemTextRefresh` | true | Sets item names and descriptions after a language change. |
| `AutoConfigUpdate` | true | Runs the per-frame config update through the game's current language method. |
| `TauntStaleTarget` | true | Clears a taunted enemy's target that has no body. Host only. |
| `IcarusMissingMaster` | true | Reads a missing attacker master's luck as zero. Host only. |
| `HeadsetNoInventory` | false | Skips Headset's update work for bodies with no inventory. |
| `RemovedHookReplacements` | true | Gives the seven items above a replacement hook on the method the game uses now. Needs `ItemSetupIsolation` and `HandlerLookup`. |
| `WranglerRechargeBoost` | true | Wrangler speeds up the skill recharge of the turrets and drones it reaches: x1.4 at one stack, +0.4 per extra stack, the same as its attack speed bonus. Off = TinkersSatchel 6.0.1's own numbers (x0.4 at one stack, which slows it). |
| `GoFasterRexLaunch` | true | Go-Faster Stripes grows REX's launch speed from DIRECTIVE: Disperse and Bramble Volley by its whole boost (2 times at one stack), as its config text gives it. Off = 6.0.1's square root of it (1.41 times). |
| `DefibHealSources` | true | Four heal sources roll Defibrillator's crit for the body that caused the heal. Host only. |
| `ClawPurchaseEvent` | true | A chest bought with Lemurian's Claw runs the game's global purchase event, like a normal purchase. Host only. |
| `BrokenDroneEffects` | true | The broken Bulwark Drone gets the game's own broken-drone smoke and sparks. Visuals only. Every PC. |

## What it doesn't do

- It doesn't include, copy or redistribute any of TinkersSatchel's code, art or files.
- It doesn't change any file on disk, apart from its own settings file.
- It doesn't change TinkersSatchel's items or settings, and only two numbers: Wrangler's recharge (`WranglerRechargeBoost`) and Go-Faster Stripes' REX launch (`GoFasterRexLaunch`), both below. It doesn't turn items on; that stays in TinkersSatchel's config.
- It doesn't touch other mods' hooks or code.
- It makes no network requests and collects no data.

## Known limits

- **Wrangler's recharge.** TinkersSatchel 6.0.1 multiplies a wrangled body's skill recharge by 0.4 at one stack (+0.4 per extra stack), the same numbers it adds to attack speed, so at one stack the recharge gets slower while the item says it helps. Since 0.2.1 the replacement adds the bonus instead (x1.4 at one stack, x1.8 at two), which is Mentalize's balance call for our pack. Set `WranglerRechargeBoost = false` to keep TinkersSatchel's own numbers.
- **Go-Faster Stripes on REX.** Since 0.2.3 the launch speed grows by the item's whole boost, so the height grows with its square: 4 times as high at one stack, 16 times at three. That is the item's own formula and Mentalize's call for our pack. Set `GoFasterRexLaunch = false` to keep 6.0.1's numbers.
- **Defibrillator and Corpsebloom.** Corpsebloom holds heals back and pays them out over time. Defibrillator's crit is rolled before that, so a crit's extra healing is paid out too, but the paid-out heal shows in the normal heal color.
- **The HUD replacements (Pack Box, Go Faster)** run on the game's HUD every frame while the item is installed. They do nothing when no one holds the item.

## Install

- Put `TinkersSatchelUnofficialPatch.dll` in `BepInEx\patchers\` (a mod manager does this from a release zip). It's a preloader patcher, not a plugin.
- In multiplayer, every player needs it, because TinkersSatchel's items have to load the same way on each PC.
- To remove it, delete the DLL. Nothing is left behind except its settings file.

If the author's earlier patcher CompatShield is installed with its matching settings on, this patch leaves those changes to it and logs one line for each.

## Problems

Report them on this patch's GitHub issues page, **not to ThinkInvis**. Say your game version and attach `BepInEx\LogOutput.log`.

In the log, look for `[TinkersSatchel Unofficial Patch]`. When it works, you'll see:

- `Settings: ...` and `TinkersSatchel found`
- `Handler lookup: MonoMod finds TinkersSatchel's hook handlers by name ...`
- `Outdated hooks: a TinkersSatchel hook that doesn't match this game version is skipped and logged`
- `Item setup isolation: each item runs ...'s steps on its own`, once for each of the two setup loops
- `Config update: ...` and `Icarus missing master: ...`
- `Skipped a hook that doesn't match this game version: ...`, once for each skipped hook
- `Removed hooks: items whose setup uses a hook this game version removed get that setup rebuilt at TinkersSatchel's first install`
- `Removed hooks: rebuilt 12 item setup steps without their removed hook ...`, once TinkersSatchel installs its items
- `Handler lookup: skipped ...`, once for each handler that can't load on this game version
- `Removed hooks: <item> ...`, once for each replacement of an item that is turned on, when it first installs (Timelost Rum has two: its flower and its melee copies)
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
