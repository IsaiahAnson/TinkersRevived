# Tinkers Revived step 3: Scavenger's Rucksack Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Bring back Scavenger's Rucksack as `TKREVRucksack`, with three behaviours:
- each stack adds one equipment set
- a Scavenger's backpack drop sometimes becomes a Rucksack
- when the active equipment runs dry, the holder switches to the next set that has a charge

**Architecture:** Two new files and one changed file.
- `RucksackRules`: pure, with no Unity or RoR2 types. It holds the backpack name, the drop roll, the set count, the Rummage decisions, the next-set search and the text.
- `RucksackItem`: everything else.
  - It registers the item and steps aside if TinkersSatchel's own Rucksack returns.
  - It keeps the item out of drops when switched off.
  - It hooks `ChestBehavior.RollItem` for the backpack drop.
  - It queues each equipment use and checks it on the next physics tick (the Rummage).
- `ExtraSlots.Count`, the shared slot hook from step 1, also adds the Rucksack's count.

The Rummage never switches sets inside the use event. The game still runs the transform, the cooldown override and Bottled Chaos after that event, and Bottled Chaos reads the active equipment.

**Tech Stack:**
- C# 9: a netstandard2.1 plugin, and net472 for the harness
- BepInEx 5
- R2API (Items, Language, ContentManagement)
- `MonoMod.RuntimeDetour.Hook` for the one method hook
- Mono.Cecil checks in `tests/revivetest`

**Spec:** `docs/superpowers/specs/2026-12-06-tinkers-revived-design.md`. Read section "3. Scavenger's Rucksack (A)", "Shared foundation" and "Shared piece: extra equipment slots". The issue is #3.

## Global Constraints

- None of TinkersSatchel's files ship or change. No code is copied from his 5.2.5 source; reading it for behaviour and numbers is fine.
- "Always register everything on every PC, whatever the switches say." The Rucksack's switch is `Enabled = false` by default and is read on the host: "an item that's off never drops and is never granted".
- Internal name `TKREVRucksack`. The display name stays his: "Scavenger's Rucksack".
- Item: "yellow (Boss tier), tags Utility, EquipmentRelated and WorldUnique, so it stays out of normal drop pools."
- Drop: "a Scavenger's backpack drop is replaced with the Rucksack at `DropChance` (5%)", on the host.
- Slots: "each stack is +1 equipment set, counted in the shared slot hook."
- Rummage (host, holder has 1 or more): the spec's three rules, verbatim:
  - "if the active equipment now has 0 charges or is gone, switch the active set in the same slot to the next set that holds equipment with at least 1 charge, searching forward and wrapping, using `inventory.SetActiveEquipmentSet(byte)`"
  - "if none is charged, stay put"
  - "doing this one fixed update later is fine if that avoids fighting the game's own post-use code"
- "With the artifact on: used-up equipment empties the slot, then the Rummage moves on. Same code path."
- Text:
  - Tokens use the `TKREV_` prefix, are English, and go through R2API Language.
- Config:
  - `Mentalize.TinkersRevived.cfg`, section `[Scavengers Rucksack]` (no apostrophe: BepInEx refuses one in a section name).
- Logging:
  - One line per item at load, and one line per hook saying applied or "not applied".
  - Per-event lines only behind `DebugLog`. Nothing per frame.
- "Every PC needs the same version, because this adds content. The host runs all gameplay logic."
- Install:
  - Only with the game closed, through `tools\install_on_close.ps1`.
  - Only on the `Revived Test` profile, never Default.
- Follow the existing patterns:
  - `AccessTools.FieldRefAccess<ItemDef, ItemTier>("deprecatedTier")` for the tier, as in `src/ExtraSlots.cs`
  - `AccessTools.FieldRefAccess<EquipmentSlot, EquipmentSlot.FireEquipmentResult>("fireEquipmentResult")`, as in `src/Reconfiguration.cs`
  - every game-event handler catches its own errors and logs once
  - `src/MimicItem.cs` is the model for register, step aside and off-means-out-of-drops
- Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Tests:
  - `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1` builds everything and runs every mode.
  - After a build, one mode runs alone with `tests\revivetest\bin\Release\net472\revivetest.exe <mode>`.

## Review Focus

1. **Switching inside the use event.** The game runs the transform, the cooldown override, Energized and Bottled Chaos after `onServerEquipmentActivatedDetailed`, and Bottled Chaos reads `inventory.currentEquipmentIndex`. A switch inside the event would hand those steps the wrong equipment.
   - Task 1: `IsDue(t, t)` is false.
   - Task 5: `OnEquipmentUsed` in the built DLL never calls `SetActiveEquipmentSet` or `TrySetActiveEquipmentLocation`.
   - Task 5: a game-fact check pins the invoke's place in `OnEquipmentExecuted`.
