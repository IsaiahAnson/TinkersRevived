# Tinkers Revived step 2: Mostly-Tame Mimic Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Bring back Mostly-Tame Mimic as `TKREVMimic`: each stack holds one channeled copy of a random item the holder owns, and the copies are reshuffled every 15 s on the host.

**Architecture:** Three new files.
- `MimicRules`: pure, with no Unity or RoR2 types. It holds the tier mapping, eligibility, the pick, the change list, the Exclude list and the text.
- `MimicItem`: registers the item, steps aside if TinkersSatchel's own Mimic returns, and keeps the item out of drops when switched off.
- `MimicCopier`: a component on any host inventory that holds Mimics.

The copier records what it gave and changes only that, through the game's channeled stacks, inside one `Inventory.InventoryChangedHandler` call per reshuffle.

**Tech Stack:** C# 9, netstandard2.1 plugin plus net472 for the harness, BepInEx 5, R2API (Items, Language, ContentManagement), Mono.Cecil checks in `tests/revivetest`.

**Spec:** `docs/superpowers/specs/2026-12-06-tinkers-revived-design.md`, section "2. Mostly-Tame Mimic (A)", plus "Shared foundation". Also read the comment on issue #2: keys go in the Exclude default, and the tier weights become settings.

## Global Constraints

- None of TinkersSatchel's files ship or change, and no code is copied from his 5.2.5 source (reading it for numbers is fine).
- "Always register everything on every PC, whatever the switches say." Mimic's switch is `Enabled = false` by default and is read on the host: "an item that's off never drops and is never granted".
- Internal name `TKREVMimic`. The display name stays his: "Mostly-Tame Mimic".
- Tokens use the `TKREV_` prefix, are English, and go through R2API Language. Numbers in descriptions come from the config.
- Config: `Mentalize.TinkersRevived.cfg`, one section per item: `[Mostly-Tame Mimic]`.
- Logging: one line per item at load. Per-event lines only behind `DebugLog`. Nothing per frame.
- "Every PC needs the same version, because this adds content. The host runs all gameplay logic."
- Item: "white (Tier1), tags Utility and CannotCopy".
- Install only with the game closed, through `tools\install_on_close.ps1`, and only on the `Revived Test` profile, never Default.
- Follow the existing patterns:
  - `AccessTools.FieldRefAccess<ItemDef, ItemTier>("deprecatedTier")` for the tier (see `src/ExtraSlots.cs`)
  - `Xoroshiro128Plus` seeded from `Run.instance.stageRng.nextUlong` (see `src/Reconfiguration.cs`)
  - every game-event handler catches its own errors and logs once
- Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Tests: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1` builds everything and runs every mode. One mode runs alone with `tests\revivetest\bin\Release\net472\revivetest.exe <mode>` after a build.

## Review Focus

1. **The copier's own changes fire `onInventoryChanged` again.** The handler must only set a flag: no reshuffle and no recursion inside the event. Tests: Task 1 `ShouldReshuffle(busy: true, …)` is false; Task 4 checks that `OnChanged` in the built DLL never calls `GiveItemChanneled` or `RemoveItemChanneled`.
2. **Another channeled source has already lowered an item we copied** (game item sharing, later the Item Drone). Removal must take at most what is there, never go negative, and never touch other sources' stacks. Test: Task 1 `SafeRemoveCount`.
3. **The last Mimic is scrapped, printed away or cleansed mid-run.** Every recorded copy goes and the component goes. Tests: Task 1 `Diff(given, [])` returns minus every recorded count, and `ShouldReshuffle` with 0 Mimics is false; Task 4 checks that `FixedUpdate` calls `TearDown`.
4. **A holder whose items are all excluded, scrap or zero-weight tiers.** Mimic gives nothing, with no error and no log spam. Test: Task 1 `Pick` returns an empty list.
5. **Multiplayer clients.** Nothing runs on a client. The host's `Enabled` decides drops even if a client's config differs. Tests: Task 3 checks that the drop removal hangs off `onServerRunSetRuleBookGlobal`, which the game invokes only under `NetworkServer.active`; Task 4 checks that `FixedUpdate` and the attach handler read `NetworkServer.active`.

## My calls (for him to check while reading)

- Void tiers are merged into their base tier before picking, as the spec says. (His 5.2.5 code gave void and base tiers separate weighted groups, which favored void items.)
- The copier sits on the inventory's object. For players and allies that is the master, as the spec says. It also covers the enemy team's shared inventory (Artifact of Evolution), so a Mimic there copies enemy items.
- `WeightOther` (his old "all other items" weight, default 0) is kept, so tiers like Food, Cursed, Page and Hex stay off unless he turns them on.
- The Exclude default adds these to the spec's list:
  - the keys from issue #2
  - the newer consumables: Sale Star, Unstable Transmitter and Dream Crucible, with their used-up versions
  - Newly Hatched Zoea and Vengeful Spirit, which hold summoned allies
  - the hand-in quest items: Prison Matrix shapes, Encrypted and Exposed Cerebellum, and Peace Flower
- An item marked used-up by the game (`ItemDef.isConsumed`) is never copied, even if it's missing from the list.
- When `Enabled = false`, Mimic never drops and any Mimics already held (from the console, say) do nothing.
- A reshuffle changes only the difference. A copy that is picked again stays, so the holder's stats are recalculated less often.
- The reshuffle runs on the next physics tick after a change, never inside the change event.

---

### Task 1: Mimic rules (pure)

**Files:**
- Create: `src/MimicRules.cs`
- Create: `tests/revivetest/MimicTests.cs` (`public static partial class Program`, method `MimicMode()`, helper class `SeededRandom`)
- Modify: `tests/revivetest/Program.cs`: add `"mimic"` to `Modes` and `case "mimic": MimicMode(); break;`

**Interfaces:**
- Produces, all in namespace `TinkersRevived`:
  - `public enum MimicTier { None, White, Green, Red, Boss, Lunar, Other }`
  - `public readonly struct MimicWeights`
    - constructor `(float white, float green, float red, float boss, float lunar, float other)`
    - `public float For(MimicTier tier)`: `None` gives 0
  - `public readonly struct MimicCandidate`
    - constructor `(int item, MimicTier tier)`
    - properties `int Item`, `MimicTier Tier`
  - `public interface IRandomSource`
    - `float NextFloat()`: a value in [0,1)
    - `int NextInt(int maxExclusive)`
  - `public static class MimicRules` with:
    - `MimicTier TierOf(int itemTier)`
    - `bool IsEligible(int permanentCount, bool hidden, int itemTier, bool ours, bool scrap, bool cannotCopy, bool consumed, bool excluded)`
    - `int KeepCount(int typesInTier, float spikiness)`
    - `List<int> Pick(IReadOnlyList<MimicCandidate> eligible, int stacks, MimicWeights weights, float spikiness, IRandomSource rng)`
    - `Dictionary<int,int> Diff(IReadOnlyDictionary<int,int> given, IReadOnlyList<int> picks)`
    - `int SafeRemoveCount(int recorded, int channeledNow)`
    - `bool ShouldReshuffle(bool busy, bool timerDue, int lastMimics, int mimics, bool copiedItemGone)`
    - `HashSet<string> ParseList(string list)`
    - `List<string> Unknown(IEnumerable<string> names, Func<string,bool> exists)`
    - `string[] DefaultExclude`
    - `string DefaultExcludeText`
    - `string Pickup`
    - `string Description(float scrambleSeconds)`
    - `string ReshuffleLine(string holder, int copies, int changes)`

- [ ] **Step 1: Write the failing pure checks in `MimicMode()`**

```csharp
// Tier map: ItemTier ints from RoR2 1.5.1; void tiers fold into their base tier.
Check("TierOf maps 0..9", new[] { 0,1,2,3,4,5,6,7,8,9 }.Select(MimicRules.TierOf).SequenceEqual(new[] {
    MimicTier.White, MimicTier.Green, MimicTier.Red, MimicTier.Lunar, MimicTier.Boss, MimicTier.None,
    MimicTier.White, MimicTier.Green, MimicTier.Red, MimicTier.Boss }));
Check("TierOf: Food, Cursed, Page, Hex and runtime tiers are Other", new[] { 10, 11, 12, 13, 1000 }.All(t => MimicRules.TierOf(t) == MimicTier.Other));
// Eligibility: owned permanently, visible, a real tier, not ours, not scrap, copyable, not used up, not excluded.
Check("IsEligible: a plain owned white", MimicRules.IsEligible(1, false, 0, false, false, false, false, false));
foreach (var (why, ok) in new[] {
    ("not owned permanently", MimicRules.IsEligible(0, false, 0, false, false, false, false, false)),
    ("hidden", MimicRules.IsEligible(1, true, 0, false, false, false, false, false)),
    ("NoTier", MimicRules.IsEligible(1, false, 5, false, false, false, false, false)),
    ("ours", MimicRules.IsEligible(1, false, 0, true, false, false, false, false)),
    ("scrap", MimicRules.IsEligible(1, false, 0, false, true, false, false, false)),
    ("CannotCopy", MimicRules.IsEligible(1, false, 0, false, false, true, false, false)),
    ("used up", MimicRules.IsEligible(1, false, 0, false, false, false, true, false)),
    ("excluded", MimicRules.IsEligible(1, false, 0, false, false, false, false, true)) })
    Check("IsEligible is false when " + why, !ok);
