# Changelog

## 0.2.8 (not published)

One more visual in section `7. Missing visuals`, on by default. TinkersSatchel gives its items display rules (where each item shows on a survivor's body) for the 13 survivors it knew, so on the survivors added since, none of its items show. Seeker is the first to get them. Visuals only, every PC. Offline checks only; not tested in game yet.

- Item displays on Seeker: Seeker shows each TinkersSatchel item it holds, 31 items and equipment in all, each with one rule in TinkersSatchel's own shape: its own display model on one of Seeker's bones, with a position, angle and size. 22 were placed by hand in game; the other 9 are first placements, looked at in game but not fine-tuned. The rules go into TinkersSatchel's own display lists during its plugin start, right after it sets its items up (not at the first run start), so the game reads them with TinkersSatchel's other rules. An item turned off in TinkersSatchel's config gets none, and a rule TinkersSatchel already has for Seeker is kept (`NewSurvivorDisplays`, #31).

## 0.2.7 (not published)

Two more unfinished parts in section `5. Unfinished item parts`, each on by default and set up at the first run start. 0.2.3 looked at both and left them as they were; Mentalize's call is to keep each item as its author meant it and to change only what doesn't work that way, so 0.2.7 changes both. Host only. Offline checks only; not tested in game yet.

- Nautilus Protocol: its text says the pinged ally takes 50% of its maximum health. TinkersSatchel doubles the self-hit to cancel the game's halving of damage between allies, but the hit also went through the drone's own damage sum: its damage items (Crowbar, Focus Crystal and the like, which Engineer turrets copy from their owner) and debuffs on it made it bigger, so an itemed drone could lose far more than half, or die. The self-hit is no longer doubled and carries the game's own flag for exact damage, so the drone takes exactly 50% of its full health (health plus shield). The drone is still the attacker, and the blast on enemies is unchanged (`NautilusExactSelfHit`, #26).
- Pinball Wizard on Commando's Phase Round: the author's own note says Pinball doesn't work with Phase Round. The round never bounced; it only got Pinball's melee roll. Now the first enemy each Phase Round passes through starts Pinball's bullet bounces, the same as a bullet's hit, with TinkersSatchel's own numbers and projectile blacklist, and the melee ball no longer rolls for that round (`PinballPhaseRound`, #27).
- 0.2.3's note that both were left as they are no longer holds.

## 0.2.6 (not published)

Four ideas TinkersSatchel's author noted in its code but didn't build, in the new section `8. Optional ideas`. Each changes how something plays or looks, so each is off by default; turn one on in the settings file with the game closed. Each is set up at the first run start. Offline checks only; not tested in game yet.

- Quantum Recombobulator: a reroll prices the new interactable at the run's difficulty at that moment, so late in a stage it costs more than the stage's own chests. On, a rerolled interactable gets the price the rest of the stage has (the difficulty when the stage began), and so do a rerolled multishop's terminals (`RecombobulatorStagePrice`, #36). Host only.
- Engineer's Speedispenser: while you have its speed boost, the dispenser won't give another. On, using it then starts the boost over at 15 s for the part of a charge you used up, at least 0.1 of a charge, and the prompt says "Top up speed boost" (`SpeedispenserTopUp`, #38). The host works out the cost and gives the boost; each PC's own setting decides whether its player sees the prompt.
- Artifact of Suppression: a player who dies in the air gets one of the game's ordinary death quotes. On, with the artifact on, such a death gets one of three quotes of its own, in chat and on the game-over screen; the game's special quotes stay (`AntiAirDeathQuotes`, #40). The host picks the quote. The three lines are added to the game's text on every PC with this patch, whatever its setting, so each PC can show the host's pick.
- Cardboard Box: while placing what the box holds, only a floating arrow shows where it will land. On, a see-through copy of it stands at the landing spot in the game's Engineer blueprint look, red when it can't be placed (`PackBoxGhost`, #35). Visuals only, for the PC's own player. It needs `RemovedHookReplacements`, which loads the box, and turns itself off with one line without it.

## 0.2.5 (not published)

Three small visuals in the new section `7. Missing visuals`, each on by default, set up at the first run start, and made only from the game's own assets. Visuals only, every PC. Offline checks only; not tested in game yet.

- Taunt: TinkersSatchel shows its Taunt debuff (from Macho Moustache, Engineer's Chaff and the Bulwark Drone) with the game's plain white crossed-swords icon and no marker on the taunted enemy. The debuff now uses the game's War Cry face, tinted orange-red, and each taunted body gets a copy of Merc's Expose ring in the same colour while the debuff lasts, through the game's own temporary-effect update (`TauntVisuals`, #33). Each PC shows it from the debuff the host syncs.
- Chestplate: its plate uses the game's small-chest material, which forces shiny spots onto it. It now gets a copy of that material with the forced shine off (`ChestplateMaterial`, #34).
- Cardboard Box: while it holds something, the equipment slot shows a closed-box picture with no background. That picture is now drawn over the game's equipment background, like the open-box icon (`PackBoxClosedIcon`, #34). The boxed ally's card keeps TinkersSatchel's own picture. It is shown through the Cardboard Box replacement, so it is off when `RemovedHookReplacements` is.
- Spare Drone Parts on the Bulwark Drone (#32): nothing changed; TinkersSatchel 6.0.1 already has display rules for it. Added to the round 3 checks.

## 0.2.4 (not published)

Go-Faster Stripes on the survivors that came after TinkersSatchel 6.0.1, in the new section `6. Go Faster`. Each boost is 1 + BuffFrac x its own number x stacks, moves only its user (no extra damage or push on enemies) and has its own number in that section. Offline checks only; not tested in game yet.

- Huntress: TinkersSatchel looks up Blink and Phase Blink by names game 1.5.x no longer uses, so both got their own boost and the generic speed buff on top. Both now count as handled, so they get only their own boost (`GoFasterHuntressBlink`, #42). Host, where the generic buff is given.
- Eleven utility skills of Railgunner, Void Fiend, Seeker, CHEF, False Son, Drifter and Operator get their own boost instead of the generic speed buff (`GoFasterSurvivorBoosts`, #29). The numbers are 0.5, except Seeker's two vehicles (0.35) and False Son's Meridian's Will (0.25). Railgunner's mine pushes her further, and she gets the game's fall-damage protection until she lands. Railgunner's part runs on the host; the rest runs on each player's own PC. A skill whose game code isn't the expected shape keeps the generic buff, with one log line.
- Artificer's Ice Wall launch pad, off by default (`GoFasterIceWallLaunchPad`, #30). On: instead of teleporting Artificer onto her wall, each pillar of a wall whose Artificer holds Go-Faster Stripes launches any player who runs into it up and forward (25 m/s up and 15 m/s forward at one stack, up to double with more stacks), with air control and no fall damage, at most once every 0.75 s. Enemies aren't launched. Every PC adds pads to its own pillars; the host gives the fall-damage protection.

## 0.2.3 (not published)

Four parts of items that TinkersSatchel's author left unfinished. Each is its own setting in the new section `5. Unfinished item parts`, on by default, and is set up at the first run start. Offline checks only; not tested in game yet.

- Go-Faster Stripes on REX: the launch speed from DIRECTIVE: Disperse and Bramble Volley now grows by the item's whole boost, as its config text gives it (2 times at one stack with the default numbers), instead of the square root of it (1.41 times) (`GoFasterRexLaunch`, #23). Only REX's own launch in the air changes. Every PC.
- Defibrillator: four heal sources now roll its crit for the body that caused the heal: a Drone command's healing nova, a minion that heals its owner by hitting, Remote Caffeinator sodas and the Nameless boss health bar (`DefibHealSources`, #24). Host only.
- Lemurian's Claw: a chest bought with the Claw now runs the game's global purchase event, as a normal purchase does (`ClawPurchaseEvent`, #25). Host only.
- Broken Bulwark Drone: each one that spawns gets a copy of the game's own broken-drone smoke and sparks, taken from the broken Gunner Drone (`BrokenDroneEffects`, #28). Visuals only. Every PC.
- Looked at, nothing changed: Nautilus Protocol's doubled self-hit is right (the game halves damage between allies, #26), and Pinball Wizard on Commando's Phase Round is left as it is until its bounce is decided (#27).

## 0.2.2 (not published)

- Timelost Rum's melee copies: game 1.5.1 moved melee damage from `OverlapAttack.PerformDamage` to `PerformDamageServer`, so the IL hook that queues the copies no longer fits, and Timelost Rum's setup stopped there with its 14 later hooks left out (#21). That setup now runs to the end, and TinkersSatchel's own melee step runs in `PerformDamageServer`, right before each hit's damage, where the hook placed it. Host only, as before. The step is added next to the hit's own code, which stays as it was, so other patches that look for that code still find it. This only happens where the game's `PerformDamage` no longer deals the damage itself; on a version where it still does, TinkersSatchel's own hook runs. If `PerformDamageServer` isn't the expected shape, one line says melee hits don't get Rum copies and the rest of the item still loads.
- An IL hook in a rebuilt item setup that fails as it applies is skipped and logged once; the item's later hooks still go in.
- An item whose only outdated hook still exists but no longer fits is rebuilt too, uninstall included.

## 0.2.1 (not published)

- Wrangler's replacement now speeds up the skill recharge of the turrets and drones it reaches: x1.4 at one stack, +0.4 per extra stack, like its attack speed bonus. TinkersSatchel 6.0.1 multiplied recharge by 0.4 at one stack, which slowed it. Off with `WranglerRechargeBoost = false` (new setting, on by default).

## 0.2.0 (not published)

- Six items whose hooks game 1.5.x removed get their install and uninstall rebuilt with a replacement on the method the game uses now: Golden Gear, Wrangler, Pack Box, Go Faster, Mug and Timelost Rum. Unstable Bomb's zone hook gets one too (`RemovedHookReplacements`, #11, #10).
- MonoMod finds TinkersSatchel's hook handlers by name, so a method that can't load no longer stops the other hooks in its item. This brings back Timelost Rum's void link to Mug (`HandlerLookup`, #9).
- A replacement that keeps throwing switches itself off after 10 errors; a rebuilt hook whose handler doesn't fit the game is skipped and logged.
- Item text, startup and hook skipping unchanged from 0.1.0; round 1 (2026-12-06) saw TinkersSatchel load and Bramble Ring show its name.

## 0.1.0 (not published)

First build, for TinkersSatchel 6.0.1 on game 1.5.x. Similar changes ran inside the author's earlier patcher until 2026-12-05; this build hasn't run in game yet.

- A TinkersSatchel hook that doesn't match the game is skipped and logged, so its setup keeps going (`SkipOutdatedHooks`).
- Each item's setup steps run on their own (`ItemSetupIsolation`).
- Item names and descriptions are set after each language change (`ItemTextRefresh`).
- The per-frame config update uses the game's current language method (`AutoConfigUpdate`).
- A taunted enemy's target with no body is cleared before the taunt tick (`TauntStaleTarget`).
- A missing attacker master's luck reads as zero in Icarus's ignite roll (`IcarusMissingMaster`).
- Off by default: Headset skips bodies with no inventory (`HeadsetNoInventory`).