2. **MUL-T, or a manual set switch, between the use and the next tick.** Act only if the used location is still the active one, and never move the active slot.
   - Task 1: `NeedsRummage(stillActive: false, …)` is false.
   - Task 5: `ProcessPending` calls `SetActiveEquipmentSet`, which keeps the active slot, and never calls `TrySetActiveEquipmentLocation`.
3. **Fuel Cells and other multi-charge equipment, and no charged set at all.** Don't switch while a charge is left. With no charged set, stay put.
   - Task 1: `NeedsRummage(charges: 1)` is false.
   - Task 1: `NextChargedSet` returns -1 when only the current set, or no set, is ready.
4. **Gesture of the Drowned, or a player mashing the key: two uses queued for one inventory in the same tick.** They must cause at most one switch. After the first switch, the second entry's location is no longer active.
   - Task 1: `NeedsRummage(stillActive: false)` is false.
   - Task 5: `ProcessPending` re-reads `activeEquipmentLocation` for each entry.
5. **Multiplayer clients, and `Enabled = false`.** Nothing runs on a client. When off:
   - backpacks never drop a Rucksack
   - held Rucksacks add no sets
   - held Rucksacks never rummage

   Tests:
   - Task 1: `ShouldReplaceDrop(on: false)`, `ExtraSets(rucksackOn: false)` and `NeedsRummage(on: false)`.
   - Tasks 4 and 5: `NetworkServer::get_active` is read in `OnRollItem`, `OnEquipmentUsed` and `ProcessPending`.

## My calls (for him to check while reading)

- **Which backpacks count.** Only the normal Scavenger's backpack (`ScavBackpack(Clone)`), the name his code matched. The Twisted Scavenger's lunar backpack (`ScavLunarBackpack(Clone)`) never drops a Rucksack.
- **The drop.**
  - It's a plain permanent pickup, `new UniquePickup(PickupCatalog.FindPickupIndex(Def.itemIndex))`. A temp or rental flag on the rolled drop is not carried over.
  - The roll uses `Run.instance.treasureRng`, and only for a backpack drop while the Rucksack is on. Other chests never use up a roll.