Check("KeepCount", MimicRules.KeepCount(10, 0.8f) == 2 && MimicRules.KeepCount(5, 0.8f) == 1 && MimicRules.KeepCount(1, 0.8f) == 1
    && MimicRules.KeepCount(3, 0f) == 3 && MimicRules.KeepCount(7, 1f) == 1);
// Pick
var w = new MimicWeights(0.8f, 0.2f, 0.1f, 0.05f, 0.05f, 0f);
Check("Pick: nothing eligible gives nothing", MimicRules.Pick(new MimicCandidate[0], 3, w, 0.8f, new SeededRandom(1)).Count == 0);
Check("Pick: only zero-weight tiers gives nothing", MimicRules.Pick(new[] { new MimicCandidate(7, MimicTier.Other) }, 3, w, 0.8f, new SeededRandom(1)).Count == 0);
Check("Pick: one candidate fills every stack", MimicRules.Pick(new[] { new MimicCandidate(7, MimicTier.White) }, 4, w, 0.8f, new SeededRandom(1)).SequenceEqual(new[] { 7, 7, 7, 7 }));
var mixed = Enumerable.Range(0, 10).Select(i => new MimicCandidate(i, MimicTier.White)).Concat(Enumerable.Range(10, 10).Select(i => new MimicCandidate(i, MimicTier.Green))).ToArray();
Check("Pick: white weight 0 never picks a white", MimicRules.Pick(mixed, 500, new MimicWeights(0f, 1f, 0f, 0f, 0f, 0f), 0f, new SeededRandom(2)).All(i => i >= 10));
Check("Pick: spikiness 0.8 keeps 2 of 10 white types", MimicRules.Pick(mixed.Take(10).ToArray(), 500, w, 0.8f, new SeededRandom(3)).Distinct().Count() == 2);
Check("Pick: returns one pick per stack", MimicRules.Pick(mixed, 6, w, 0.8f, new SeededRandom(4)).Count == 6);
// Diff, removal, reshuffle triggers
var given = new Dictionary<int, int> { [1] = 2, [2] = 1 };
var d = MimicRules.Diff(given, new[] { 1, 3 });
Check("Diff: {1:2,2:1} -> [1,3] is {1:-1, 2:-1, 3:+1}", d.Count == 3 && d[1] == -1 && d[2] == -1 && d[3] == 1);
Check("Diff: same picks change nothing", MimicRules.Diff(given, new[] { 1, 1, 2 }).Count == 0);
Check("Diff: no picks removes every recorded copy", MimicRules.Diff(given, new int[0]).OrderBy(k => k.Key).Select(k => k.Value).SequenceEqual(new[] { -2, -1 }));
Check("SafeRemoveCount", MimicRules.SafeRemoveCount(3, 1) == 1 && MimicRules.SafeRemoveCount(1, 3) == 1 && MimicRules.SafeRemoveCount(2, 0) == 0 && MimicRules.SafeRemoveCount(-1, 2) == 0);
Check("ShouldReshuffle: never while busy", !MimicRules.ShouldReshuffle(true, true, 1, 2, true));
Check("ShouldReshuffle: never with 0 Mimics", !MimicRules.ShouldReshuffle(false, true, 1, 0, true));
Check("ShouldReshuffle: timer, count change, copied item gone",
    MimicRules.ShouldReshuffle(false, true, 1, 1, false) && MimicRules.ShouldReshuffle(false, false, 1, 2, false)
    && MimicRules.ShouldReshuffle(false, false, 1, 1, true) && !MimicRules.ShouldReshuffle(false, false, 1, 1, false));
// Exclude list and text
var parsed = MimicRules.ParseList(" ExtraLife, ,beetlegland,,TreasureCache ");
Check("ParseList trims, drops empties, ignores case", parsed.Count == 3 && parsed.Contains("BeetleGland") && parsed.Contains("extralife"));
Check("Unknown lists names no item uses, sorted", MimicRules.Unknown(new[] { "Zed", "ExtraLife", "Abc" }, n => n == "ExtraLife").SequenceEqual(new[] { "Abc", "Zed" }));
foreach (var name in new[] { "ExtraLife", "ExtraLifeConsumed", "ExtraLifeVoid", "ExtraLifeVoidConsumed", "FragileDamageBonus", "FragileDamageBonusConsumed",
    "HealingPotion", "HealingPotionConsumed", "RegeneratingScrap", "RegeneratingScrapConsumed", "BeetleGland", "RoboBallBuddy", "MinorConstructOnKill",
    "TitanGoldDuringTP", "DroneWeapons", "DronesDropDynamite", "TreasureCache", "TreasureCacheVoid" })
    Check("DefaultExclude has " + name, MimicRules.DefaultExclude.Contains(name));
