# Test log

One section per run, newest first. In-game runs are numbered rounds, matching the `round-N` issue labels. Each run lists the build, the game version, the profile, what the log showed and what was seen in game. Issues link back here.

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
