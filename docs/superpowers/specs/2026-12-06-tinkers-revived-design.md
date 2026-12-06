# Tinkers Revived: design

Status: **approved by him, 2026-12-06** ("Approve it"). Nothing is built yet. The pick list it comes from is `tinkers-revival/PLAN.md`. His answers are under "Decided with him" at the end.

## Intent

TinkersSatchel 6.0.0 removed five pieces of content, saying they were "untenable to support due to added complexity in the inventory system". They are Item Drone, Mostly-Tame Mimic, Gup Ray, Scavenger's Rucksack and Artifact of Reconfiguration. Mentalize wants them playable again in his modded Risk of Rain 2 pack "in a new and fresh way whilst still only patching it, not touching any of his actual files or redistributing". He plays with friends in multiplayer, usually as host. He picked the recommended (A) version of every item in PLAN.md.

## Goals

- All five playable in his pack, each with its own switch.
- Built on the game's own 1.5 systems rather than the old TILER2 tricks.
- Their art comes from the installed TinkersSatchel.dll at runtime.
- Each item ships alone, in the order below, with a live test round each.

## Non-goals

- No fork or reupload of TinkersSatchel. None of the author's files ship in our package, and his files on disk are never changed.
- No copied code. Reading his GPL-3.0 5.2.5 source for behaviour and numbers is fine; the code is new.
- No public release. The repo is private. Any later public step follows the CompatShield public-conduct rules and needs his yes.
- Not in v1:
  - Mimic tooltip showing what it copies
  - artifact auto-swap
  - Item Drone top-up
  - item models shown on characters (item displays)
  - Dronemeld compatibility
  - Command Terminal giving items to Item Drones (that code lived in his equipment and is gone)

## Anti-goals (failure even if it technically works)

- Anything that edits, renames or redistributes the author's files.
- Breaking the lobby: two PCs with different switch settings must still be able to play together.
- New lag sources. He has a long lag history:
  - inventory changes every frame
  - sharing items with every drone and turret
  - enemy splits past his enemy caps
- Quietly bringing back items he banned. His `LockedItems` list bans Functional Coupler (`ExtraEquipment`) and the summon items `BeetleGland`, `RoboBallBuddy`, `MinorConstructOnKill` and `TitanGoldDuringTP`.

## Constraints

- **Game 1.5.x inventory.** Stacks are permanent, temp, channeled or rented. `GetItemCount` returns the effective count (all four added, zero if the item is disabled). `GiveItem` and `RemoveItem` act on permanent stacks only. Channeled stacks count for effects but can't be scrapped or dropped.
- **TinkersSatchel 6.0.1.** It's deprecated, with no fork and no updates expected. Its bundle is `internal static AssetBundle TinkersSatchelPlugin.resources`, loaded in its Awake.
- **Installed R2API modules:** Core 5.3.0, Items 1.0.8, Language 1.1.0, Prefab 1.1.1, Director 3.1.3, Networking 1.0.4, RecalculateStats 1.7.0, ContentManagement 1.1.0, Addressables, ArtifactCode, Deployable.
- **Every PC needs the same version, because this adds content.** The host runs all gameplay logic.
- **His pack:**
  - `MonsterLimit = 20` and `HardEnemyCap = 40` (Mentalize.PackTuning.cfg / Mentalize.HangLimits.cfg).
  - The `LockedItems` list in Mentalize.PackTuning.cfg.
  - Tinkers' Shrink Ray is on (`[Items.ShrinkRay] Enabled = true`).
- **Install only with the game closed**, through the on-close script used by his other patches.
- **Repo rules:**
  - repo-standard skill: labels, issues, Roadmap, one topic per PR, merges on his yes
  - one issue per proven problem
  - TESTING.md log
  - commits end with the Co-Authored-By line

## Approaches