Check("DefaultExcludeText parses back to DefaultExclude", MimicRules.ParseList(MimicRules.DefaultExcludeText).SetEquals(MimicRules.DefaultExclude));
Check("Description shows the reshuffle time", MimicRules.Description(15f).Contains("15 s") && MimicRules.Description(7.5f).Contains("7.5 s"));
Check("ReshuffleLine", MimicRules.ReshuffleLine("CommandoMaster(Clone)", 3, 2) == "Mimic: CommandoMaster(Clone) now copies 3 item(s), 2 change(s)");
```

`SeededRandom` implements `IRandomSource` over `System.Random(seed)`.

- [ ] **Step 2: Write the failing game-fact checks in `MimicMode()`**

These read the real RoR2.dll through the existing `FindType(RoR2Dll, …)` and `Read` helpers.
- `RoR2.ItemTier` has these constant values: Tier1 0, Tier2 1, Tier3 2, Lunar 3, Boss 4, NoTier 5, VoidTier1 6, VoidTier2 7, VoidTier3 8, VoidBoss 9.
- Every `MimicRules.DefaultExclude` name is a static `RoR2.ItemDef` field of one of: `RoR2.RoR2Content/Items`, `RoR2.DLC1Content/Items`, `RoR2.DLC2Content/Items`, `RoR2.DLC3Content/Items`, `RoR2.DLC4Content/Items`. One check per name, which catches typos.
- `RoR2.ItemDef` has public instance fields `bool isConsumed` and `bool hidden`, and a method `ContainsTag(RoR2.ItemTag)`.
- `RoR2.ItemTag` has `Utility`, `Scrap`, `PriorityScrap` and `CannotCopy`.

- [ ] **Step 3: Run it and watch it fail**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: a build error naming `MimicRules`, `MimicTier` and the other new types. That is the first RED.

- [ ] **Step 4: Implement `src/MimicRules.cs`**

The signatures are in Interfaces. Values the tests don't fully pin:
- `IsEligible(..., bool scrap, ...)`: the caller passes `true` for either the `Scrap` or the `PriorityScrap` tag.
- `Pick`:
  1. Group the candidates by tier, dropping `None` and tiers whose weight is 0 or less.
  2. In each group, shuffle with Fisher–Yates using `rng.NextInt` and keep the first `KeepCount`.
  3. For each stack, roll `rng.NextFloat() * total` over the groups in the fixed order White, Green, Red, Boss, Lunar, Other to pick a tier.
  4. Take `kept[rng.NextInt(kept.Count)]` from that tier.
- `Diff` returns only non-zero deltas.
- `SafeRemoveCount` returns `Math.Max(0, Math.Min(recorded, channeledNow))`.
- `ParseList`: split on `,`, trim, drop empties, and use `StringComparer.OrdinalIgnoreCase`.
- `DefaultExclude`, in this order: the 18 names from Step 1, then `LowerPricedChests`, `LowerPricedChestsConsumed`, `TeleportOnLowHealth`, `TeleportOnLowHealthConsumed`, `LowHealthOrbSpawner`, `LowHealthOrbSpawnerConsumed`, `VoidMegaCrabItem`, `VengefulSpirit`, `PowerCube`, `PowerOrbSphere`, `PowerPyramid`, `MasterBattery`, `MasterCore`, `HelpWake`.
- `DefaultExcludeText` is `string.Join(", ", DefaultExclude)`.
- `Pickup` is `"Copies one of your other items, changing every few seconds."`
- `Description(s)`, with `s` formatted `0.#` in `CultureInfo.InvariantCulture`: `"Each stack copies <style=cIsUtility>1</style> <style=cStack>(+1 per stack)</style> random item you own. The copies change every <style=cIsUtility>{s} s</style> and favor common items. Never copies scrap, consumables or items that summon allies."`

- [ ] **Step 5: Run the suite and watch it pass**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: every mode passes with 0 fail. `mimic` lists all of the Step 1 and Step 2 checks as PASS.

- [ ] **Step 6: Commit**

```bash
git add src/MimicRules.cs tests/revivetest/MimicTests.cs tests/revivetest/Program.cs
git commit -m "Mimic rules: tiers, eligibility, pick, change list and text (Refs #2)"
```

### Task 2: Mimic settings

**Files:**
- Modify: `src/Settings.cs`
- Modify: `tests/revivetest/Program.cs`: extend `SettingsFile()`

