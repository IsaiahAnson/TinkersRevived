# TinkersSatchel Unofficial Patch

> **Unofficial.** Not made by, affiliated with or endorsed by ThinkInvis. All credit for TinkersSatchel goes to them.
>
> **Takedown promise:** if ThinkInvis doesn't want this patch up, I'll take it down.
>
> **None of TinkersSatchel is in here.** No code, art or files from it. You still need the original [TinkersSatchel](https://thunderstore.io/c/riskofrain2/p/ThinkInvis/TinkersSatchel/) 6.0.1.

**Status:** private test build (0.2.8). Not published anywhere.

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

**Parts of six items the author left unfinished** (since 0.2.3; the last two since 0.2.7)
Found by reading TinkersSatchel 6.0.1, the game's code and the author's own to-do notes; not seen in game. Each part has its own setting and is set up at the first run start.
- **Go-Faster Stripes on REX.** The item's config text says it multiplies the launch speed of DIRECTIVE: Disperse and Bramble Volley by 1 + BuffFrac x TreebotSonicBoomFrac x stacks. Its hook multiplies the skill's launch distances instead, and the game turns a distance into a speed with a square root, so one stack gave 1.41 times the speed, not 2. What this changes: the hook's boost is applied to the distance twice, so the speed grows by the whole boost. Only REX's own launch in the air changes: the game gives no launch from the ground (its ground distance is 0), and the push on enemies doesn't use these values. Who needs it: every PC, because each REX's launch runs on its player's PC. Turn it off: `GoFasterRexLaunch = false`.
- **Defibrillator's heal sources.** Defibrillator lets "any healing caused by you" crit. It rolls with the body its hooks set around each heal source they know. Of the game's heals that go through `HealFraction`, four have none of those hooks: a Drone command's healing nova, a minion that heals its owner by hitting, Remote Caffeinator sodas and the Nameless boss health bar healing itself. Those heals never crit, or rolled with whichever body was set at the time (inside a hit, the body that was hit). What this changes: each sets the body that caused the heal for the length of the call: the drone, the minion, the body that bought the soda (for every soda that purchase sends) and the bar's own body. Left as they are: Lepton Daisy's pulse (no one body causes it), the developer console's full heal, and the MUL-T heal drone that one of Defibrillator's hooks handles, which nothing in the game spawns. Who needs it: the host, where heals run. Turn it off: `DefibHealSources = false`.
- **Lemurian's Claw's purchase.** The Claw pays a chest's cost itself and runs the chest's two purchase events, but not the game's global purchase event, which a normal purchase runs right after them. Anything that reacts to every purchase missed the Claw's. What this changes: the global event runs once, right after the chest's own two, with the same values. A listener that throws is logged once and the others still run, so the chest still opens. Who needs it: the host, where the purchase runs. Turn it off: `ClawPurchaseEvent = false`.
- **The broken Bulwark Drone's smoke and sparks.** The game's broken drones smoke and spark. TinkersSatchel's broken Bulwark Drone is its own model and has neither. What this changes: each broken Bulwark Drone that spawns gets a copy of the game's own broken-drone smoke and sparks, taken from the broken Gunner Drone, with the sparks that spread over the model moved onto the Bulwark Drone's mesh. No new art; visuals only. Who needs it: every PC, because each PC spawns its own copy of the drone. Turn it off: `BrokenDroneEffects = false`.
- **Nautilus Protocol's self-hit.** The item's text says pinging an ally drone costs it 50% of its maximum health. TinkersSatchel hits the drone for that half x 2, because the game halves damage between allies. But the hit also went through the drone's own damage sum: its damage items (Crowbar, Focus Crystal, Delicate Watch and the like, which Engineer turrets copy from their owner) and debuffs on it (Death Mark, Lunar Ruin and the like) made it bigger, so an itemed drone could lose far more than half, or die. What this changes: the self-hit is no longer doubled and carries the game's own flag for exact damage, which skips the halving between allies and the damage sum, so the drone takes exactly 50% of its full health (health plus shield). The drone is still the attacker, the hit keeps TinkersSatchel's damage type, and the blast on enemies is unchanged. Who needs it: the host, where detonations run. Turn it off: `NautilusExactSelfHit = false`.
- **Pinball Wizard on Commando's Phase Round.** The author's own note says Pinball Wizard doesn't work with Phase Round. Pinball bounces bullets, and projectiles that explode or stop on impact, from where they hit; Phase Round is a piercing projectile with neither, so it never bounced and only got Pinball's melee roll, which now and then throws a separate ball. What this changes: the first enemy each Phase Round passes through starts Pinball's bullet bounces, the same as a bullet's hit, with TinkersSatchel's numbers (up to 3 bounces, +2 per stack, each needing a 15% roll and dealing half the round's damage to another enemy in sight within 200 m), and the melee ball no longer rolls for that round. Pinball's projectile blacklist still applies. Who needs it: the host, where the round's hits run. Turn it off: `PinballPhaseRound = false`.