**Overall shape (decided):**
1. **Separate BepInEx plugin with new code on the game's 1.5 systems, art loaded from his install. Picked.** Fresh, as he asked. It uses the game's channeled items, item sharing and equipment sets, which now cover what TILER2 used to fake.
2. **Port his 5.2.5 code behind a small TILER2 stand-in.** Rejected:
   - it rebuilds the exact pieces the game replaced (FakeInventory, ItemWard)
   - it brings back the bugs he gave up on
   - it isn't "fresh"
3. **Put it inside the TinkersSatchel Unofficial Patch.** Rejected:
   - that's a BepInEx preloader, and content registration belongs in a plugin
   - mixing fixes with new content muddles which PCs need what, and the tests

**Per item:** the A version of each, as in PLAN.md. The B versions not picked:
- artifact: charges instead of whole equipment
- Mimic: calmer reshuffle
- Gup Ray: split on kill
- Item Drone: static beacon
- Rucksack: leave it out

**Extra equipment slots (decided, his yes 2026-12-06).** PLAN.md built the artifact and the Rucksack on the game's Functional Coupler, but he banned the Coupler on 2026-11-08. So we use a hidden counter item of our own, added into the game's equipment-set count by one IL hook. No Coupler appears, his ban stays as it is, and it doesn't need Alloyed Collective on in the run. Rejected: real Couplers given as channeled stacks, which would put a banned item back in inventories and needs Alloyed Collective on.

## Shared foundation

**Project:**
- **Folder:** `RoR2 Mod Watcher\tinkers-revival`.
- **Repo:** private, IsaiahAnson/TinkersRevived, GPL-3.0, set up by the repo-standard skill. Display name: Tinkers Revived.
- **Plugin GUID:** `com.Mentalize.TinkersRevived`. Thunderstore-style package name `Mentalize-TinkersRevived`, installed to `BepInEx\plugins\Mentalize-TinkersRevived`.
- **Dependencies:** a hard `[BepInDependency("com.ThinkInvisible.TinkersSatchel")]`, plus the R2API modules it uses.
- **Lobby rule:** R2API `NetworkCompatibility(EveryoneMustHaveMod, EveryoneNeedSameModVersion)`.
- **Build:** targets netstandard2.1, plus net472 for the test harness. Same layout as `tinkers-unofficial-patch`: the csproj with `RoR2Managed`/`RoR2Profile` properties, `tools\run_tests.ps1`, `tools\install_on_close.ps1`.

**Art.** After TinkersSatchel's Awake, read `TinkersSatchelPlugin.resources` by reflection. All paths start with `Assets/TinkersSatchel/` and are confirmed in the 6.0.1 bundle:

| Item | Pickup model | Icon |
|---|---|---|
| Mostly-Tame Mimic | `Prefabs/Items/Mimic.prefab` | `Textures/ItemIcons/mimicIcon.png` |
| Gup Ray | `Prefabs/Items/GupRay.prefab` | `Textures/ItemIcons/gupRayIcon.png` |
| Scavenger's Rucksack | `Prefabs/Items/ExtraEquipment.prefab` | `Textures/ItemIcons/extraEquipmentIcon.png` |
| Artifact of Reconfiguration | none | `Textures/ArtifactIcons/DisposableEquip_on.png`, `..._off.png` |
| Item Drone | model `mdlItemDrone` inside `Prefabs/Characters/ItemDrone/ItemDroneBody.prefab` and `ItemDroneBroken.prefab` | `Textures/BodyIcons/ItemDroneIcon.png` |

- **Drone prefabs:** take only the model subtree. These prefabs carry components whose scripts no longer exist (`TILER2.ItemWard`, `ItemDroneDropOnDeath`, `ItemDronePurchaseController`, `PickupPickerControllerFilteredSelector`, `ItemDroneWardPersist`).
- **Missing art:** if the field or an asset is missing, use a placeholder (a vanilla icon, no model) and log one warning naming the asset. Still register the content, so the item list matches on every PC.

**Registration:**
- **Always register everything** on every PC, whatever the switches say: the four items, two hidden counter items, the artifact, and the drone's body, master and interactable. Item lists then never differ between PCs.
- **Switches (host config, all off by default):**
  - Items: an item that's off never drops and is never granted.
  - Item Drone: its spawn card goes to the director only when it's on.
  - Artifact: no switch. The lobby's artifact toggle is the switch.