**Interfaces:**
- Consumes: `MimicWeights`, `MimicRules.DefaultExcludeText` (Task 1).
- Produces these `Settings` properties:
  - `bool MimicEnabled`
  - `float MimicScrambleSeconds`
  - `float MimicSpikiness`
  - `MimicWeights MimicWeights`
  - `string MimicExclude` (the raw text, parsed by the caller)

- [ ] **Step 1: Write the failing checks in `SettingsFile()`**

On the existing fresh temp file, check that section `[Mostly-Tame Mimic]` is written with these defaults read back:

| Key | Default | Range |
|---|---|---|
| `Enabled` | false | |
| `ScrambleSeconds` | 15 | 1–600 |
| `Spikiness` | 0.8 | 0–1 |
| `WeightWhite` | 0.8 | 0–1 |
| `WeightGreen` | 0.2 | 0–1 |
| `WeightRed` | 0.1 | 0–1 |
| `WeightBoss` | 0.05 | 0–1 |
| `WeightLunar` | 0.05 | 0–1 |
| `WeightOther` | 0 | 0–1 |
| `Exclude` | `MimicRules.DefaultExcludeText` | |

Then check these:
- `MimicWeights.For(MimicTier.Green) == 0.2f`.
- On the existing out-of-range file, add `[Mostly-Tame Mimic]` with `ScrambleSeconds = 0` and `Spikiness = 2`. They must read back as 1 and 1.
- The existing General and Artifact checks still pass.

- [ ] **Step 2: Run it and watch it fail**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: a build error naming the missing `Settings.Mimic…` members.

- [ ] **Step 3: Add the section to `Settings.Bind`**

Use the keys, defaults and ranges from the table, with `AcceptableValueRange` where a range is given. Descriptions:
- Every key's description ends with "Host setting."
- `Enabled`: "Off: Mostly-Tame Mimic never drops and Mimics already held do nothing."
- `Exclude`: "Internal item names Mimic never copies, comma-separated."

- [ ] **Step 4: Run the suite and watch it pass**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: 0 fail. `settings` shows the new checks as PASS.

- [ ] **Step 5: Commit**

```bash
git add src/Settings.cs tests/revivetest/Program.cs
git commit -m "Mimic settings: switch, reshuffle time, spikiness, tier weights, Exclude (Refs #2)"
```

### Task 3: Register the item, step aside, keep it out of drops when off

**Files:**
- Create: `src/MimicItem.cs`
- Modify:
  - `src/Art.cs`: add `public static GameObject Prefab(string bundlePath)`, never null
  - `src/AssetPaths.cs`: add `PlaceholderModel`
  - `tools/asset-paths.txt`: add the `key` line
  - `src/StepAside.cs`: add `OriginalMimicName`
  - `src/TinkersRevivedPlugin.cs`: call `MimicItem.Register()` and `MimicItem.Hook()` after the artifact
- Test: `tests/revivetest/MimicTests.cs` and `ArtPaths()` in `Program.cs`

**Interfaces:**
- Consumes: `Settings.MimicEnabled`, `Settings.MimicExclude`, `Settings.MimicScrambleSeconds` (Task 2); `MimicRules.ParseList`, `Unknown`, `Pickup` and `Description` (Task 1).
- Produces:
  - `public static class MimicItem` with:
    - `const string NameToken = "TKREV_MIMIC_NAME"`, `PickupToken = "TKREV_MIMIC_PICKUP"`, `DescToken = "TKREV_MIMIC_DESC"`
    - `ItemDef Def { get; }`
    - `bool IsOn { get; }`: true when `Cfg.MimicEnabled`, not stepped aside, and `Def.itemIndex != ItemIndex.None`
    - `void Register()`
    - `void Hook()`
  - `StepAside.OriginalMimicName = "TKSATMimic"`
  - `AssetPaths.PlaceholderModel = "RoR2/Base/Mystery/PickupMystery.prefab"`

- [ ] **Step 1: Write the failing checks**