- **Switched off.** With `Enabled = false`, the Rucksack never drops, and Rucksacks already held (from the console, say) add no sets and never rummage. They're also removed from `run.availableItems`, as Mimic does.
- **Not a real use.** A use the game marks as not a real use (`dontActivateOnEquipmentUseEffects`, the Totem of Sacrifice's first press) is not queued. The artifact skips the same case.
- **Who rummages.** Any holder, including Equipment Drones or enemies that somehow hold one.
- **Losing a Rucksack.** It works the same as losing a Functional Coupler. The game's own path handles equipment left in a set that's gone (`onEquipmentLost`).
- **Installer `-Set`.** `-Set "<Section>:<Key>=<Value>"` is added so round 3 can use `DropChance = 1` for a quick drop check. Round 3 can also cover #14's still-open Mimic-off run with `-Set "Mostly-Tame Mimic:Enabled=false"`, if he says so.
- **Not covered: Artifact of Command.** A Rucksack drop becomes a boss-tier choice, which may not offer the Rucksack, because WorldUnique keeps it out of the boss drop list. Left as is. Round 3 doesn't use Command.

---

### Task 1: Rucksack rules (pure)

**Files:**
- Create:
  - `src/RucksackRules.cs`
  - `tests/revivetest/RucksackTests.cs` (`public static partial class Program`, method `RucksackMode()`)
- Modify:
  - `tests/revivetest/Program.cs`: add `"rucksack"` to `Modes` and `case "rucksack": RucksackMode(); break;`

**Interfaces:**
- Produces `public static class RucksackRules` in namespace `TinkersRevived`, with:
  - `const string BackpackObjectName = "ScavBackpack(Clone)"`
  - `bool IsScavBackpack(string objectName)`
  - `bool ShouldReplaceDrop(bool on, bool isBackpack, float roll, float chance)`
  - `int ExtraSets(int counters, int rucksacks, bool rucksackOn)`
  - `bool ShouldQueue(bool on, int rucksacks, bool notARealUse)`
  - `bool IsDue(float queuedAt, float now)`
  - `bool NeedsRummage(bool on, int rucksacks, bool stillActive, bool gone, int charges)`
  - `int NextChargedSet(int current, IReadOnlyList<bool> ready)`: returns -1 when none
  - `string Pickup`
  - `string Description`
  - `string DropLine`
  - `string RummageLine(string holder, int from, int to, int sets)`

- [ ] **Step 1: Write the failing pure checks in `RucksackMode()`**

```csharp
// Which object counts as a Scavenger's backpack
Check("IsScavBackpack: the normal backpack", RucksackRules.IsScavBackpack("ScavBackpack(Clone)"));
foreach (var name in new[] { "ScavLunarBackpack(Clone)", "ScavBackpack", "scavbackpack(clone)", "", null })
    Check("IsScavBackpack is false for " + (name ?? "null"), !RucksackRules.IsScavBackpack(name));
// The drop roll: roll is in [0,1), replaced when roll < chance
Check("ShouldReplaceDrop: under the chance", RucksackRules.ShouldReplaceDrop(true, true, 0.04f, 0.05f));
Check("ShouldReplaceDrop: at the chance is no", !RucksackRules.ShouldReplaceDrop(true, true, 0.05f, 0.05f));
Check("ShouldReplaceDrop: chance 1 always", RucksackRules.ShouldReplaceDrop(true, true, 0.999f, 1f));
Check("ShouldReplaceDrop: chance 0 never", !RucksackRules.ShouldReplaceDrop(true, true, 0f, 0f));
Check("ShouldReplaceDrop: never when off", !RucksackRules.ShouldReplaceDrop(false, true, 0f, 1f));
Check("ShouldReplaceDrop: never for another chest", !RucksackRules.ShouldReplaceDrop(true, false, 0f, 1f));
// Extra equipment sets: the artifact's counter plus the Rucksacks when on
Check("ExtraSets", RucksackRules.ExtraSets(2, 3, true) == 5 && RucksackRules.ExtraSets(2, 3, false) == 2
    && RucksackRules.ExtraSets(0, 1, true) == 1 && RucksackRules.ExtraSets(0, -1, true) == 0 && RucksackRules.ExtraSets(-1, 0, true) == 0);
// Queue a use, then check it on a later tick
Check("ShouldQueue: on, holds one, a real use", RucksackRules.ShouldQueue(true, 1, false));
Check("ShouldQueue is false when off, with none held, or for a use that isn't real",
    !RucksackRules.ShouldQueue(false, 1, false) && !RucksackRules.ShouldQueue(true, 0, false) && !RucksackRules.ShouldQueue(true, 1, true));
Check("IsDue: only on a later tick", !RucksackRules.IsDue(10f, 10f) && RucksackRules.IsDue(10f, 10.02f) && !RucksackRules.IsDue(10f, 9.98f));
// Whether to rummage
Check("NeedsRummage: no charges left", RucksackRules.NeedsRummage(true, 1, true, false, 0));
Check("NeedsRummage: equipment gone (the artifact emptied it)", RucksackRules.NeedsRummage(true, 1, true, true, 0));
foreach (var (why, ok) in new[] {
    ("off", RucksackRules.NeedsRummage(false, 1, true, false, 0)),
    ("no Rucksack held", RucksackRules.NeedsRummage(true, 0, true, false, 0)),
    ("the used set is no longer active", RucksackRules.NeedsRummage(true, 1, false, false, 0)),
    ("a charge is left (Fuel Cell)", RucksackRules.NeedsRummage(true, 1, true, false, 1)) })
    Check("NeedsRummage is false when " + why, !ok);
// The next charged set: forward from current, wrapping, never current itself
Check("NextChargedSet: forward", RucksackRules.NextChargedSet(0, new[] { false, true, true }) == 1);
Check("NextChargedSet: wraps", RucksackRules.NextChargedSet(1, new[] { true, false, false }) == 0);
Check("NextChargedSet: skips uncharged, wrapping", RucksackRules.NextChargedSet(2, new[] { false, true, false }) == 1);
Check("NextChargedSet: only the current set is ready", RucksackRules.NextChargedSet(0, new[] { true, false, false }) == -1);
Check("NextChargedSet: one set, or none", RucksackRules.NextChargedSet(0, new[] { false }) == -1 && RucksackRules.NextChargedSet(0, new bool[0]) == -1);
Check("NextChargedSet: a current past the end searches every set", RucksackRules.NextChargedSet(5, new[] { false, true, false }) == 1);
// Text
Check("Description names the extra set per stack", RucksackRules.Description.Contains("+1") && RucksackRules.Description.Contains("per stack"));
Check("DropLine", RucksackRules.DropLine == "Rucksack: a Scavenger backpack drop became a Scavenger's Rucksack");
Check("RummageLine counts sets from 1", RucksackRules.RummageLine("CommandoMaster(Clone)", 0, 2, 3) == "Rucksack: CommandoMaster(Clone) switched from set 1 to set 3 of 3");
```

- [ ] **Step 2: Run it and watch it fail**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: a build error naming `RucksackRules`.

- [ ] **Step 3: Implement `src/RucksackRules.cs`**

The signatures are in Interfaces. Values the tests don't fully pin:
- `IsScavBackpack`: ordinal, case-sensitive equality with `BackpackObjectName`. Null is false.
- `ExtraSets`: `Math.Max(0, counters) + (rucksackOn ? Math.Max(0, rucksacks) : 0)`.
- `NextChargedSet`:
  - With `n = ready.Count`, try `(current + k) % n` for `k = 1 … n-1` and return the first ready index.
  - If `current` is outside `0 … n-1`, try every index from 0 instead.
- `Pickup` is `"Hold an extra equipment. When yours runs dry, switch to a charged one."`
- `Description` is `"Gain <style=cIsUtility>+1</style> <style=cStack>(+1 per stack)</style> equipment set; switch sets with interact + equipment. When your active equipment runs out of charges, you <style=cIsUtility>switch to the next set with a charged equipment</style>."`

- [ ] **Step 4: Run the suite and watch it pass**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: every mode reports 0 fail. `rucksack` lists every Step 1 check as PASS.

- [ ] **Step 5: Commit**

```bash
git add src/RucksackRules.cs tests/revivetest/RucksackTests.cs tests/revivetest/Program.cs
git commit -m "Rucksack rules: backpack drop, extra sets, rummage decisions and text (Refs #3)"
```

### Task 2: Rucksack settings

**Files:**
- Modify:
  - `src/Settings.cs`
  - `tests/revivetest/Program.cs`: extend `SettingsFile()`

**Interfaces:**
- Produces these `Settings` properties:
  - `bool RucksackEnabled`
  - `float RucksackDropChance`

- [ ] **Step 1: Write the failing checks in `SettingsFile()`**

On the existing fresh temp file, check that section `[Scavengers Rucksack]` is written, with these defaults read back:

| Key | Default | Range |
|---|---|---|
| `Enabled` | false | |
| `DropChance` | 0.05 | 0–1 |

Then add `[Scavengers Rucksack]` with `DropChance = 2` to the existing out-of-range file. It must read back as 1. The existing General, Artifact and Mimic checks must still pass.

- [ ] **Step 2: Run it and watch it fail**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: a build error naming the missing `Settings.Rucksack…` members.

- [ ] **Step 3: Add the section to `Settings.Bind`**

Use the keys, defaults and ranges from the table. Descriptions:
- `Enabled`: "Off: Scavenger's Rucksack never drops, and Rucksacks already held give no equipment sets and don't switch sets. Host setting."
- `DropChance`: "Chance that each item a Scavenger's backpack drops becomes a Scavenger's Rucksack. 0.05 = 5%. Host setting."

- [ ] **Step 4: Run the suite and watch it pass**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: 0 fail, and `settings` shows the new checks as PASS.

- [ ] **Step 5: Commit**

```bash
git add src/Settings.cs tests/revivetest/Program.cs
git commit -m "Rucksack settings: switch and backpack drop chance (Refs #3)"
```

### Task 3: Register the item, step aside, out of drops when off, and the extra sets

**Files:**
- Create: `src/RucksackItem.cs`
- Modify:
  - `src/StepAside.cs`: add `OriginalRucksackName`
  - `src/ExtraSlots.cs`: `Count` adds the Rucksack through `RucksackRules.ExtraSets`
  - `src/TinkersRevivedPlugin.cs`: call `RucksackItem.Register()` and `RucksackItem.Hook()` after the Mimic
- Test: `tests/revivetest/RucksackTests.cs`

**Interfaces:**
- Consumes:
  - `Settings.RucksackEnabled` (Task 2)
  - `RucksackRules.ExtraSets`, `Pickup` and `Description` (Task 1)
- Produces:
  - `public static class RucksackItem` with:
    - `const string NameToken = "TKREV_RUCKSACK_NAME"`, `PickupToken = "TKREV_RUCKSACK_PICKUP"`, `DescToken = "TKREV_RUCKSACK_DESC"`
    - `ItemDef Def { get; }`
    - `bool IsOn { get; }`: true when `Cfg.RucksackEnabled`, not stepped aside, and `Def.itemIndex != ItemIndex.None`
    - `void Register()`
    - `void Hook()`
  - `StepAside.OriginalRucksackName = "TKSATExtraEquipment"`

- [ ] **Step 1: Write the failing checks**

In `RucksackMode()`:
- `StepAside.OriginalRucksackName == "TKSATExtraEquipment"`.
- RoR2.dll:
  - `RoR2.ItemTag` has `Utility`, `EquipmentRelated` and `WorldUnique`.
  - `Run.BuildDropTable` loads the value of `ItemTag.WorldUnique` and then calls `ItemDef::DoesNotContainTag`. This pins "stays out of normal drop pools".
  - `Inventory.MyFixedUpdate` calls `RefreshInventoryStateServer`, and `RefreshInventoryStateServer` calls `RecalculateEquipmentSetsServer`. So a picked-up Rucksack changes the set count within a tick, with no refresh call of ours.

The built plugin, read with Cecil (`AllMethods` and `CodeOf` from `MimicTests.cs`):
- `TinkersRevived.RucksackItem` exists.
- Its `OnCatalogReady` and `OnRuleBook` each have an exception handler.
- `OnRuleBook` calls `ItemMask::Remove`.
- `ExtraSlots.Count` calls `RucksackRules::ExtraSets` and `RucksackItem::get_IsOn`.

- [ ] **Step 2: Run it and watch it fail**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: a build error for `StepAside.OriginalRucksackName`. The game-fact checks may already pass; that's fine.

- [ ] **Step 3: Implement**

- `RucksackItem.Register`:
  1. Create the `ItemDef`:
     - name `TKREVRucksack`, with the three tokens
     - `canRemove = true`
     - tags `{ Utility, EquipmentRelated, WorldUnique }`
     - tier `Boss`, set through `deprecatedTier`
     - `pickupIconSprite = Art.Sprite(AssetPaths.RucksackIcon)`, `pickupModelPrefab = Art.Prefab(AssetPaths.RucksackPrefab)`
  2. Add the language strings: "Scavenger's Rucksack", `RucksackRules.Pickup` and `RucksackRules.Description`.
  3. Call `ItemAPI.Add(new CustomItem(def, new ItemDisplayRuleDict(null)))`.
  4. Log `Scavenger's Rucksack: registered (Enabled = <true|false> in this PC's config; the host's setting decides)`.
- `RucksackItem.Hook`, following `MimicItem.Hook`:
  - `ItemCatalog.availability.CallWhenAvailable(OnCatalogReady)`: if `ItemCatalog.FindItemIndex(StepAside.OriginalRucksackName) != ItemIndex.None`, step aside and log once: "Scavenger's Rucksack: TinkersSatchel's own version is back; ours stays off".
  - `Run.onServerRunSetRuleBookGlobal += OnRuleBook`: when `!IsOn`, call `run.availableItems.Remove(Def.itemIndex)`.
- `ExtraSlots.Count`:
  - Keep the existing null checks.
  - Return `RucksackRules.ExtraSets(counter, rucksacks, RucksackItem.IsOn)`.
  - `rucksacks` is `GetItemCountTotal` or `GetItemCountEffective` of `RucksackItem.Def`, matching `total`, and 0 when `RucksackItem.Def` is null or its index is `None`.
- Every handler catches its own errors and logs once.

- [ ] **Step 4: Run the suite and watch it pass**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: every mode reports 0 fail. The existing `slots` checks still pass.

- [ ] **Step 5: Commit**

```bash
git add src/RucksackItem.cs src/StepAside.cs src/ExtraSlots.cs src/TinkersRevivedPlugin.cs tests/revivetest/RucksackTests.cs
git commit -m "Register Scavenger's Rucksack: +1 equipment set per stack, out of drops when off, steps aside (Refs #3)"
```

### Task 4: The backpack drop

**Files:**
- Modify: `src/RucksackItem.cs`
- Test: `tests/revivetest/RucksackTests.cs`

**Interfaces:**
- Consumes:
  - `RucksackItem.Def`, `IsOn` (Task 3)
  - `Settings.RucksackDropChance`, `DebugLog` (Task 2)
  - `RucksackRules.IsScavBackpack`, `ShouldReplaceDrop`, `DropLine` (Task 1)
- Produces, inside `RucksackItem`:
  - private `static void OnRollItem(Action<ChestBehavior> orig, ChestBehavior self)`
  - a private static `rollItemHook` field (`MonoMod.RuntimeDetour.Hook`) that keeps the detour alive

- [ ] **Step 1: Write the failing checks**

RoR2.dll:
- `ChestBehavior` has:
  - a public instance `RollItem()` with no parameters, and a public `ItemDrop()`
  - a `currentPickup` property of type `RoR2.UniquePickup` with a public getter and a non-public setter
- `EntityStates.ScavBackpack.Opening.FixedUpdate` calls `NetworkServer::get_active`, then `ChestBehavior::RollItem`, then `ChestBehavior::ItemDrop`, in that order. That's the drop his hook relied on.
- `RoR2.UniquePickup` has a public constructor that takes one `RoR2.PickupIndex`.
- `PickupCatalog` has a static `FindPickupIndex(ItemIndex)`.
- `Run` has a public instance field `treasureRng`.

The built plugin:
- `RucksackItem.OnRollItem` exists and has an exception handler.
- It calls `NetworkServer::get_active`, `PickupCatalog::FindPickupIndex` and the `UniquePickup` constructor.
- `RucksackItem.Hook` holds the strings `"RollItem"` and `"currentPickup"` (`HasString`), since both are looked up by name.

- [ ] **Step 2: Run it and watch it fail**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: FAIL for "RucksackItem.OnRollItem exists" and the checks that need it.

- [ ] **Step 3: Implement**

- In `Hook`:
  - Look `RollItem` up by name with `AccessTools.Method(typeof(ChestBehavior), "RollItem")`, so the `[Obsolete]` mark raises no warning.
  - Get the setter: `AccessTools.MethodDelegate<Action<ChestBehavior, UniquePickup>>(AccessTools.PropertySetter(typeof(ChestBehavior), "currentPickup"))`.
  - Then `new Hook(rollItem, OnRollItem)`.
  - Log "Scavenger's Rucksack: backpack drop applied". If any step throws or finds nothing, log "Scavenger's Rucksack: backpack drop not applied (<type>: <message>)" and carry on.
- `OnRollItem`:
  1. Call `orig(self)` first, outside the try.
  2. Then, inside a try:
     - Return unless `NetworkServer.active`, `IsOn` and `RucksackRules.IsScavBackpack(self.gameObject.name)`.
     - Roll `Run.instance.treasureRng.nextNormalizedFloat` only after that check, so other chests never use up a roll.
     - If `ShouldReplaceDrop(true, true, roll, Cfg.RucksackDropChance)`, set the pickup to `new UniquePickup(PickupCatalog.FindPickupIndex(Def.itemIndex))` through the setter.
     - When `DebugLog` is on, log `DropLine`.
  3. Errors log once: "Rucksack: backpack drop failed; shown once: …". The rolled drop stays as it was.

- [ ] **Step 4: Run the suite and watch it pass**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: every mode reports 0 fail.

- [ ] **Step 5: Commit**

```bash
git add src/RucksackItem.cs tests/revivetest/RucksackTests.cs
git commit -m "Rucksack: Scavenger backpack drops can become a Rucksack on the host (Refs #3)"
```

### Task 5: The Rummage

**Files:**
- Modify: `src/RucksackItem.cs`
- Test: `tests/revivetest/RucksackTests.cs`

**Interfaces:**
- Consumes:
  - `RucksackItem.Def`, `IsOn` (Task 3)
  - `Settings.DebugLog` (Task 2)
  - `RucksackRules.ShouldQueue`, `IsDue`, `NeedsRummage`, `NextChargedSet`, `RummageLine` (Task 1)
- Produces, inside `RucksackItem`:
  - private `static void OnEquipmentUsed(EquipmentSlot slot, EquipmentIndex index, in EquipmentLocation location)`, on `EquipmentSlot.onServerEquipmentActivatedDetailed`
  - private `static void ProcessPending()`, on `RoR2Application.onFixedUpdate`
  - a private `struct Pending { Inventory inventory; EquipmentLocation location; float queuedAt; }`, kept in a static list

- [ ] **Step 1: Write the failing checks**

RoR2.dll:
- `EquipmentSlot.OnEquipmentExecuted(in EquipmentLocation, EquipmentIndex)` calls these in order:
  1. `Inventory::DeductEquipmentCharges`
  2. the `onServerEquipmentActivatedDetailed` invoke
  3. a load of `DLC1Content/Items::RandomEquipmentTrigger` (Bottled Chaos)

  This is why the Rummage waits a tick.
- `RoR2Application` has `public static event Action onFixedUpdate`.
- `Run` has `public static event Action<Run> onRunDestroyGlobal`.
- `Inventory` has:
  - a public `SetActiveEquipmentSet(byte)`, whose body reads `get_activeEquipmentLocation` before it calls `TrySetActiveEquipmentLocation`, so it keeps the active slot
  - a property `activeEquipmentLocation` of type `RoR2.EquipmentLocation`
  - a byte property `accessibleEquipmentSetCount`
  - `GetEquipment(in EquipmentLocation)`, which returns `RoR2.EquipmentState`
- `RoR2.EquipmentLocation` has `slot` and `set` fields of the same integer type, and an `op_Equality`.
- `RoR2.EquipmentState` has fields `equipmentIndex` (`RoR2.EquipmentIndex`) and `charges` (`System.Byte`).

The built plugin:
- `OnEquipmentUsed`:
  - has an exception handler and calls `NetworkServer::get_active`
  - calls neither `SetActiveEquipmentSet` nor `TrySetActiveEquipmentLocation` (Review Focus 1)
- `ProcessPending`:
  - has an exception handler and calls `NetworkServer::get_active`
  - calls `RucksackRules::IsDue`, `NeedsRummage` and `NextChargedSet`, plus `Inventory::SetActiveEquipmentSet` and `Inventory::get_activeEquipmentLocation`
  - never calls `TrySetActiveEquipmentLocation` (Review Focus 2)
- No method of `RucksackItem`, nested types included, calls any `GiveItem*` or `RemoveItem*`.

- [ ] **Step 2: Run it and watch it fail**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: FAIL for "RucksackItem.OnEquipmentUsed exists", "RucksackItem.ProcessPending exists" and the checks that need them.

- [ ] **Step 3: Implement**

- In `Hook`:
  - Get `fireEquipmentResult` the way `Reconfiguration.Hook` does.
  - If that throws, log "Scavenger's Rucksack: rummage not applied (<type>: <message>)" and skip the two subscriptions below.
  - Otherwise subscribe `OnEquipmentUsed` and `ProcessPending`, and log "Scavenger's Rucksack: rummage applied".
- `OnEquipmentUsed` (runs inside the game's use, so nothing escapes):
  1. Return unless `NetworkServer.active`, `IsOn` and `slot != null`.
  2. Get the inventory with `slot.characterBody?.inventory`, and return if it's null.
  3. If `ShouldQueue(true, inventory.GetItemCountEffective(Def), fireEquipmentResult(slot).dontActivateOnEquipmentUseEffects)`, add `new Pending(inventory, location, Time.fixedTime)`.
- `ProcessPending`:
  1. Return unless `NetworkServer.active` and the list has entries.
  2. Handle each entry with `IsDue(entry.queuedAt, Time.fixedTime)`, in queue order, and drop it from the list. Entries not yet due stay. Entries whose inventory has been destroyed are dropped.
  3. For each due entry, read:
     - `state = inv.GetEquipment(in entry.location)`
     - `stillActive = inv.activeEquipmentLocation == entry.location`
     - `NeedsRummage(IsOn, inv.GetItemCountEffective(Def), stillActive, state.equipmentIndex == EquipmentIndex.None, state.charges)`
  4. If it needs a rummage:
     - Build `ready` for sets `0 … inv.accessibleEquipmentSetCount - 1` in `entry.location.slot`. A set is ready when its equipment isn't `None` and has `charges >= 1`.
     - `next = NextChargedSet((int)entry.location.set, ready)`.
     - If `next >= 0`, call `inv.SetActiveEquipmentSet((byte)next)`. When `DebugLog` is on, log `RummageLine(inv.gameObject.name, (int)entry.location.set, next, ready.Count)`.
  5. Errors log once ("Rucksack: rummage failed; shown once: …") and clear the list.
- Clear the list on `Run.onRunDestroyGlobal`.

- [ ] **Step 4: Run the suite and watch it pass**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: every mode reports 0 fail.

- [ ] **Step 5: Commit**

```bash
git add src/RucksackItem.cs tests/revivetest/RucksackTests.cs
git commit -m "Rucksack rummage: switch to the next charged set one tick after a use (Refs #3)"
```

### Task 6: Version 0.3.0, docs and installer `-Set`

**Files:**
- Modify:
  - `tests/revivetest/Program.cs`: `Meta()` expects 0.3.0 in `[BepInPlugin]` and the manifest
  - set these to 0.3.0:
    - `TinkersRevived.csproj` (`<Version>`)
    - `src/TinkersRevivedPlugin.cs` (`Version`)
    - `manifest.json` (`version_number`, and a description that names all three pieces of content)
  - `CHANGELOG.md`: a `## 0.3.0` section
  - `README.md`: a Scavenger's Rucksack section, its settings, and its log lines
  - `tools/install_on_close.ps1`: a `-Set` parameter

- [ ] **Step 1: Change the two `0.2.0` expectations in `Meta()` to `0.3.0`, and watch them fail**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: FAIL in `meta` for "BepInPlugin is (…, 0.3.0)" and "manifest version_number is 0.3.0".

- [ ] **Step 2: Bump to 0.3.0, write the docs, and watch `meta` pass**

- CHANGELOG: Scavenger's Rucksack is back, off by default. List its two settings.
- README:
  - what the Rucksack does: +1 set per stack, the backpack drop, the Rummage
  - that the host decides
  - both settings
  - these lines, word for word:
    - the load line
    - the step-aside line
    - both "applied" lines
    - both "not applied" lines
    - the DebugLog drop and rummage lines
- The manifest description stays under 250 characters and must not suggest the author's files are included.

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: every mode reports 0 fail.

- [ ] **Step 3: Add `-Set` to the installer**

- `-Set` takes `[string[]]` entries shaped `"<Section>:<Key>=<Value>"`. Each one sets `Key = Value` under `[Section]` in the profile's `Mentalize.TinkersRevived.cfg`.
- It adds the key or the section if missing, and changes nothing else.
- Generalize `Set-SectionEnabled` into `Set-SectionValue(cfg, section, key, value)`. `-Enable` becomes `Set-SectionValue … "Enabled" "true"`.
- An entry with no `:` or no `=` stops the script before any change, with `RESULT failed` and the bad entry named.
- `-DryRun` names every value it would set.
- It still refuses Default unless `-AllowDefault` is passed.

- [ ] **Step 4: Verify the installer without changing anything**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\install_on_close.ps1 -ProfileName "Revived Test" -DebugLog -Enable "Scavengers Rucksack" -Set "Scavengers Rucksack:DropChance=1" -DryRun`

Expected:
- `dist\install.log` gets a dry-run entry naming:
  - the DLL copy
  - `DebugLog = true`
  - `[Scavengers Rucksack] Enabled = true`
  - `[Scavengers Rucksack] DropChance = 1`
- The entry ends `RESULT ok`, and nothing in the profile changes.

Then run it once more with `-Set "Bad"` and `-DryRun`. Expected: `RESULT failed`, naming `Bad`.

If the script refuses to run inside the Claude package, start it through `Invoke-CimMethod Win32_Process Create`, as TESTING.md says.

- [ ] **Step 5: Commit**

```bash
git add tests/revivetest/Program.cs TinkersRevived.csproj src/TinkersRevivedPlugin.cs manifest.json CHANGELOG.md README.md tools/install_on_close.ps1
git commit -m "Tinkers Revived 0.3.0: Scavenger's Rucksack docs, version, installer -Set (Refs #3)"
```

## After the final review (each outward step as the repo standard says)

1. Push `step3-rucksack` and open a PR: "Tinkers Revived 0.3.0: Scavenger's Rucksack". The body has what and why, `Refs #3`, the check totals, and the calls above.
2. Label #3 `not-tested-yet`. Open a round 3 checklist issue covering:
   - the load line and both "applied" lines
   - `give_item TKREVRucksack 2`: three equipment sets, cycled with interact + equipment
   - with two charged equipment in different sets, using one switches to the other a tick later (DebugLog rummage line), and Bottled Chaos, if held, still fires the used one
   - a Fuel Cell equipment with a charge left doesn't switch
   - with no other charged set, nothing switches
   - with the artifact on, used-up equipment empties, then the Rucksack moves to a charged set
   - with `DropChance = 1`, a Scavenger's backpack drops Rucksacks (DebugLog drop line), and a Twisted Scavenger's doesn't
   - no errors naming TinkersRevived
   - a short run with `Enabled = false`: no Rucksack drops, and held ones add no sets

   Add the issue to Roadmap #6 under stage 3.
3. With the game closed, start the installer outside the Claude package with:
   - `-ProfileName "Revived Test" -DebugLog -Enable "Scavengers Rucksack" -Set "Scavengers Rucksack:DropChance=1"`
   - plus `"Mostly-Tame Mimic:Enabled=false"` as a second `-Set` entry only if he wants #14's Mimic-off run in the same round. Two entries need `-Command "& '<script>' -Set 'a','b'"`, because `-File` passes "a,b" as one entry.

   Check for `RESULT ok` in `dist\install.log`, and add the round 3 entry to TESTING.md. Put `DropChance` back to 0.05 the same way after the drop check.
4. The PR merges only on his yes, after round 3.