Tested: offline checks only; not tested in game yet.

**Go-Faster Stripes on the newer survivors** (since 0.2.4)
Go-Faster Stripes boosts a list of utility skills it knows by name, and gives every other utility skill a generic speed buff instead. That list was written before the survivors that came later, and two of Huntress's entries use names game 1.5.x no longer has. Found by reading TinkersSatchel 6.0.1 and the game's code; not seen in game. Each part has its own setting in section `6. Go Faster`, with one number per skill, and is set up at the first run start. Each boost is 1 + BuffFrac x the skill's number x stacks and only moves the skill's user: no extra damage and no extra push on enemies.
- **Huntress.** Blink and Phase Blink got their own boost and the generic speed buff on top. What this changes: both count as handled, so they get only their own boost. Who needs it: the host, where the generic buff is given. Turn it off: `GoFasterHuntressBlink = false`.
- **Railgunner, Void Fiend, Seeker, CHEF, False Son, Drifter and Operator.** Eleven of their utility skills got only the generic speed buff. What this changes: each gets its own boost instead, and no longer the generic buff:

  | Survivor | Skill | What grows | Number | Runs on |
  |---|---|---|---|---|
  | Railgunner | Concussion Device | her own push from the mine, plus the game's fall-damage protection until she lands | 0.5 | host |
  | Void Fiend | Trespass (both forms) | blink speed, same duration, so it goes further (the upward arc too) | 0.5 | each player's PC |
  | Seeker | Sojourn, Reprieve | the vehicle's speed | 0.35 | each player's PC |
  | CHEF | Roll (all three states) | roll speed | 0.5 | each player's PC |
  | CHEF | Oil Spill | bounce distance, same height | 0.5 | each player's PC |
  | False Son | Step of the Brothers | dash distance | 0.5 | each player's PC |
  | False Son | Meridian's Will | teleport range | 0.25 | each player's PC |
  | Drifter | Repossess | leap distance | 0.5 | each player's PC |
  | Drifter | Tornado Slam | spin travel | 0.5 | each player's PC |
  | Operator | Ascent Protocol (and its repeat) | leap and sideways glide | 0.5 | each player's PC |

  Left with the generic buff, because they don't move the player: Polar Field Device, FIREWALL, Discard and Bludgeon. A skill whose game code isn't the expected shape keeps the generic buff too, with one log line. Turn it off: `GoFasterSurvivorBoosts = false`; a number of 0 turns off that one skill's boost and leaves it with no Go-Faster bonus at all.
- **Artificer's Ice Wall launch pad** (off by default). TinkersSatchel teleports Artificer onto her Ice Wall. What this changes, when on: the teleport stays off, and each pillar of a wall whose Artificer holds Go-Faster Stripes becomes a launch pad while it lasts. Any player who runs into it is thrown up and forward along their heading: 25 m/s up and 15 m/s forward at one stack, growing by 1 + BuffFrac x `IceWallLaunchFrac` x (stacks - 1) and capped at double. They keep air control and take no fall damage, and each body is launched at most once every 0.75 s. Enemies aren't launched. Who needs it: every PC, because each PC adds pads to its own pillars and launches its own player; the host gives the fall-damage protection. Turn it on: `GoFasterIceWallLaunchPad = true`.

Tested: offline checks only; not tested in game yet.

