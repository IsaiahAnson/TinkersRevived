# Test log

One section per run, newest first. In-game runs are numbered rounds, matching the `round-N` issue labels. Each run lists the build, the game version, the profile, what the log showed and what was seen in game. Issues link back here.

## Round 3 (planned): unfinished item parts, 0.2.3

Not run yet. Default profile, hosting, CompatShield off, after `dist\install.log` shows `RESULT ok` for 0.2.3.

1. **Start lines.** The `Settings:` line ends with `GoFasterRexLaunch=True, DefibHealSources=True, ClawPurchaseEvent=True`. At the first run start: `Go-Faster REX launch: Go-Faster Stripes grows REX's launch speed ...`, `Defib heal sources: 4 heal source(s) now roll Defibrillator's crit ...` and `Claw purchase event: a chest bought with Lemurian's Claw runs the game's global purchase event ...`. None says "not applied" or "left as it was".
2. **Go-Faster Stripes on REX (#23).** As REX, jump and use DIRECTIVE: Disperse in the air, then `give_item TKSATGoFaster 1` and do it again. REX should fly about 4 times as high (it was about 2 times on 6.0.1). From the ground nothing changes. Bramble Volley the same, if it's equipped.
3. **Defibrillator (#24).** `give_item TKSATDefib 1` and `give_item CritGlasses 10` (100% crit), then `give_equip VendingMachine` (Remote Caffeinator) and use it. The sodas' heals should show as crits; on 6.0.1 they never did. Optional: a boss fight with the Nameless health bar, or a drone that heals with its command nova.
4. **Lemurian's Claw (#25).** `give_equip TKSATMonkeysPaw` and use it on a chest. The chest opens as before. No mod in our pack listens to the global purchase event right now (Starstorm 2's only listener is beta content, which is off), so this step only checks that nothing breaks.
5. **Errors.** No `Defib heal sources: ... threw` or `Claw purchase event: ... threw` line, and no new errors with `DefibHealSources`, `ClawPurchaseEvent` or `GoFasterRexLaunch` in the stack.

Report: how high REX went in step 2, whether the soda heals crit, and anything in steps 1 and 5. Results go on #23, #24 and #25.

## 2026-12-06: offline checks for 0.2.3 (no game)

`tools\run_tests.ps1`: **424 pass, 0 fail, 0 skip**. 0.2.3 adds three parts the author left unfinished (#23, #24, #25), each patched at the first run start:

- `gaps` (73, new mode): first, on stand-ins shaped like 6.0.1 and game 1.5.1, each problem as it is unpatched: one Go-Faster stack gives 1.41 times REX's launch speed; the nova, minion and Nameless heals roll with the body that was hit and both sodas with no body; the Claw's purchase skips the global event. Nothing is patched before the first run start, and a second run start doesn't patch again. Go-Faster: 2 times the speed at one stack, 4 at three, Bramble Volley's own fraction, the ground distance stays 0 (and a nonzero one would get the same boost), no stacks leave it alone; a hook that doesn't store the ground distance, multiplies by a constant or uses two locals doesn't fit. Defib: each of the four sources heals with its own body and the body before it is back on top afterwards; both sodas from one purchase heal with the buyer and a soda no purchase sent pushes nothing. A heal that throws still pops (the error still reaches the game), a hook inside that pushed and didn't pop is popped with ours, a stack cleared during the heal is left alone, and no body or no Defib instance pushes nothing. A source whose later step fails or throws takes its earlier patches off again. A read-only review found nothing that had to change; its three suggestions are in (that rollback, the nonzero ground check, and README text that says the four are `HealFraction` sources). Claw: the global event runs once, between the chest's events and the opening, with the same cost context and results; a throwing listener is logged once and the others run; with no listeners nothing changes; four misfit shapes are refused, including one that already raises the event. Against the real DLLs (Cecil): the REX hook stores each distance once as distance x boost from one local and is still subscribed; `FireSonicBoom.OnEnter` reads each distance once and turns it into a speed with `CalculateInitialYSpeedForHeight`, a square root; Defib's stack, instance and hooks (it hooks `UpdateLastHitTime`, where the potion heal runs, and none of the four sources); each source's member and `HealFraction` call; `OrbManager.AddOrb` starts the soda inside the purchase; all 15 game `HealFraction` callers are the sorted list; the Claw invokes the chest event once and never the global one; a normal purchase runs the global event right after the chest's with the same two locals; the game itself has no listener.
- `settings` (8): five sections, 13 settings. `loadpath` (6, +1): the three new `Apply` steps are on the load path without touching Unity, and their prefixes, transpilers and event raise aren't on it.

## 2026-12-06: offline checks for 0.2.2 (no game)

`tools\run_tests.ps1`: **350 pass, 0 fail, 0 skip**. 0.2.2 adds Timelost Rum's melee copies (#21) and the skip for an IL hook that fails as it applies:

- `rebuild` (84, +15): a stand-in item shaped like Timelost Rum's install on 1.5.1 (a removed hook, an IL hook that still exists but no longer fits, one that throws as it applies, then a live hook) runs to the end. The IL hook that throws is skipped and logged once by name, and the refit's replacement switches on in the item's own order and off again at uninstall. Against the real TinkersSatchel 6.0.1: `TimelostRum.Install` subscribes `OverlapAttack_PerformDamage` to `IL.RoR2.OverlapAttack.PerformDamage`, its uninstall leaves it in, and the hook has exactly one melee step, which queues into the list Rum's `Run.FixedUpdate` hook deals. A stand-in item whose only problem is a refit is rebuilt too, and its uninstall (nothing removed) is rebuilt with it so the refit switches off.
- `removed` (101, +18): on a stand-in of 1.5.1's `OverlapAttack`, the melee step runs once per hit, right before that hit's `TakeDamage`, with the same `DamageInfo`. The item's own checks still decide, a throw skips the step but never the hit, and the step does nothing while off. A transpiler added afterwards still sees a finished void call, then `ldloc; ldloc; TakeDamage` (the shape the zone-damage guard in OverlapHitGuard needs), and the step survives that re-patch. Against the real RoR2.dll: `PerformDamage` no longer calls `TakeDamage`, `PerformDamageServer` calls it exactly once, and the host's melee hits and client-reported hits all go through `PerformDamageServer`. Its `TakeDamage` arguments are two locals, loaded right after a void call.
- `meleefit` (10, new mode): a `PerformDamageServer` with two `TakeDamage` calls doesn't fit. One plain line says melee hits don't get Rum copies, the method keeps no patch, nothing retries, and Timelost Rum's flower replacement still switches on. A `TakeDamage` call whose arguments aren't two locals doesn't fit either. The refit is only used where `PerformDamage` no longer calls `TakeDamage` (a stand-in of the older shape runs TinkersSatchel's own hook), and counts as needed when that can't be read.

## 2026-12-06: offline checks for 0.2.1 (no game)

`tools\run_tests.ps1`: **307 pass, 0 fail, 0 skip**. 0.2.1 adds `WranglerRechargeBoost`: the `removed` mode now expects x1.4 at one stack and x2.2 at three, plus one check that the setting off gives TinkersSatchel's own x0.4 and x1.2; `stepaside` checks the setting reaches the plan. Everything else is as 0.2.0.

## 2026-12-06: offline checks for 0.2.0 (no game)

`tools\run_tests.ps1`: **305 pass, 0 fail, 0 skip**. 0.2.0 adds the handler lookup and the removed-hook replacements; the modes from 0.1.0 are unchanged apart from the settings, step-aside and load-path checks that now cover the two new settings. A read-only review of the first build found no wrong replacement; its fixes (a hook whose handler doesn't fit is skipped, a replacement that keeps throwing switches off, the Mug and Rum counters are kept apart, only MMHOOK subscriptions count as removed) added 9 checks.

| Mode | Pass | What it covers |
|---|---|---|
| hooks | 32 | As 0.1.0. |
| isolation | 12 | As 0.1.0. |
| autoconfig | 27 | As 0.1.0. |
| language | 14 | As 0.1.0. |
| guards | 23 | As 0.1.0. |
| stepaside | 20 | Adds: `HandlerLookup` always runs here; `RemovedHookReplacements` turns itself off, with one line, when `ItemSetupIsolation` or `HandlerLookup` is off or left to CompatShield; without this patch's `SkipOutdatedHooks` one line says Unstable Bomb keeps its old zone behaviour. |
| settings | 8 | Now nine settings in four sections. |
| loadpath | 5 | The walk also covers the handler lookup and the rebuild planning; neither touches Unity while DLLs load. |
| census | 3 | As 0.1.0. |
| lookup | 10 | A real MonoMod hook is built through the patched lookup on a class with a method that can't load and a broken overload of the same name. The broken one is skipped and logged once; other assemblies take MonoMod's own path. |
| rebuild | 69 | On stand-ins: a rebuilt install keeps its base call and live hooks, drops the removed hook and switches its replacement on; uninstall reverses it; static handlers work; an item with other code next to the removed hook, or one with no replacement, is left alone. Both callers run the rebuild (the startup loop and the Enabled setting). Against the real TinkersSatchel 6.0.1: exactly the six items' Install and Uninstall (12 methods) are rebuildable, every removed hook has a replacement, and Unstable Bomb subscribes the changed zone hook. Only a missing subscription in an MMHOOK assembly counts as removed. A handler that doesn't fit its hook's delegate is skipped, not bound; against the real DLL, all 117 live On. and IL. hooks in the rebuilt steps fit. |
| removed | 82 | On stand-ins: Golden Gear counts gold once across both `GiveMoney` overloads, Wrangler scales the recharge as the original does, Mug and Timelost Rum fire on the flower only (counters restored if the fire throws), Unstable Bomb skips out-of-bounds zones through the hook guard's events, and each replacement does nothing while its item is off. A replacement that throws 10 times is switched off until the game restarts, with the game's own code still running. Against the real DLLs (Cecil): every game, UI and TinkersSatchel member the replacements read exists with the expected shape. Pack Box and Go Faster's HUD code needs Unity, so only their members are checked. |

## Round 1: 2026-12-06, 0.1.0 in game

Build 0.1.0 on the Default profile, game 1.5.1, CompatShield off. Single player, two runs. Results on #8.

- Log: every startup line, and three `Skipped a hook` warnings (`Language_SetCurrentLanguage`, Timelost Rum's item relationships, Unstable Bomb's `MapZone_TryZoneStart`). `Taunt stale target` at run start. No "not applied".
- Bramble Ring's pickup showed **Bramble Ring**, not the token.
- New: on `computationalexchange` (no interactable pool), `DirectorAPI_InteractableActions` threw once at stage load; R2API caught it and the stage loaded.
- Led to 0.2.0: Timelost Rum's item link failed only because of the flower handler in the same class (handler lookup), and the six off items needed replacements.

## 2026-12-06: offline checks for 0.1.0 (no game)

`tools\run_tests.ps1`: **140 pass, 0 fail, 0 skip**. Each mode runs in its own process. The real-DLL checks read game 1.5.1, its MMHOOK and TinkersSatchel 6.0.1 from the Default profile with Cecil, without loading them.

| Mode | Pass | What it covers |
|---|---|---|
| hooks | 32 | MonoMod itself refuses the old language hook shape. The guard skips only TinkersSatchel's outdated hooks (wrong parameter, wrong return type, a missing hook type reported from an `OnAdd` handler). It ignores a later removal of a skipped hook and lets every other mod's errors through with their stack trace. The generic `Add<T>` path is covered too. |
| isolation | 12 | Both setup loops: an item whose step throws is logged and skipped, and later items still run every step, in the same order as without the patch. |
| autoconfig | 27 | The replacement update does what the original did: stats for living bodies, the rule book reapplied and the drop table rebuilt in a run, and the language set through the two-argument call. A failure is logged once. The real plugin's update only calls the config update, so replacing it loses nothing, and the 13 game members it needs exist. |
| language | 14 | Item text is refreshed after each language change, per module, with a module that throws logged once and skipped; the real `SetCurrentLanguage(string, bool)` exists. |
| guards | 23 | Taunt: patched at the first run start, and only a taunted enemy's target with no body is cleared. Icarus: a missing master reads as luck 0 and a real master's luck is unchanged. Headset: bodies with no inventory call the original update and skip the item work. The real DLLs have each throw site and member these rely on. |
| stepaside | 16 | Each change is left to CompatShield only when CompatShield's matching setting is on; the real CompatShield build still has the types and fields this reads. |
| settings | 8 | The settings file has every key, its section and default, and each description says who needs it. |
| loadpath | 5 | Nothing reachable from the load path calls Unity (checked by walking the IL; a control case that does call Unity is caught). The build carries the AI disclosure. |
| census | 3 | TinkersSatchel 6.0.1 makes 406 `On.` hooks; 4 have a changed shape and 6 items use hook types that are no longer in MMHOOK (Mug, Timelost Rum, Golden Gear, Wrangler, Pack Box, Go Faster). |

- **Seen before this build:** in our 7:03 PM and 8:00 PM runs on 2026-12-05, with the author's earlier patcher off, TinkersSatchel's startup stopped at its `SetCurrentLanguage` hook.
- **Not proven:** anything in game. That covers the log lines, the item names showing as text, the per-frame update, the taunt and Icarus changes in a fight, multiplayer, and how the six items above behave on 1.5.1 (they're off in our config).