- **Internal names:** `TKREV` prefix, for example `TKREVMimic`, `TKREVGupRay`, `TKREVRucksack`, `TKREVGupCounter`, `TKREVExtraSlot`, `TKREVArtifactReconfig`, `TKREVItemDroneBody`. Display names stay his: Mostly-Tame Mimic, Gup Ray, Scavenger's Rucksack, Item Drone, Artifact of Reconfiguration.

**Steps aside:** once the item catalog is ready, look for his originals by internal name. His naming is `TKSAT` plus the class name: `TKSATMimic`, `TKSATGupRay`, `TKSATExtraEquipment`, and the artifact from `DisposableEquip`. Check the exact strings against the 5.2.5 source. If one exists again, ours acts as switched off and logs that once.

**Text:** our own tokens with a `TKREV_` prefix, English, added through R2API Language. Numbers in descriptions come from the config.

**Config:** `Mentalize.TinkersRevived.cfg`, one section per item. Each section has `Enabled = false` plus the tuning values below, which are his 5.2.5 defaults unless marked.

**Logging:**
- One line per item at load, saying it's registered and whether it's on.
- One line per hook giving the shape check result: applied, or "not applied".
- Nothing per frame. Per-event lines (splits, reshuffles) only behind a `DebugLog` setting.

**Tests:**
- A console harness like `tinkers-unofficial-patch\tests`:
  - logic with stand-ins
  - Cecil checks against the real RoR2.dll and TinkersSatchel.dll, confirming the members and IL shapes each hook needs
  - a check that every asset path above exists in the bundle
- **A solo live round per item on a test copy of Default** (his pick, 2026-12-06), using a checklist issue and TESTING.md.
  - The profile is named `Revived Test` (my call). It's made with the game closed, through the mod manager's own copy-profile option or a folder copy, and stays in step with Default's mod list.
  - Default doesn't get the plugin until a batch is ready, so friends can always join.
- **Handoff to friends:** when he's happy with a batch, it goes onto Default and friends get one zip. Every PC needs the exact same version. The multiplayer round with a friend happens at that handoff, and an item only counts as done after it.

## Shared piece: extra equipment slots

- **Counter item `TKREVExtraSlot`:**
  - tier NoTier, hidden, `canRemove = false`
  - tags CannotSteal, CannotCopy, CannotDuplicate, CannotTransform, CannotDisable
- **The hook:** IL on `Inventory.RecalculateEquipmentSetsServer` (private). The method calls `GetItemCountTotal(DLC3Content.Items.ExtraEquipment)` and `GetItemCountEffective(DLC3Content.Items.ExtraEquipment)`.
  - After each call, add our counter's matching count plus the Rucksack's count.
  - If both calls aren't found, log "Extra equipment slots: not applied". The artifact and Rucksack then give no slots, and everything else still works.
- **Refresh:** after granting the counter, make sure the set count updates. Call `inventory.RefreshInventoryStateServer()` (public) if the grant doesn't trigger it already. Verify which.
- **Cycling:** the game's own control (interact + equipment) works with no changes. `EquipmentSlot` checks `inventory.accessibleEquipmentSetCount > 1`, not Coupler ownership.
- **Not used:** real Couplers (`DLC3Content.Items.ExtraEquipment`). He banned them, and `ChangeItemStacksCount` refuses items from an expansion that's off in the run.

## 1. Artifact of Reconfiguration

