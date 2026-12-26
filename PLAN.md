# Five removed TinkersSatchel items: plan to pick from

Written 2026-12-06. Nothing is built. **He picked all five, A versions (2026-12-06).** Full design: `docs/superpowers/specs/2026-12-06-tinkers-revived-design.md`. Pick a version for each item (or skip it), and I'll write the full design for the ones you pick.

> **Note (2026-12-25):** The TinkersSatchel Unofficial Patch preloader (`patcher/`) was later combined into this repository so the plugin and preloader patcher live and ship together as one mod. The historical planning notes below reflect the original split decision when work started.

The numbers below are his last shipped defaults (TinkersSatchel 5.2.5). They stay the same unless you change them.

## What every version shares

- **A separate plugin.** Working name: *Tinkers Revived*. Adding items needs a regular BepInEx plugin. The TinkersSatchel Unofficial Patch is a preloader and stays fixes-only.
- **His art, loaded from his install.** Every icon, model and material for these five still ships inside `TinkersSatchel.dll`. The plugin borrows the asset bundle his mod already loads (`TinkersSatchelPlugin.resources`). Nothing of his goes into our download. If an asset is missing, that item stays off and logs one line.
- **New code on the game's own systems, not his old code:**
  - **Channeled items** replace TILER2's fake items. They're copies that count for effects but can't be scrapped, printed or dropped.
  - **The game's item-sharing component** (`ItemShareController`) replaces TILER2's item ward. It hands channeled copies to everyone on a team within range and draws tethers to them.
  - **The game's Functional Coupler** replaces his Rucksack slots. It's the game's extra-equipment item: you cycle with interact + equipment.
  - **The game's "equipment used" event** reports which slot and set fired. Reacting to equipment use needs no patching.
- **Everyone in the lobby needs it.** New items and an artifact change the game's item list. Everyone needs the same version with the same items on, or multiplayer breaks.
- **It steps aside for him.** If a TinkersSatchel update brings one of these back, ours turns off.
- **Each item has its own switch**, off until you turn it on.
- **Tests:** a harness like the other patches, then a live round for each item.

## 1. Artifact of Reconfiguration

**Was:**
- Start with 3 equipment slots (from 2 Rucksacks).
- Equipment is used up instead of recharging.
- Each stage adds 3 extra equipment barrels per player, each with a 20% chance to be an equipment multishop instead. Prices follow the stage.

**Options:**
- **A. Same rules on the game's Coupler (my pick).** Each player starts with 2 Functional Couplers, given as channeled copies so they can't be scrapped or printed. Using equipment empties that slot. The extra barrels and multishops spawn as before.
- **B. Charges instead of whole equipment.** Each use takes one charge, and the equipment is gone at zero. Fuel Cells then mean extra uses. This needs a patch to stop recharging, so it's a bit more work than A.
- **Add-on for either:** when used-up equipment is removed, swap to your next held equipment automatically.

**Notes:**
- **Needs Alloyed Collective on in the run.** The game won't give a Coupler from a disabled expansion.
- **Work:** small, about one session. It's a good first build: it proves the plugin, the art loading and the lobby-wide setup.

## 2. Mostly-Tame Mimic

**Was:**
- White item. Each stack copies one of your other items at random.
- The pick is mostly whites. Weights: white 0.8, green 0.2, red 0.1, yellow and lunar 0.05.
- It draws from about a fifth of your item types in each tier.
- All copies reshuffle every 15 seconds.
- It never copied scrap, consumables or summon items.

**Options:**
- **A. Same item on channeled copies (my pick).** Each Mimic stack is one channeled copy of a random item you own, reshuffled every 15 s. The copies count for effects, can't be scrapped, printed or dropped, and vanish cleanly when the Mimic goes.
- **B. Calmer Mimic.** Same as A, but it reshuffles when a stage starts and when you pick up an item, not every 15 s. It's easier to plan around, and it changes stats less often during fights, which helps your lag.
- **C. Visible Mimic** (an add-on to A or B). The item's tooltip lists what it's copying right now.

**Never copies:**
- scrap and consumables
- items the game tags as not copyable
- items that summon allies, such as Queen's Gland, Empathy Cores and the new drone items. Reshuffling those would spawn and kill allies every few seconds.