**Missing visuals** (since 0.2.5; item displays since 0.2.8)
Four visuals TinkersSatchel 6.0.1 left plain, rough or missing. Each has its own setting in section `7. Missing visuals`. The first three are set up at the first run start and use only the game's own icons, effects and materials. Visuals only: nothing about the items' effects or numbers changes. Who needs it: every PC, because each PC draws its own HUD, effects and item displays.
- **Taunt.** Macho Moustache, Engineer's Chaff and the Bulwark Drone taunt enemies with a debuff that shows the game's plain white crossed-swords icon, and a taunted enemy has no marker. What this changes: the debuff shows the game's War Cry face in orange-red, and each taunted body gets a copy of Merc's Expose ring in the same orange-red (its dark backdrop as it is) while the debuff lasts. The ring comes and goes through the game's own temporary-effect update, the way Expose does, and is sized to each body. Each PC shows it from the debuff the host already syncs, so there's nothing new on the network. Turn it off: `TauntVisuals = false`.
- **Chestplate.** Its plate uses the game's small-chest material, which forces shiny spots onto it. What this changes: the plate gets a copy of that material with the forced shine off. The game's own chests are left as they are. Turn it off: `ChestplateMaterial = false`.
- **Cardboard Box.** While the box holds something, the equipment slot shows a closed-box picture with no background, so it doesn't look like an equipment icon. What this changes: the picture is drawn once over the game's equipment background, at the open-box icon's size, and the slot shows that. The boxed ally's card keeps TinkersSatchel's own picture. It is shown through the Cardboard Box replacement above, so it needs `RemovedHookReplacements` and turns itself off (with a log line) without it. Turn it off: `PackBoxClosedIcon = false`.
- **Item displays on newer survivors** (since 0.2.8). TinkersSatchel gives its items display rules (where each item shows on a survivor's body) for the 13 survivors it knew; the survivors added since show none of them. What this changes: Seeker shows each TinkersSatchel item it holds, 31 items and equipment in all, each with one rule in TinkersSatchel's own shape: its own display model on one of Seeker's bones, with a position, angle and size. 22 were placed by hand in game; the other 9 are first placements, looked at in game but not fine-tuned. The rules go into TinkersSatchel's own display lists during its plugin start, right after it sets its items up (not at the first run start), so the game reads them with TinkersSatchel's other rules. An item turned off in TinkersSatchel's config gets none, and a rule TinkersSatchel already has for Seeker is kept. Only Seeker for now. Turn it off: `NewSurvivorDisplays = false`.

Looked at, nothing changed: Spare Drone Parts on the Bulwark Drone. TinkersSatchel 6.0.1 already has display rules for it; round 3 checks that the part shows.

Tested: offline checks only; not tested in game yet.

**Optional ideas** (since 0.2.6, all off by default)
Four ideas TinkersSatchel's author noted in its code but didn't build. Found by reading TinkersSatchel 6.0.1; not seen in game. Each changes how something plays or looks, so each is off until you turn it on in section `8. Optional ideas` (with the game closed). Each is set up at the first run start.
- **Quantum Recombobulator's price.** A reroll prices the new interactable at the run's difficulty at that moment, so late in a stage it costs more than the stage's own chests. What this changes, when on: a rerolled interactable gets the price the rest of the stage has (the difficulty when the stage began), and a rerolled multishop's terminals do too. Only what the Recombobulator rerolled is repriced. Who needs it: the host, where prices are set and synced. Turn it on: `RecombobulatorStagePrice = true`.
- **Engineer's Speedispenser top-up.** While you have its 15 s speed boost, the dispenser won't give another. What this changes, when on: using it while the boost is on starts the boost over at 15 s and costs only the part of a charge you used up, (15 - seconds left) / 15 of a charge, at least 0.1. The prompt says "Top up speed boost". Without the boost it works as before: a whole charge for a new boost. Who needs it: the host works out the cost and gives the boost; each PC's own setting decides whether its player sees the prompt. Turn it on: `SpeedispenserTopUp = true`.
- **Artifact of Suppression death quotes.** With this artifact on, players in the air take more damage, but a death in the air gets one of the game's ordinary quotes. What this changes, when on: with the artifact on, a player who dies in the air gets one of three quotes of its own, in chat and on the game-over screen. The game's special quotes (a fall, the void, Shaped Glass, a missed parry, an attacker with its own quote) stay. Who needs it: the host picks the quote; the three lines are added to the game's text on every PC with this patch, whatever its setting, so each PC can show the host's pick. Turn it on: `AntiAirDeathQuotes = true`.
- **Cardboard Box preview.** While placing what the box holds, only a floating arrow shows where it will land. What this changes, when on: a see-through copy of it (and of anything packed with it, like a multishop's terminals) stands at the landing spot in the game's Engineer blueprint look, red when it can't be placed. The arrow stays, and nothing about the placing changes. Who needs it: every PC, each for its own player; nothing is sent. It is shown through the Cardboard Box replacement above, so it needs `RemovedHookReplacements` and turns itself off (with a log line) without it. Turn it on: `PackBoxGhost = true`.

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
| `NautilusExactSelfHit` | true | A Nautilus Protocol detonation takes exactly 50% of the pinged drone's full health, without its damage items and debuffs. Off = 6.0.1's doubled hit through the drone's damage sum. Host only. |
| `PinballPhaseRound` | true | The first enemy each Commando Phase Round passes through starts Pinball Wizard's bullet bounces, in place of its melee roll. Off = 6.0.1's melee roll only. Host only. |
| `GoFasterHuntressBlink` | true | Huntress's Blink and Phase Blink get only their own Go-Faster boost, not the generic speed buff on top. Host. |
| `GoFasterSurvivorBoosts` | true | Eleven utility skills of the newer survivors get their own Go-Faster boost (table above) instead of the generic speed buff. Railgunner's part on the host; the rest on each player's PC. |
| `GoFasterIceWallLaunchPad` | false | Artificer's Ice Wall pillars launch players instead of teleporting her, while she holds Go-Faster Stripes. Every PC. |
| `RailgunnerConcussionFrac` and ten more numbers | 0.5, 0.35 for `SeekerSojournFrac` and `SeekerReprieveFrac`, 0.25 for `FalseSonMeridiansWillFrac` | One number per boosted skill in section `6. Go Faster`, in 1 + BuffFrac x number x stacks. 0 turns that skill's boost off. |
| `IceWallLaunchFrac` | 0.5 | How much the launch pad grows per stack after the first (capped at double). Only with `GoFasterIceWallLaunchPad`. |
| `TauntVisuals` | true | The Taunt debuff shows the game's War Cry face in orange-red, and each taunted body gets an orange-red copy of Merc's Expose ring while it lasts. Every PC. |
| `ChestplateMaterial` | true | Chestplate's plate gets a copy of the game's small-chest material with the forced shine off. Every PC. |
| `PackBoxClosedIcon` | true | Cardboard Box's closed-box picture in the equipment slot is drawn over the game's equipment background. Needs `RemovedHookReplacements`. Every PC. |
| `NewSurvivorDisplays` | true | Seeker shows each TinkersSatchel item it holds on its body (31 items and equipment), as TinkersSatchel does for the survivors it knew. Visuals only. Every PC. |
| `RecombobulatorStagePrice` | false | A rerolled interactable, and a rerolled multishop's terminals, cost what the rest of the stage costs (the difficulty when the stage began). Host only. |
| `SpeedispenserTopUp` | false | Engineer's Speedispenser tops its speed boost back up to 15 s for the used part of a charge (at least 0.1). The host's setting for the cost; each PC's for its own prompt. |
| `AntiAirDeathQuotes` | false | With Artifact of Suppression on, a player who dies in the air gets one of three quotes of its own. The host picks; every PC with this patch can show it. |
| `PackBoxGhost` | false | While placing with Cardboard Box, a blueprint copy of what it holds stands at the landing spot. Needs `RemovedHookReplacements`. Every PC. |

## What it doesn't do

- It doesn't include, copy or redistribute any of TinkersSatchel's code, art or files.
- It doesn't change any file on disk, apart from its own settings file.
- It adds no art of its own. The visuals in section `7. Missing visuals` and the Cardboard Box preview reuse the game's own icons, effects and materials, and the item displays on Seeker reuse TinkersSatchel's own display models; the patch only says where on Seeker each one sits.
- It doesn't change TinkersSatchel's settings or turn items on; that stays in TinkersSatchel's config. The numbers it changes are Wrangler's recharge (`WranglerRechargeBoost`), Go-Faster Stripes' REX launch (`GoFasterRexLaunch`), Nautilus Protocol's self-hit on its drone (`NautilusExactSelfHit`) and Go-Faster Stripes on the newer survivors and Artificer (section `6. Go Faster`), and, only when turned on, the Recombobulator's reroll price and the Speedispenser's top-up (section `8. Optional ideas`), each with its own setting.
- It doesn't touch other mods' hooks or code.
- It makes no network requests and collects no data.

## Known limits

- **Wrangler's recharge.** TinkersSatchel 6.0.1 multiplies a wrangled body's skill recharge by 0.4 at one stack (+0.4 per extra stack), the same numbers it adds to attack speed, so at one stack the recharge gets slower while the item says it helps. Since 0.2.1 the replacement adds the bonus instead (x1.4 at one stack, x1.8 at two), which is Mentalize's balance call for our pack. Set `WranglerRechargeBoost = false` to keep TinkersSatchel's own numbers.
- **Go-Faster Stripes on REX.** Since 0.2.3 the launch speed grows by the item's whole boost, so the height grows with its square: 4 times as high at one stack, 16 times at three. That is the item's own formula and Mentalize's call for our pack. Set `GoFasterRexLaunch = false` to keep 6.0.1's numbers.
- **Go-Faster Stripes on the newer survivors.** The eleven boosts and their numbers are Mentalize's call for our pack, not TinkersSatchel's; set `GoFasterSurvivorBoosts = false` for TinkersSatchel's generic buff. Operator's drone-grab speed isn't boosted, only the leap and glide. The Ice Wall launch pad sizes itself to the pillar's colliders.
- **Nautilus Protocol's self-hit.** Since 0.2.7 it is exactly half the drone's full health, as the item's text says; keeping the item as its author meant it is Mentalize's call. A drone already below half its health still dies to a detonation, as on 6.0.1. Set `NautilusExactSelfHit = false` for 6.0.1's hit.
- **Pinball Wizard on Phase Round.** Only Commando's Phase Round starts bounces; other piercing projectiles keep Pinball's melee roll. The bounces start from the first enemy the round passes through, and, as with bullets, a bounce can pick that enemy again. Set `PinballPhaseRound = false` for 6.0.1's melee roll.
- **Defibrillator and Corpsebloom.** Corpsebloom holds heals back and pays them out over time. Defibrillator's crit is rolled before that, so a crit's extra healing is paid out too, but the paid-out heal shows in the normal heal color.
- **The HUD replacements (Pack Box, Go Faster)** run on the game's HUD every frame while the item is installed. They do nothing when no one holds the item.
- **The taunt colour** (orange-red) was picked so the ring doesn't read as Expose's blue "takes more damage" ring. The ring is Merc's Expose shape, so a taunted enemy that is also Exposed shows both rings.
- **The Cardboard Box picture** is the 128 px closed-box sprite scaled up onto the 256 px background, so it looks a little softer than the open-box icon. A sharp one would need new art.
- **The Speedispenser top-up for other players.** The boost's seconds left are only known on the host, so another player's PC offers the top-up whenever the dispenser holds 0.1 of a charge. The host charges the real cost and does nothing if the dispenser holds less. The "Top up speed boost" prompt is English in every language.
- **The Suppression quotes** are English in every language. A PC without this patch would show the quote's token name instead of the line, which is one more reason every player needs it.
- **Item displays on Seeker.** Nine of the 31 places are first placements, not fine-tuned one by one, so one may clip into the body or float a little. Only Seeker so far; the other survivors added since TinkersSatchel 6.0.1 still show none of its items.
- **The Cardboard Box preview** keeps the object's rotation, as TinkersSatchel places it. A drone or turret is put on the nearest safe ground when it's placed, so it can land a little off its preview; anything packed with it is placed at its own offset from the landing spot.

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
- `Go Faster: Huntress's Blink and Phase Blink count as handled ...` and `Go Faster survivor boosts: ... now get their own boost; 16 skill defs count as handled`, at the first run start
- `Ice Wall launch pad: ...`, at the first run start, only with `GoFasterIceWallLaunchPad = true`
- `Taunt visuals: the Taunt debuff shows the War Cry face in the taunt colour, and each taunted enemy gets a ring in that colour`, `Chestplate material: ...` and `Cardboard Box icon: the closed-box icon in the equipment slot is drawn over the game's equipment background`, at the first run start
- `Recombobulator stage price: ...`, `Speedispenser top-up: ...`, `Anti-Air death quotes: ...` and `Cardboard Box preview: ...`, at the first run start, each only with its setting on

A line with "not applied" means your TinkersSatchel or game isn't the version this patch expects, and it left that part alone.

It's free and comes as is, without warranty.

## License

[GPL-3.0](LICENSE). TinkersSatchel itself is GPL-3.0; this patch contains none of its code.

## Credits

- ThinkInvis, for TinkersSatchel.
- This patch's code was written with AI assistance (Claude, by Anthropic).

Not affiliated with, endorsed by or sponsored by Gearbox, Take-Two or Hopoo Games. Risk of Rain 2 and TinkersSatchel belong to their owners.