- **ArtifactDef** through R2API, with on/off icons from the bundle.
- **Text:** "Start with 3 equipment slots. Equipment is used up instead of recharging, and equipment barrels are more common."
- **Run start (host):** each player's master gets `ExtraSlots` (2) × `TKREVExtraSlot`, as permanent stacks. Cover players who join mid-run too: his old code used `Run.onPlayerFirstCreatedServer`.
- **On use (host):** subscribe to `EquipmentSlot.onServerEquipmentActivatedDetailed (EquipmentSlot, EquipmentIndex, in EquipmentLocation)`. If the artifact is on and the slot's body belongs to a player, empty that location with `inventory.SetEquipment(EquipmentState.empty, in location)`.
  - **Players only (my call).** His old version also emptied Equipment Drones and AI after one use.
  - **Transforming equipment:** the event fires after the charge is spent but before the game's transform-on-use step, which reads the slot again. Check that order. If the equipment has a transform, let the transform happen instead of emptying the slot.
- **Each stage (host):** after `SceneDirector.PopulateScene`, spawn `ExtraEquipmentSpawns` (3) × participating players extra interactables.
  - Each is an equipment barrel, or an equipment multishop at `MultishopChance` (20%).
  - Random placement, up to 10 tries each.
  - Money costs scaled by difficulty, as his code did.
  - Load the spawn cards through Addressables. Skip stages with no director or interactables; his pack has a stage with no interactable pool.
- **Known effect:** Gesture of the Drowned auto-fires, so equipment is used up at once. Accepted.
- **Work:** about one session, including the foundation and the slot hook.

## 2. Mostly-Tame Mimic (A)

- **Item:** `TKREVMimic`, white (Tier1), tags Utility and CannotCopy. CannotCopy so turrets and minions that copy inventories don't get Mimics.
- **Controller (host only):** a component on the master, added when the Mimic count goes above 0 and removed at 0. It reacts to `Inventory.onInventoryChanged`.
- **Copies:**
  - Each Mimic stack is 1 channeled stack of a picked item.
  - The controller records exactly what it gave (item → count) and only ever removes that with `RemoveItemChanneled`, so other channeled sources, such as the game's item sharing or the Item Drone, aren't touched.
  - When the controller is removed, its copies go too.
- **Eligible items:**
  - `GetItemCountPermanent > 0`, so copies, temp and rented items are never copied
  - not hidden, tier not NoTier, not one of our own items
  - no `Scrap`, `PriorityScrap` or `CannotCopy` tag
  - not on the config `Exclude` list
- **`Exclude` default:**
  - consumables and their used-up versions: ExtraLife, ExtraLifeVoid, FragileDamageBonus, HealingPotion, RegeneratingScrap, and the `...Consumed` versions
  - summon items: BeetleGland, RoboBallBuddy, MinorConstructOnKill, TitanGoldDuringTP, DroneWeapons, DronesDropDynamite
  - any other item in the current catalog that summons allies or drones when gained. List them from the DLC3 items.
- **Picking (his algorithm):**
  - Group eligible items by tier.
  - In each tier, keep a random `ceil(n × (1 − Spikiness))` item types, at least 1. Spikiness is 0.8.
  - Pick a tier by weight: T1 0.8, T2 0.2, T3 0.1, Boss 0.05, Lunar 0.05, others 0. Void tiers count as their base tier.
  - Pick an item at random from that tier's list.
  - The list is rebuilt at each reshuffle.
- **Reshuffle:** every `ScrambleSeconds` (15). Also when the Mimic count changes, or when a copied item's permanent count drops to 0.
  - Do the remove-and-give in as few inventory changes as the game allows, ideally one change event per reshuffle.
  - Randomness: host-side, seeded from the run.
- **Work:** about one session.

## 3. Scavenger's Rucksack (A)

- **Item:** `TKREVRucksack`, yellow (Boss tier), tags Utility, EquipmentRelated and WorldUnique, so it stays out of normal drop pools.
- **Where it comes from (host):** a Scavenger's backpack drop is replaced with the Rucksack at `DropChance` (5%). His code hooked `ChestBehavior.RollItem` on the object named `ScavBackpack(Clone)`. Check both still hold in 1.5.
- **Slots:** each stack is +1 equipment set, counted in the shared slot hook.
- **Rummage (host, holder has 1 or more):** after an equipment use, once the game has spent the charge and run any transform:
  - if the active equipment now has 0 charges or is gone, switch the active set in the same slot to the next set that holds equipment with at least 1 charge, searching forward and wrapping, using `inventory.SetActiveEquipmentSet(byte)`
  - if none is charged, stay put
  - doing this one fixed update later is fine if that avoids fighting the game's own post-use code