**Notes:**
- The host runs the logic.
- **Work:** small to medium, about one session.
- His text still says Chaotic Effigy corrupts Mimics, but Chaotic Effigy was never finished; he removed it in 2023. There's no void link to restore.

## 3. Gup Ray

**Was:**
- Void red item that corrupts Shrink Ray.
- Once every 5 s, hitting an enemy splits it into 2 copies at half size, with 25% of its health and damage and 50% of its speed and attack speed.
- Each stack allows one more split of the same enemy.
- It never splits Mithrix, Voidling or the Twisted Scavenger.

**Why it's gone:** he pulled it as "very broken, can't figure out why", so the first job is finding the cause in a live test. Reading his old code turns up two likely suspects:
- It edited each copy's base stats by hand, and the game's stat update can overwrite those.
- It deleted the original enemy outright instead of letting it die. That can skip death handling: kill credit, on-kill effects and boss bars.

**Options:**
- **A. Faithful (my pick).** Same rules, built on the game's own splitter (the one Gups use):
  - A hidden counter item travels with each copy. The splitter already copies hidden items.
  - Stat cuts go through R2API's stat hooks instead of edited base stats.
  - The original dies normally.
- **B. Split on kill.** Enemies you kill have a chance to burst into 2 weaker copies, like a Gup does. It never cuts into a fight, but it adds enemies, gold and XP after kills.

**Either way:**
- **No split when the pack's enemy caps are full** (MonsterLimit / HardEnemyCap). It can't feed the enemy runaways you've had before.
- **Shrink Ray link:** Shrink Ray still exists in 6.0.1, so the corruption link can come back.

**Notes:**
- The host runs the logic.
- **Work:** medium, plus finding his bug.

## 4. Item Drone

**Was:**
- A broken drone that costs items instead of gold. It shows up as often as an Equipment Drone.
- Insert up to 5 whites, 3 greens or 1 red of one item.
- The drone follows you and gives those items to every ally within 1000 m.
- It drops the items when it dies.

**Can't reuse his prefabs:** his drone prefabs still reference TILER2's ward and four Tinkers classes that no longer exist. Either version builds a new drone from a vanilla one and reuses only his model and icon.

**Options:**
- **A. Sharing drone (my pick).** The drone carries the game's item-sharing component.
  - Allies in range get channeled copies of what you fed it, with tethers showing who's linked.
  - Default range is much smaller than 1000 m (say 60 m).
  - Your choice of players only, or players plus their minions. Sharing with every drone and turret means a lot of stat updates.
- **Add-on:** interact with your living Item Drone to feed it more items, instead of one batch per drone.
- **B. Item Beacon.** No drone body: the interactable is a beacon that shares items with everyone in a circle around it for that stage. Much less work (no AI, no new character), but it stays put and the items stay with it.

**Notes:**
- **Check first:** how a custom drone behaves with the new Alloyed Collective drone features (drone upgrades and combining).
- **Work:** the largest, two or three sessions.

## 5. Scavenger's Rucksack

**Was:**
- Yellow item, with a 5% chance to drop from a Scavenger's backpack.
- +1 equipment slot per stack.
- You cycled by using equipment with the scoreboard open.

**Why a straight copy adds nothing:** the game's Functional Coupler now does exactly that.

**Options:**
- **A. Rummaging Rucksack (my pick).**
  - Counts as a Functional Coupler: +1 equipment per stack, as a channeled copy.
  - After you use your equipment, it pulls out the next held equipment that's charged.
  - Every held equipment already recharges in the background, so stacking Rucksacks gives back-to-back equipment uses.
  - Same 5% drop from Scavenger backpacks.
- **B. Leave it out.** The Coupler covers it.

**Notes:**
- **Needs Alloyed Collective on in the run.**
- **Work:** small. It reuses the artifact's equipment code.

## Suggested order

1. Artifact: the smallest, and it proves the plugin
2. Mimic
3. Rucksack: shares the artifact's equipment code
4. Gup Ray: needs a live hunt for his bug
5. Item Drone: the biggest

## Your picks

- [ ] Which items, and A or B for each
- [ ] Does everyone in your lobby have Alloyed Collective? The artifact and the Rucksack need it.
- [ ] Its own private repo for the plugin (my pick), or inside the TinkersSatchel patch repo?
- [ ] Name: *Tinkers Revived*, or yours

**After your picks:** a full design for the items you chose, a reviewer read, a build plan, then building after your yes.