In `MimicMode()`:
- `StepAside.OriginalMimicName == "TKSATMimic"`.
- TinkersSatchel.dll (via the existing `TinkersDll()` helper; SKIP if it's missing):
  - it stores the string `"TKSAT"` into `shortIdentifier`
  - a method of `ThinkInvisible.TinkersSatchel.Item` reads the field `shortIdentifier`, calls `System.String::Concat`, and calls `UnityEngine.Object::set_name`, in that order. That's how the original item would be named `TKSATMimic`.
- RoR2.dll:
  - `Run` has `public static event Action<Run, RuleBook> onServerRunSetRuleBookGlobal` and a public `ItemMask availableItems` field.
  - In `Run.OnRuleBookUpdated`, `GenerateItemMask` comes before the `onServerRunSetRuleBookGlobal` invoke, and that invoke comes after a `NetworkServer::get_active` call.
  - In `Run.Start`, the `OnRuleBookUpdated` call comes before `BuildDropTable`.
  - `BuildDropTable` reads `availableItems`.
  - `ItemMask` has a public instance `Remove(ItemIndex)`.
  - `ItemCatalog` has static `FindItemIndex(string)` and a public static `availability` field.
  - `ItemDef` has public fields `GameObject pickupModelPrefab` and `Sprite pickupIconSprite`.

In `ArtPaths()`: the existing "AssetPaths and asset-paths.txt agree" check now also covers `key RoR2/Base/Mystery/PickupMystery.prefab`.

The built plugin, read with Cecil:
- `TinkersRevived.MimicItem` exists.
- Its methods `OnCatalogReady`, `OnRuleBook` and `OnAnyInventoryChanged` each have an exception handler.
- `OnRuleBook` calls `ItemMask::Remove`.

- [ ] **Step 2: Run it and watch it fail**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: a build error for `StepAside.OriginalMimicName` and `AssetPaths.PlaceholderModel`. The game-fact checks may already pass; that's fine.

- [ ] **Step 3: Implement**

- `Art.Prefab`: load the `GameObject` from the bundle. If it's missing, log one warning naming the path, then load `AssetPaths.PlaceholderModel` through Addressables (`WaitForCompletion`), catching errors the way `Placeholder()` does.
- `MimicItem.Register`:
  1. Create the `ItemDef`: name `TKREVMimic`, the three tokens, `canRemove = true`, tags `{ Utility, CannotCopy }`, tier `Tier1` set through `deprecatedTier` as in `ExtraSlots.Register`, `pickupIconSprite = Art.Sprite(AssetPaths.MimicIcon)`, `pickupModelPrefab = Art.Prefab(AssetPaths.MimicPrefab)`.
  2. Add the language strings: "Mostly-Tame Mimic", `MimicRules.Pickup` and `MimicRules.Description(Cfg.MimicScrambleSeconds)`.
  3. Call `ItemAPI.Add(new CustomItem(def, new ItemDisplayRuleDict(null)))`.
  4. Log `Mostly-Tame Mimic: registered (Enabled = <true|false> in this PC's config; the host's setting decides)`.
- `MimicItem.Hook`:
  - `ItemCatalog.availability.CallWhenAvailable(OnCatalogReady)`:
    - if `ItemCatalog.FindItemIndex(StepAside.OriginalMimicName) != ItemIndex.None`, step aside and log once: "Mostly-Tame Mimic: TinkersSatchel's own version is back; ours stays off"
    - log once any `MimicRules.Unknown(ParseList(Cfg.MimicExclude), n => ItemCatalog.FindItemIndex(n) != ItemIndex.None)`, as "Mostly-Tame Mimic: Exclude names no item uses: a, b"
  - `Run.onServerRunSetRuleBookGlobal += OnRuleBook`: when `!IsOn`, call `run.availableItems.Remove(Def.itemIndex)`.
  - `Inventory.onInventoryChangedGlobal += OnAnyInventoryChanged`: an empty host-only body in this task. Task 4 fills it.
  - Every handler catches its errors and logs once.

- [ ] **Step 4: Run the suite and watch it pass**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: 0 fail. The `assets` mode lists `key RoR2/Base/Mystery/PickupMystery.prefab` as PASS.

- [ ] **Step 5: Commit**

```bash
git add src/MimicItem.cs src/Art.cs src/AssetPaths.cs tools/asset-paths.txt src/StepAside.cs src/TinkersRevivedPlugin.cs tests/revivetest/MimicTests.cs tests/revivetest/Program.cs
git commit -m "Register Mostly-Tame Mimic; out of drops when off; steps aside for TinkersSatchel's own (Refs #2)"
```

### Task 4: The copier

**Files:**
- Create: `src/MimicCopier.cs`
- Modify: `src/MimicItem.cs`: fill in `OnAnyInventoryChanged`
- Test: `tests/revivetest/MimicTests.cs`

**Interfaces:**
- Consumes:
  - `MimicItem.Def`, `MimicItem.IsOn` (Task 3)
  - `Settings.MimicScrambleSeconds`, `MimicSpikiness`, `MimicWeights`, `MimicExclude`, `DebugLog` (Task 2)
  - every `MimicRules` member (Task 1)
- Produces `internal sealed class MimicCopier : MonoBehaviour` with:
  - private methods `Awake`, `OnEnable`, `OnDisable`, `OnChanged()`, `FixedUpdate()`, `Reshuffle(int mimics)`, `TearDown()`
  - a private nested `XoroRandom : IRandomSource` over `Xoroshiro128Plus`, using `nextNormalizedFloat` and `RangeInt(0, max)`

- [ ] **Step 1: Write the failing checks**

The game's API, from RoR2.dll:
- `Inventory` has public `GiveItemChanneled(ItemIndex, int)`, `RemoveItemChanneled(ItemIndex, int)`, `GetItemCountPermanent(ItemIndex)`, `GetItemCountChanneled(ItemIndex)`, `GetItemCountEffective(ItemDef)` and `InventoryChangedHandler(Action<Inventory>)`.
- `Inventory` has `public event Action onInventoryChanged` and `public static event Action<Inventory> onInventoryChangedGlobal`.
- `Inventory` has a `public readonly List<ItemIndex> itemAcquisitionOrder` field.
- `InventoryChangedHandler`'s body creates an `InventoryChangeScope`, so there is one change event per call.
- `HandleInventoryChanged` invokes both events.
- `Xoroshiro128Plus` (resolved through the type of the `Run.stageRng` field, as in `Barrels()`) has `RangeInt(int, int)` and `nextNormalizedFloat`.

The built plugin, read with Cecil. Count a type's compiler-generated nested types as part of it, because lambdas compile there.
- `TinkersRevived.MimicCopier` exists.
- `Reshuffle` calls `Inventory::InventoryChangedHandler`.
- No method of `MimicCopier` or `MimicItem` calls `GiveItemPermanent`, `RemoveItemPermanent` or `GiveItem`, so permanent items are never touched.
- `OnChanged` calls neither `GiveItemChanneled` nor `RemoveItemChanneled` (Review Focus 1).
- `FixedUpdate` calls `TearDown` (Review Focus 3).
- `FixedUpdate` and `MimicItem.OnAnyInventoryChanged` call `NetworkServer::get_active` (Review Focus 5).
- `FixedUpdate`, `OnChanged`, `Reshuffle` and `OnAnyInventoryChanged` each have an exception handler.

- [ ] **Step 2: Run it and watch it fail**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: FAIL for "built plugin has TinkersRevived.MimicCopier" and the checks that need it.

- [ ] **Step 3: Implement `MimicCopier`, and fill in `MimicItem.OnAnyInventoryChanged`**

- `OnAnyInventoryChanged(Inventory inv)`: does nothing unless `NetworkServer.active`, `MimicItem.IsOn`, `inv.GetItemCountEffective(Def) > 0` and there's no copier yet (`!inv.GetComponent<MimicCopier>()`). Then it adds one: `inv.gameObject.AddComponent<MimicCopier>()`.
- `Awake`:
  - read the `Inventory` on the same object
  - if there's no `Run.instance`, `Destroy(this)`
  - seed `new Xoroshiro128Plus(Run.instance.stageRng.nextUlong)`
  - set the stopwatch to 0, so the first reshuffle runs on the first tick
- `OnEnable` / `OnDisable`: subscribe to and unsubscribe from `inventory.onInventoryChanged` with `OnChanged`.
- `OnChanged`: unless busy, set `dirty = true` and nothing else.
- `FixedUpdate` (host only):
  1. Count `stopwatch -= Time.fixedDeltaTime` and read `mimics = inventory.GetItemCountEffective(MimicItem.Def)`.
  2. If `!MimicItem.IsOn || mimics <= 0`, call `TearDown()` and return.
  3. Work out `copiedItemGone`: when `dirty`, true if any key in `given` now has `GetItemCountPermanent == 0`. Then clear `dirty`.
  4. If `MimicRules.ShouldReshuffle(busy, stopwatch <= 0, lastMimics, mimics, copiedItemGone)`, call `Reshuffle(mimics)` and set `stopwatch = Cfg.MimicScrambleSeconds`.
- `Reshuffle(mimics)`:
  1. Set `busy` and build the candidates from `itemAcquisitionOrder`, without repeats. Use `MimicRules.IsEligible`, with `ours = def.name.StartsWith("TKREV")`, `scrap` = the Scrap or PriorityScrap tag, `consumed = def.isConsumed`, and `excluded` from `ParseList(Cfg.MimicExclude)` matched on `def.name`.
  2. Call `MimicRules.Pick`, then `MimicRules.Diff(given, picks)`.
  3. Apply it inside one `inventory.InventoryChangedHandler(inv => …)`: removals first, each through `SafeRemoveCount(-delta, inv.GetItemCountChanneled(item))`, then the gives.
  4. Set `given` to the counts of `picks`, set `lastMimics = mimics`, and clear `busy` in a `finally`.
  5. When `DebugLog` is on, log `MimicRules.ReshuffleLine(gameObject.name, picks.Count, diff.Count)`.
- `TearDown`:
  - remove every recorded copy with `SafeRemoveCount` inside one `InventoryChangedHandler`
  - clear `given`
  - `Destroy(this)`
- Any error in the methods above logs once per copier ("Mimic: reshuffle failed; shown once: …") and leaves the inventory as it is.

- [ ] **Step 4: Run the suite and watch it pass**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: every mode reports 0 fail.

- [ ] **Step 5: Commit**

```bash
git add src/MimicCopier.cs src/MimicItem.cs tests/revivetest/MimicTests.cs
git commit -m "Mimic copier: channeled copies reshuffled on the host, one change event each (Refs #2)"
```

### Task 5: Version 0.2.0, docs and the installer switch

**Files:**
- Modify:
  - `tests/revivetest/Program.cs`: `Meta()` expects 0.2.0 in `[BepInPlugin]` and the manifest
  - `TinkersRevived.csproj` (`<Version>`), `src/TinkersRevivedPlugin.cs` (`Version`) and `manifest.json` (`version_number`, and a description that names both pieces of content): all to 0.2.0
  - `CHANGELOG.md`: a `## 0.2.0` section
  - `README.md`: a Mostly-Tame Mimic section, its settings, and its log lines
  - `tools/install_on_close.ps1`: an `-Enable <section>` parameter

- [ ] **Step 1: Change the two `0.1.0` expectations in `Meta()` to `0.2.0`, and watch them fail**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: FAIL in `meta` for "BepInPlugin is (…, 0.2.0)" and "manifest version_number is 0.2.0".

- [ ] **Step 2: Bump to 0.2.0, write the docs, and watch `meta` pass**

- CHANGELOG: Mostly-Tame Mimic is back, off by default. List its settings and the Exclude default.
- README:
  - what Mimic does
  - that the host decides
  - every setting from Task 2
  - the load line, the step-aside line, the unknown-Exclude line and the DebugLog reshuffle line, word for word
- The manifest description stays under 250 characters and must not suggest the author's files are included.

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`
Expected: every mode reports 0 fail.

- [ ] **Step 3: Add `-Enable` to the installer**

- `-Enable` takes `[string[]]` section names and sets `Enabled = true` under each `[Section]` in the profile's `Mentalize.TinkersRevived.cfg`. It adds the section if it's missing and changes nothing else. Use the existing `Set-DebugLog` structure, but match only inside the named section.
- `-DryRun` names the sections it would set.
- It still refuses Default unless `-AllowDefault` is passed.

- [ ] **Step 4: Verify the installer without changing anything**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\install_on_close.ps1 -ProfileName "Revived Test" -DebugLog -Enable "Mostly-Tame Mimic" -DryRun`
Expected: `dist\install.log` gets a dry-run entry naming the DLL copy, `DebugLog = true` and `[Mostly-Tame Mimic] Enabled = true`, and ends `RESULT ok`. Nothing in the profile changes. If the script refuses to run inside the Claude package, start it through `Invoke-CimMethod Win32_Process Create` as TESTING.md says.

- [ ] **Step 5: Commit**

```bash
git add tests/revivetest/Program.cs TinkersRevived.csproj src/TinkersRevivedPlugin.cs manifest.json CHANGELOG.md README.md tools/install_on_close.ps1
git commit -m "Tinkers Revived 0.2.0: Mostly-Tame Mimic docs, version, installer -Enable (Refs #2)"
```

## After the final review (each outward step as the repo standard says)

1. Push `step2-mimic` and open a PR: "Tinkers Revived 0.2.0: Mostly-Tame Mimic". The body has what and why, `Refs #2`, the check totals, and the calls above.
2. Label #2 `not-tested-yet`. Open a round 2 checklist issue covering:
   - the load lines
   - Mimic drops only with `Enabled = true`
   - `give_item TKREVMimic 3` gives 3 copies that change every 15 s (DebugLog lines)
   - scrapping the copied item reshuffles
   - scrapping every Mimic removes its copies
   - copies can't be scrapped or printed
   - Engineer turrets don't get Mimics
   - no errors naming TinkersRevived
   - a short run with `Enabled = false`: no Mimic drops
   
   Add it to Roadmap #6 under stage 2.
3. With the game closed, start the installer outside the Claude package. Pass `-ProfileName "Revived Test" -DebugLog -Enable "Mostly-Tame Mimic"`, check for `RESULT ok` in `dist\install.log`, and add the round 2 entry to TESTING.md.
4. The PR merges only on his yes, after round 2.