- **With the artifact on:** used-up equipment empties the slot, then the Rummage moves on. Same code path.
- **Work:** small, after the artifact.

## 4. Gup Ray (A)

- **Item:** `TKREVGupRay`, void red (VoidTier3), tag Utility.
  - It corrupts Tinkers' Shrink Ray through a `ContagiousItem` item relationship. Find Shrink Ray by internal name when the catalog loads; it's expected to be `TKSATShrinkRay`, so confirm.
  - If Shrink Ray isn't found, skip the corruption and log one line.
- **Counter item `TKREVGupCounter`:** NoTier, hidden. In 1.5, `BodySplitter` copies only NoTier items to the splits (`CopyItemFilter`), so the counter travels with each copy.
- **Trigger (host, on `OnHitEnemy`):** all of these must hold:
  - the attacker's effective Gup Ray count `n` is above 0
  - the victim has a master and an inventory, and isn't the attacker
  - the victim's body name doesn't contain `Brother`, `VoidRaidCrab` or `ScavLunar`
  - the victim's counter is below `n`
  - `SplitCooldown` (5 s) has passed for this attacker
  - the monster team has fewer than `SplitLimit` living members. `SplitLimit` defaults to 20 (my call), matching his MonsterLimit.
- **Split:**
  1. Give the victim +1 counter.
  2. Play the Gup split effect.
  3. Run `BodySplitter` with: `body` = victim, `masterSummon.masterPrefab` = the victim's master prefab, `count = 2`, `splinterInitialVelocityLocal = (0, 20, 10)`, `minSpawnCircleRadius = 3`, `moneyMultiplier = 0.5`.
  4. **Boss group first.** If the original is in the teleporter's boss group (a `CombatSquad`), make sure both copies are members before the original goes. `CombatSquad` may add summons on its own (`propagateMembershipToSummons`); if it doesn't, call `AddMember`.
  5. **Remove the original quietly (his pick, 2026-12-06):** no death event, so no kill credit, gold, XP, on-kill effects or Artifact of Sacrifice roll. The copies carry the rewards (`moneyMultiplier` 0.5 each).
     - Destroy its body and then its master through the game's network-aware despawn (`CharacterMaster.DestroyBody`, then a network destroy of the master object). Use whatever vanilla uses to despawn a monster, and confirm it in the game code.
     - Checked in the game code 2026-12-06: `CombatSquad.OnMemberDestroyedServer` only takes the member off the list. The "fight won" check runs only when a member *dies*. So if the original were removed while it was the last member, the boss fight would never end. That's why step 4 comes first.
     - If no copies were made, or they can't be added to the boss group, keep the original and skip the removal.
     - Don't use `TrueKill` or a suicide: both fire the global death event.

  His old code called `TrueKill` and then `GameObject.Destroy` on the body in the same frame. That's suspect 2 for his "very broken": the body's own death handling gets cut short.
- **Copies:** with counter `c`, the cuts are:

  | Stat | Multiplier |
  |---|---|
  | max health, damage | ×0.25^c |
  | attack speed, move speed | ×0.5^c |
  | model scale | ×0.5^c |

  - Apply them after the game's stat update, so the game can't overwrite them. His code edited base stats directly, which is suspect 1.
  - Starting health is the original's health fraction × the new max.
- **Live hunt:** turn on `DebugLog` for one line per split (victim, counter, copies made). The first live round's job is to find any remaining "very broken" behaviour.
- **Work:** medium, plus the hunt.

## 5. Item Drone (A)

**Base:** clone the vanilla Equipment Drone's body, master and broken interactable with R2API Prefab. Put his `mdlItemDrone` model in, with the missing-script components stripped. His icon is the body icon.

**Broken drone (the interactable):**
- Interacting opens a scrapper-style picker (`PickupPickerController`) listing the interactor's permanent items that are allowed:
  - not lunar or void tiers
  - not scrap, consumables or summon items (Mimic's exclude rules plus his old drone blacklist)
- Picking one:
  1. takes `min(owned, 5)` for white, `min(owned, 3)` for green, or 1 for anything else, as permanent stacks
  2. summons the drone for the interactor
  3. flies the items to it with the vanilla item-taken orb
  4. removes the interactable

**Living drone:**
- **Sharing:** a subclass of the game's `ItemShareController` on the body, overriding `UpdateShare` to filter targets.
  - `ShareRange` 60 m (my call; his was 1000 m). `ShareCheckFrequency` 1 s.
  - Targets: players only by default. `ShareWithMinions = false` adds players' minions when turned on.
  - The override writes its own loop. The vanilla `UpdateShare` removes from `_shareObjects` while looping forward over it, which can skip entries and leave stale copies.
- **Tethers:** reuse the tether set-up from a vanilla prefab that has `ItemShareController`, if one can be found. If not, no tethers in v1.
- **Clean-up:** remove every shared copy when the drone dies, leaves the stage, or the run ends.
- **Follows** its owner between stages like other drones.
- **On death:** its stored items go back into the inventory of the player who fed them, as permanent stacks (`ReturnItemsOnDeath = true`). (My call, after the reviewer's check: his pack runs ShareSuite, which gives every pickup to every player, so dropping them as pickups would copy them to the whole team.) If that player is gone, they drop as pickups instead, never as Command droplets.

**Spawning:** an interactable spawn card in the Drones category with weight 2 (Equipment Drone is 2, normal drones 7). Its director cost matches the vanilla Equipment Drone's.

**Alloyed Collective drone features to check before building:** `DroneScrapperController`, `DroneCombinerController`, `DroneUpgradeUtils`.
- Scrapping or combining an Item Drone must not copy its stored items or throw.
- If it can't be made safe, keep Item Drones out of the scrapper and combiner.

**Also check:** Tinkers' RC Controller and Nautilus Protocol drone lists, and any drone mods in his pack.

**Work:** two or three sessions.

## Order

1. Foundation, slot hook and artifact
2. Mimic
3. Rucksack
4. Gup Ray
5. Item Drone

Each step:
- is its own PR, merged on his yes
- installs on `Revived Test` at game close
- gets a solo live round before the next starts

Batches go to Default plus a friends' zip on his word, with the multiplayer round at that point.

## Left to the builder

- Exact Addressables paths for vanilla prefabs and spawn cards.
- Stat cuts through R2API RecalculateStats or a hook after `CharacterBody.RecalculateStats`, as long as they apply after the game's own stat update.
- How to keep inventory change events to a minimum during a Mimic reshuffle.
- Class layout and project structure.
- The full DLC3 summon-item list for the exclude defaults.

## Decided with him (2026-12-06)

- **Items:** all five, A versions.
- **Extra slots:** our own hidden counter item, not real Couplers. His Coupler ban stays.
- **Testing:** each step solo on a `Revived Test` copy of Default. Friends get one zip per batch when he's happy with it, and the multiplayer round happens then. Default stays friend-ready in between.
- **Gup Ray original:** removed quietly, with no death event, so Artifact of Sacrifice can't be farmed off splits.
- **Name:** Tinkers Revived, repo `TinkersRevived`.

## My calls (check these while reading)

- The artifact works for players only.
- Gup Ray's `SplitLimit` is 20, matching his MonsterLimit.
- Item Drone range is 60 m (his was 1000 m), players only by default.
- A dead Item Drone gives its items back to the player who fed it.
- Everything is registered on every PC; each item is off until turned on in the config.
- Placeholder art if one of his assets is missing from the bundle.
- No add-ons in v1: no tethers unless a vanilla prefab has them, and minion sharing stays off by default.
- The test profile is named `Revived Test`.
