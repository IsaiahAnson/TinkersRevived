# Tinkers Revived, step 1: foundation, extra slots, Artifact of Reconfiguration

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A BepInEx plugin, Tinkers Revived 0.1.0, that loads beside TinkersSatchel 6.0.1. It registers a hidden extra-equipment-slot item and brings back the Artifact of Reconfiguration. It's installed on a `Revived Test` profile for one solo live round.

**Architecture:** One netstandard2.1 plugin. Art is read at runtime from TinkersSatchel's in-memory bundle. One MonoMod `ILHook` adds our hidden item into the game's equipment-set count. The artifact uses only the game's own static events: player first created, equipment used, scene populated. Every decision that doesn't need Unity sits in a pure `Rules` class, which a net472 console harness tests. The harness also uses Cecil to check the real RoR2.dll and TinkersSatchel.dll.

**Tech Stack:** C# 9, BepInEx 5, R2API (Core 5.3.0, ContentManagement 1.1.0, Items 1.0.8, Language 1.1.0), MonoMod RuntimeDetour/Utils, HarmonyX `AccessTools`, Mono.Cecil, Unity Addressables. Python 3 with UnityPy for the asset check.

**Spec:** `docs/superpowers/specs/2026-12-06-tinkers-revived-design.md` (approved 2026-12-06). This plan covers its "Shared foundation", "Shared piece: extra equipment slots" and "1. Artifact of Reconfiguration" sections.

## Global Constraints

- Plugin `[BepInPlugin("com.Mentalize.TinkersRevived", "Tinkers Revived", "0.1.0")]`. Package `Mentalize-TinkersRevived`, installed to `BepInEx\plugins\Mentalize-TinkersRevived`.
- `[BepInDependency("com.ThinkInvisible.TinkersSatchel", BepInDependency.DependencyFlags.HardDependency)]`, plus hard dependencies on the four R2API modules used.
- `[NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.EveryoneNeedSameModVersion)]` (namespace `R2API.Utils`, in R2API.Core.dll).
- Targets: `netstandard2.1` ships; `net472` exists only for the harness. `LangVersion` 9.0, `Nullable` disable, Deterministic, `PathMap`, AI-disclosure `AssemblyMetadata`, as in `tinkers-unofficial-patch\TinkersSatchelUnofficialPatch.csproj`.
- Internal names start with `TKREV`, text tokens with `TKREV_`. Config file `Mentalize.TinkersRevived.cfg`.
- None of TinkersSatchel's files are shipped, copied or changed. His 5.2.5 source may be read for behaviour; no code is copied.
- Everything is registered on every PC. Gameplay logic runs on the host (`NetworkServer.active`).
- Nothing is logged per frame. Per-event lines only appear when `DebugLog` is on. Logs never contain player names or Steam IDs.
- Install only with the game closed, through `tools\install_on_close.ps1` started with `Win32_Process Create` (outside the Claude package). Step 1 installs to `Revived Test` only, never to Default.
- Repo: private `IsaiahAnson/TinkersRevived`, GPL-3.0, repo-standard skill. Merges wait for his yes. Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. PR bodies end with `🤖 Generated with [Claude Code](https://claude.com/claude-code)`.

## Review Focus

1. **Equipment that transforms on use** (Trophy Hunter's Tricorn and others with `equipmentIndexToTransformInto`): the transform must happen, and the slot must not be emptied. Pinned in Task 4 (`ShouldEmpty` with `transforms: true` → false; Cecil order check).
2. **Equipment used by non-players** (Equipment Drones, AI, Scavengers): never emptied. Pinned in Task 4 (`ShouldEmpty` with `isPlayer: false` → false).
3. **Stages with no director or no ground nodes** (his pack has one with no interactable pool): no extra spawns and no errors. Pinned in Task 5 (`ShouldSpawnExtras`).
4. **Artifact off:** no slots, no emptying, no extra barrels. Pinned in Tasks 4 and 5 (each rule with `active: false`).
5. **The slot-count IL has changed** (a game update, or another mod's IL hook): log "not applied", leave the method untouched, and keep everything else working. Pinned in Task 3 (`slots` mode, missing-shape case).

## File Structure

```
tinkers-revival/
  TinkersRevived.csproj        build: netstandard2.1 + net472, references from RoR2Managed / RoR2Profile
  manifest.json README.md CHANGELOG.md LICENSE TESTING.md .gitignore
  src/
    TinkersRevivedPlugin.cs    BepInPlugin, attributes, Awake wiring, load log lines
    Settings.cs                Mentalize.TinkersRevived.cfg binding
    Rules.cs                   pure decisions (no Unity or RoR2 types in signatures)
    AssetPaths.cs              bundle paths + Addressables keys
    Art.cs                     bundle by reflection, sprites with placeholder
    ExtraSlots.cs              TKREVExtraSlot item, IL manipulator, Grant
    StepAside.cs               detects his original content coming back
    Reconfiguration.cs         artifact def, run-start slots, used-up equipment, extra barrels
  tests/revivetest/            net472 console harness, one process per mode (like patchtest)
    revivetest.csproj  Program.cs  Shapes.cs (stand-in IL shapes)
  tools/
    run_tests.ps1 install_on_close.ps1 make_test_profile.ps1 check_assets.py asset-paths.txt
```

---

### Task 1: Repo, project and harness skeleton

**Files:**
- Create: `TinkersRevived.csproj`, `src/TinkersRevivedPlugin.cs`, `src/Settings.cs`, `manifest.json`, `README.md`, `CHANGELOG.md`, `LICENSE`, `TESTING.md`, `.gitignore`
- Create: `tests/revivetest/revivetest.csproj`, `tests/revivetest/Program.cs`, `tools/run_tests.ps1`

**Interfaces:**
- Produces: `TinkersRevivedPlugin.Log : ManualLogSource` (static); `Settings.Bind(ConfigFile file) : Settings` with `bool DebugLog`, `int ExtraSlots`, `int ExtraEquipmentSpawns`, `float MultishopChance`; `TinkersRevivedPlugin.Cfg : Settings` (static). Harness helpers `Check(string name, bool ok)`, `Skip(string name, string why)`, and a mode list printed by `revivetest.exe modes`.

- [ ] **Step 1: Set up the repo** with the repo-standard skill. Run `git init` in `tinkers-revival`. Make a first commit on `main` with the existing `PLAN.md`, `docs/`, `LICENSE` (the GPL-3.0 text from `tinkers-unofficial-patch\LICENSE`) and `.gitignore` (`bin/ obj/ dist/ tests/**/bin/ tests/**/obj/`). Then `gh repo create IsaiahAnson/TinkersRevived --private --source . --push`, and `apply.py IsaiahAnson/TinkersRevived --go --game --files <path>`. Open one `enhancement` issue per item: "Artifact of Reconfiguration is missing from the pack", "Mostly-Tame Mimic is missing from the pack", "Scavenger's Rucksack is missing from the pack", "Gup Ray is missing from the pack", "Item Drone is missing from the pack". Add five milestones in the build order and a pinned Roadmap. Work on branch `step1-artifact`.

- [ ] **Step 2: Write the failing tests** in `Program.cs`, using the same output format as `tinkers-unofficial-patch\tests\patchtest\Program.cs`: `PASS name` / `FAIL name` / `SKIP name: why`, then `RESULT <mode>: <p> pass, <f> fail, <s> skip`.
  - Mode `meta` (Cecil on `bin\Release\netstandard2.1\TinkersRevived.dll`):
    - `BepInPlugin` args == `("com.Mentalize.TinkersRevived", "Tinkers Revived", "0.1.0")`
    - a `BepInDependency` for `"com.ThinkInvisible.TinkersSatchel"` with flags `HardDependency`
    - `BepInDependency` GUIDs include each `PluginGUID` const read by Cecil from R2API.Core, R2API.ContentManagement, R2API.Items and R2API.Language in the profile
    - a `NetworkCompatibility` attribute whose two args equal the `EveryoneMustHaveMod` and `EveryoneNeedSameModVersion` enum values read from R2API.Core.dll
    - an `AssemblyMetadata` named `AI_Assisted_Creation`
    - `manifest.json`: `name == "TinkersRevived"`, `version_number == "0.1.0"`, dependencies contain `ThinkInvis-TinkersSatchel-6.0.1`, `RiskofThunder-R2API_Core-5.3.0`, `RiskofThunder-R2API_ContentManagement-1.1.0`, `RiskofThunder-R2API_Items-1.0.8`, `RiskofThunder-R2API_Language-1.1.0`
  - Mode `settings` (a `ConfigFile` at a temp path):
    - `Settings.Bind` gives `DebugLog == false`, `ExtraSlots == 2`, `ExtraEquipmentSpawns == 3`, `MultishopChance == 0.2f`
    - the saved file contains `[General]` and `[Artifact of Reconfiguration]`
    - `ExtraSlots` and `ExtraEquipmentSpawns` accept 0-10, `MultishopChance` 0-1 (an out-of-range value written to the file reads back clamped)

- [ ] **Step 3: Run `tools\run_tests.ps1`** (a copy of the sister script with paths renamed). Expected: a build error or FAIL lines in `meta` and `settings`.

- [ ] **Step 4: Implement**
  - `TinkersRevived.csproj`: the sister csproj adapted for a plugin. References (all `Private=false`): `RoR2.dll`, `UnityEngine.CoreModule`, `UnityEngine.AssetBundleModule`, `Unity.Addressables`, `Unity.ResourceManager`, `com.unity.multiplayer-hlapi.Runtime`, BepInEx, 0Harmony, MonoMod.*, Mono.Cecil, plus the four R2API DLLs from `$(RoR2Profile)\BepInEx\plugins\RiskofThunder-R2API_<Module>\R2API.<Module>\`. Version 0.1.0.
  - `TinkersRevivedPlugin` carries the attributes above. `Awake` sets `Log`, binds `Cfg` to `Path.Combine(Paths.ConfigPath, "Mentalize.TinkersRevived.cfg")` and logs `Tinkers Revived 0.1.0 loaded`.
  - `Settings.Bind` uses sections `General` (`DebugLog`) and `Artifact of Reconfiguration` (the other three), with `AcceptableValueRange` and a plain description on each.
  - `manifest.json` as tested. Its description must stay under 250 characters and say "Needs TinkersSatchel installed; contains none of its files. Not made by ThinkInvis."
  - README: what it does, every PC needs it, how to install. Put one AI-disclosure line near the bottom, as in the sister README. CHANGELOG starts at 0.1.0. TESTING.md gets a header only.

- [ ] **Step 5: Run `tools\run_tests.ps1`.** Expected: `TOTAL: <n> pass, 0 fail, 0 skip`.

- [ ] **Step 6: Commit** `Plugin skeleton, settings and offline checks`.

### Task 2: Art from his bundle, with an asset check

**Files:**
- Create: `src/AssetPaths.cs`, `src/Art.cs`, `tools/asset-paths.txt`, `tools/check_assets.py`
- Modify: `src/TinkersRevivedPlugin.cs` (call `Art.Init`), `tools/run_tests.ps1` (run the asset check as mode `assets`), `tests/revivetest/Program.cs` (mode `art`)

**Interfaces:**
- Consumes: `TinkersRevivedPlugin.Log`.
- Produces:
  - `AssetPaths.ArtifactOn`, `AssetPaths.ArtifactOff` (const string)
  - `AssetPaths.All : string[]`: the 11 bundle paths in the spec's art table, full `Assets/TinkersSatchel/...` form
  - `AssetPaths.EquipmentBarrelCard = "RoR2/Base/EquipmentBarrel/iscEquipmentBarrel.asset"`
  - `AssetPaths.EquipmentMultishopCard = "RoR2/Base/TripleShopEquipment/iscTripleShopEquipment.asset"`
  - `AssetPaths.PlaceholderIcon = "RoR2/Base/Common/MiscIcons/texMysteryIcon.png"`
  - `Art.Init() : bool` (true when the bundle was found)
  - `Art.Sprite(string bundlePath) : Sprite`, never null

- [ ] **Step 1: Write the failing tests.**
  - Mode `art`:
    - Cecil: type `ThinkInvisible.TinkersSatchel.TinkersSatchelPlugin` in the profile's TinkersSatchel.dll has a static field `resources` of type `UnityEngine.AssetBundle`
    - `AssetPaths.All` has 11 entries, each starting with `Assets/TinkersSatchel/`
    - `AssetPaths.All` matches the non-empty lines of `tools\asset-paths.txt`, ignoring order
  - `check_assets.py <TinkersSatchel.dll> <catalog.json> <asset-paths.txt>`, run with `python -P -E` because UnityPy is in the user site:
    - finds the `UnityFS` bundle inside the DLL and loads it with UnityPy
    - prints `PASS bundle <path>` for each listed path in the bundle's container (case-insensitive), `FAIL` otherwise
    - base64-decodes the catalog's `m_KeyDataString` and prints `PASS key <k>` for the three Addressables keys
    - prints `RESULT assets: ...`

- [ ] **Step 2: Run `tools\run_tests.ps1`.** Expected: FAIL in `art`, and `assets` fails because the files don't exist yet.

- [ ] **Step 3: Implement `Art.Init()` and `Art.Sprite(string)`.**
  - `Init` finds the type through `Type.GetType("ThinkInvisible.TinkersSatchel.TinkersSatchelPlugin, TinkersSatchel")` and reads the static field `resources`.
  - It logs `Art: TinkersSatchel bundle found`, or `Art: TinkersSatchel bundle not found; placeholders used`.
  - `Sprite` returns `bundle.LoadAsset<Sprite>(path)`. If that's missing, it builds a sprite from the Addressables `Texture2D` at `PlaceholderIcon` and logs `Art: missing <path>; placeholder used` once per path.

- [ ] **Step 4: Run `tools\run_tests.ps1`.** Expected: `art` and `assets` all PASS (`assets`: 11 bundle + 3 key lines).

- [ ] **Step 5: Commit** `Load art from TinkersSatchel's bundle, check every path`.

### Task 3: Hidden extra-slot item and the slot-count hook

**Files:**
- Create: `src/Rules.cs`, `src/ExtraSlots.cs`, `tests/revivetest/Shapes.cs`
- Modify: `src/TinkersRevivedPlugin.cs` (call `ExtraSlots.Register()` and `ExtraSlots.Hook()`), `tests/revivetest/Program.cs` (mode `slots`)

**Interfaces:**
- Consumes: `TinkersRevivedPlugin.Log`.
- Produces:
  - `Rules.AddSlots(int vanilla, int extra) : int`
  - `ExtraSlots.Def : ItemDef` (`TKREVExtraSlot`) and `ExtraSlots.Applied : bool`
  - `ExtraSlots.Register()`
  - `ExtraSlots.Hook()`
  - `ExtraSlots.Manipulate(ILContext il, MethodBase addTotal, MethodBase addEffective) : bool`
  - `ExtraSlots.AddTotal(int vanilla, Inventory inventory) : int`
  - `ExtraSlots.AddEffective(int vanilla, Inventory inventory) : int`
  - `ExtraSlots.Grant(Inventory inventory, int count)` (server only)

- [ ] **Step 1: Write the failing tests** (mode `slots`):
  - `Rules.AddSlots(1, 2) == 3`, `Rules.AddSlots(1, 0) == 1`, `Rules.AddSlots(1, -3) == 1`
  - **Real IL:** read `RoR2.Inventory::RecalculateEquipmentSetsServer` from RoR2.dll with Cecil and wrap it in `new ILContext(md)`. Invoke `Manipulate` with two harness stand-ins `static int TotalStandIn(int v, object inv)` and `static int EffectiveStandIn(int v, object inv)`. Expect `true`. After it, the body holds exactly one `call GetItemCountTotal` followed by `ldarg.0`, `call TotalStandIn`, and one `call GetItemCountEffective` followed by `ldarg.0`, `call EffectiveStandIn`.
  - **Missing shape (Review Focus 5):** `Shapes.OnlyTotal`, a harness method that calls a stand-in `GetItemCountTotal(object)` once with no `ExtraEquipment` load before it. `Manipulate` returns `false`, and the instruction count is unchanged.
  - **Cecil, real members:**
    - `Inventory.RefreshInventoryStateServer()` is public and calls `RecalculateEquipmentSetsServer`
    - `Inventory.GiveItemPermanent(ItemIndex, int)` exists
    - `ItemDef` has a non-public field `deprecatedTier`
    - `ItemTag` has `CannotSteal`, `CannotCopy`, `CannotDuplicate`, `CannotTransform`, `CannotDisable`

- [ ] **Step 2: Run `tools\run_tests.ps1`.** Expected: FAIL in `slots`.

- [ ] **Step 3: Implement `Rules.AddSlots`:** `vanilla + Math.Max(0, extra)`.

- [ ] **Step 4: Implement `ExtraSlots.Manipulate(ILContext, MethodBase, MethodBase) : bool`.**
  - First pass, with no edits: find each `call`/`callvirt` to `Inventory::GetItemCountTotal(ItemDef)` and `Inventory::GetItemCountEffective(ItemDef)` whose previous instruction is `ldsfld DLC3Content/Items::ExtraEquipment`. Match names by string, so the harness stand-ins match too.
  - If there isn't exactly one of each, return `false` and change nothing.
  - Otherwise emit `ldarg.0` + `call addTotal` after the Total call, and `ldarg.0` + `call addEffective` after the Effective call, then return `true`.

- [ ] **Step 5: Implement the rest of `ExtraSlots`.**
  - **`Register()`** creates the `ItemDef`:
    - `cachedName` `TKREVExtraSlot`, `hidden = true`, `canRemove = false`
    - tags: the five above
    - tokens `TKREV_EXTRASLOT_NAME` = "Extra equipment slot"
    - set the tier with `AccessTools.FieldRefAccess<ItemDef, ItemTier>("deprecatedTier")(def) = ItemTier.NoTier`
    - register with `ItemAPI.Add(new CustomItem(def, new ItemDisplayRuleDict(null)))`
  - **`Hook()`** puts a MonoMod `ILHook` on `typeof(Inventory).GetMethod("RecalculateEquipmentSetsServer", NonPublic | Instance)`. It passes `AddTotal`/`AddEffective`, sets `Applied`, and logs `Extra equipment slots: applied` or `Extra equipment slots: not applied (the game's slot count has changed)`. A throw during hooking counts as not applied, with the exception message in the same line.
  - **`AddTotal` and `AddEffective`** return `Rules.AddSlots(vanilla, inventory.GetItemCountTotal(Def))` and `Rules.AddSlots(vanilla, inventory.GetItemCountEffective(Def))`. The Rucksack adds its count here in step 3 of the build order, not now.
  - **`Grant`** calls `GiveItemPermanent(Def.itemIndex, count)` when `count > 0`, then always `RefreshInventoryStateServer()`.

- [ ] **Step 6: Run `tools\run_tests.ps1`.** Expected: `slots` all PASS, 0 fail overall.

- [ ] **Step 7: Commit** `Hidden extra-slot item counted into equipment sets`.

### Task 4: Artifact of Reconfiguration: definition, slots at run start, used-up equipment

**Files:**
- Create: `src/StepAside.cs`, `src/Reconfiguration.cs`
- Modify: `src/Rules.cs`, `src/TinkersRevivedPlugin.cs` (call `Reconfiguration.Register()` and `Reconfiguration.Hook()`), `tests/revivetest/Program.cs` (mode `artifact`)

**Interfaces:**
- Consumes: `Art.Sprite`, `AssetPaths.ArtifactOn/Off`, `ExtraSlots.Grant`, `TinkersRevivedPlugin.Cfg`.
- Produces:
  - `Rules.ShouldEmpty(bool active, bool isPlayer, bool transforms) : bool`
  - `Rules.Description(int extraSlots) : string`
  - `StepAside.OriginalArtifactToken = "TINKERSSATCHEL_DISPOSABLEEQUIP_NAME_RENDERED"`
  - `StepAside.IsBack(IEnumerable<string> tokens, string token) : bool`
  - `Reconfiguration.Def : ArtifactDef`, `Reconfiguration.Register()`, `Reconfiguration.Hook()`
  - `Reconfiguration.IsActive : bool`: run exists, artifact enabled, not stepped aside

- [ ] **Step 1: Write the failing tests** (mode `artifact`):
  - `ShouldEmpty(true, true, false) == true`
  - `ShouldEmpty(true, false, false) == false` (Review Focus 2)
  - `ShouldEmpty(true, true, true) == false` (Review Focus 1)
  - `ShouldEmpty(false, true, false) == false` (Review Focus 4)
  - `Description(2) == "Start with 3 equipment slots. Equipment is used up instead of recharging, and equipment barrels are more common."`
  - `Description(0) == "Start with 1 equipment slot. Equipment is used up instead of recharging, and equipment barrels are more common."`
  - `IsBack(new[]{"A", "TINKERSSATCHEL_DISPOSABLEEQUIP_NAME_RENDERED"}, StepAside.OriginalArtifactToken) == true`; `IsBack(new[]{"A"}, ...) == false`
  - **Cecil, real members:**
    - in `EquipmentSlot.OnEquipmentExecuted(EquipmentLocation&, EquipmentIndex)`, the `ldsfld onServerEquipmentActivatedDetailed` comes before the first load of field `fireEquipmentResult` that leads to `equipmentIndexToTransformInto`
    - `EquipmentActivatedDetailedDelegate.Invoke` takes `(EquipmentSlot, EquipmentIndex, EquipmentLocation&)`
    - `EquipmentSlot` has a private field `fireEquipmentResult` of type `EquipmentSlot/FireEquipmentResult`, which has a field `equipmentIndexToTransformInto`
    - `Run.onPlayerFirstCreatedServer` is an event of `Action<Run, PlayerCharacterMasterController>`
    - `EquipmentState.empty` exists, and so does `Inventory.SetEquipment(EquipmentState&, EquipmentLocation&)`
    - `RunArtifactManager.IsArtifactEnabled(ArtifactDef)` exists
    - `ArtifactDef.cachedName` has a setter
    - TinkersSatchel.dll's module base builds name tokens as `longIdentifier.ToUpper() + "_" + name.ToUpper() + "_NAME"`, and artifacts add `"_RENDERED"` (it's enough to find both string literals in the method that sets `nameToken`)

- [ ] **Step 2: Run `tools\run_tests.ps1`.** Expected: FAIL in `artifact`.

- [ ] **Step 3: Implement `Rules.ShouldEmpty`, `Rules.Description` and `StepAside.IsBack`.**
  - `ShouldEmpty` is `active && isPlayer && !transforms`.
  - `Description` uses `1 + extraSlots`, with the singular "slot" when that's 1.

- [ ] **Step 4: Implement `Reconfiguration.Register()` and `Reconfiguration.Hook()`.**
  - **The artifact:**
    - `ArtifactDef` with `cachedName` `TKREVArtifactReconfig`
    - tokens `TKREV_ARTIFACT_RECONFIG_NAME` = "Artifact of Reconfiguration" and `TKREV_ARTIFACT_RECONFIG_DESC` = `Rules.Description(Cfg.ExtraSlots)`, both through `LanguageAPI.Add`
    - icons from `Art.Sprite(AssetPaths.ArtifactOn/Off)`
    - registered with `ContentAddition.AddArtifactDef`
    - log `Artifact of Reconfiguration: registered (the lobby's artifact toggle turns it on)`
  - **Step aside:** when `ArtifactCatalog.availability` is ready, check the names of every artifact def against `StepAside.OriginalArtifactToken`. If his original is back, set the stepped-aside flag and log `Artifact of Reconfiguration: TinkersSatchel's own version is back; ours stays off`.
  - **Run start:** on `Run.onPlayerFirstCreatedServer`, if `IsActive` and the player has a master, call `ExtraSlots.Grant(master.inventory, Cfg.ExtraSlots)`. With `DebugLog` on, log `Reconfiguration: gave <n> extra slots to a player`.
  - **On use:** subscribe a method with the exact delegate signature to `EquipmentSlot.onServerEquipmentActivatedDetailed`.
    - `isPlayer`: the slot's body has a master whose `playerCharacterMasterController` is set. Use Unity null checks.
    - `transforms`: `AccessTools.FieldRefAccess<EquipmentSlot, EquipmentSlot.FireEquipmentResult>("fireEquipmentResult")(slot).equipmentIndexToTransformInto.HasValue`.
    - When `Rules.ShouldEmpty(IsActive, isPlayer, transforms)`, call `slot.inventory.SetEquipment(in EquipmentState.empty, in location)`.

- [ ] **Step 5: Run `tools\run_tests.ps1`.** Expected: 0 fail.

- [ ] **Step 6: Commit** `Artifact of Reconfiguration: extra slots and used-up equipment`.

### Task 5: Artifact of Reconfiguration: extra equipment barrels each stage

**Files:**
- Modify: `src/Rules.cs`, `src/Reconfiguration.cs`, `tests/revivetest/Program.cs` (mode `barrels`)

**Interfaces:**
- Consumes: `Reconfiguration.IsActive`, `AssetPaths.EquipmentBarrelCard/EquipmentMultishopCard`, `TinkersRevivedPlugin.Cfg`.
- Produces:
  - `Rules.ShouldSpawnExtras(bool active, bool hasDirector, bool hasGroundNodes) : bool`
  - `Rules.ExtraSpawnCount(int participants, int perPlayer) : int`
  - `Rules.IsMultishop(float roll, float chance) : bool`
  - `Rules.NeedsManualScale(bool isMoney, bool autoScales) : bool`

- [ ] **Step 1: Write the failing tests** (mode `barrels`):
  - `ShouldSpawnExtras(true, true, true) == true`
  - `ShouldSpawnExtras(true, false, true) == false` and `ShouldSpawnExtras(true, true, false) == false` (Review Focus 3)
  - `ShouldSpawnExtras(false, true, true) == false` (Review Focus 4)
  - `ExtraSpawnCount(2, 3) == 6`, `ExtraSpawnCount(0, 3) == 0`, `ExtraSpawnCount(2, -1) == 0`
  - `IsMultishop(0.1f, 0.2f) == true`, `IsMultishop(0.5f, 0.2f) == false`, `IsMultishop(0f, 0f) == false`
  - `NeedsManualScale(true, false) == true`, `NeedsManualScale(true, true) == false`, `NeedsManualScale(false, false) == false`
  - **Cecil, real members:**
    - `SceneDirector.onPostPopulateSceneServer` is an event of `Action<SceneDirector>`
    - `DirectorSpawnRequest(SpawnCard, DirectorPlacementRule, Xoroshiro128Plus)` exists
    - `DirectorCore.TrySpawnObject(DirectorSpawnRequest)` exists
    - `Run.stageRng` is a public field
    - `Run.GetDifficultyScaledCost(int)` exists
    - `PurchaseInteraction` has `costType`, `cost`, `automaticallyScaleCostWithDifficulty` and the `Networkcost` property
    - `SceneInfo.groundNodes` is a property

- [ ] **Step 2: Run `tools\run_tests.ps1`.** Expected: FAIL in `barrels`.

- [ ] **Step 3: Implement the four rules.**
  - `ExtraSpawnCount` is `Math.Max(0, participants) * Math.Max(0, perPlayer)`.
  - `IsMultishop` is `roll < chance`.
  - `NeedsManualScale` is `isMoney && !autoScales`. The game already scales a price when `automaticallyScaleCostWithDifficulty` is set, so this keeps any price from being scaled twice. That's the spec's "scaled by difficulty" without the old code's double scaling.

- [ ] **Step 4: Implement the barrels, subscribed to `SceneDirector.onPostPopulateSceneServer`.**
  - Gate with `Rules.ShouldSpawnExtras(IsActive, DirectorCore.instance, SceneInfo.instance && SceneInfo.instance.groundNodes)`.
  - Load both spawn cards once through `Addressables.LoadAssetAsync<InteractableSpawnCard>(key).WaitForCompletion()`. If either is null, log `Reconfiguration: extra barrels not applied (spawn card missing)` once and stop.
  - Use one `new Xoroshiro128Plus(Run.instance.stageRng.nextUlong)` per stage. `SceneDirector.rng` is private now.
  - Spawn `Rules.ExtraSpawnCount(Run.instance.participatingPlayerCount, Cfg.ExtraEquipmentSpawns)` objects. Each one picks the multishop card when `Rules.IsMultishop(rng.nextNormalizedFloat, Cfg.MultishopChance)`, uses placement `Random`, and gets up to 10 `TrySpawnObject` tries.
  - On the spawned object's `PurchaseInteraction`, when `Rules.NeedsManualScale(costType == Money, automaticallyScaleCostWithDifficulty)`, set `Networkcost = Run.instance.GetDifficultyScaledCost(cost)`.
  - With `DebugLog` on, log `Reconfiguration: spawned <made> of <wanted> extra equipment interactables`.

- [ ] **Step 5: Run `tools\run_tests.ps1`.** Expected: 0 fail.

- [ ] **Step 6: Commit** `Artifact of Reconfiguration: extra equipment barrels`.

### Task 6: Test profile, install at game close, first live round

**Files:**
- Create: `tools/make_test_profile.ps1`, `tools/install_on_close.ps1`
- Modify: `TESTING.md`, `README.md`, `CHANGELOG.md`

**Interfaces:**
- Consumes: the built `bin\Release\netstandard2.1\TinkersRevived.dll`, `manifest.json`, `README.md`, `CHANGELOG.md`.
- Produces: profile `Revived Test`. `install_on_close.ps1 -ProfileName "Revived Test" [-DryRun]`, which logs to `dist\install.log` and ends with `RESULT ok` or `RESULT failed: <why>`.

- [ ] **Step 1: Write `make_test_profile.ps1 -From Default -To "Revived Test" [-DryRun]`.**
  - It refuses while `Risk of Rain 2` is running, and refuses inside the Claude package (same probe as the sister script).
  - It refuses if the target exists, unless `-Refresh` is passed. With `-Refresh`, it mirrors Default's `BepInEx\plugins`, `BepInEx\patchers`, `BepInEx\config` and `mods.yml`, but keeps `Mentalize-TinkersRevived`.
  - It copies with robocopy, skipping `BepInEx\LogOutput.log`, and logs to `dist\install.log`.
  - `-DryRun` prints what it would copy.

- [ ] **Step 2: Write `install_on_close.ps1`,** adapted from the sister script.
  - It copies the DLL plus manifest, README and CHANGELOG to `BepInEx\plugins\Mentalize-TinkersRevived`.
  - It refuses if the DLL is older than any `src\*.cs` or the csproj.
  - It refuses if `TinkersRevived.dll` is elsewhere in the profile, and refuses `-ProfileName Default` unless `-AllowDefault` is passed (step 1 never passes it).
  - It logs whether TinkersSatchel is installed in the profile.
  - It backs up any existing copy to `dist\backups\<time>`.

- [ ] **Step 3: Dry-run both scripts.** Run `make_test_profile.ps1 -DryRun` and `install_on_close.ps1 -ProfileName "Revived Test" -DryRun`. Expected: `RESULT dry run ok` from each (a missing `Revived Test` profile is fine for the install dry run, and it says so).

- [ ] **Step 4: Run `tools\run_tests.ps1`.** Expected: 0 fail. Record the totals in the PR.

- [ ] **Step 5: Commit, push, open the PR** `Tinkers Revived 0.1.0: foundation and Artifact of Reconfiguration` (`Refs` the artifact issue). Wait for his yes before merging.

- [ ] **Step 6: Make the profile and arm the install, with the game closed.** Run both through `Invoke-CimMethod Win32_Process Create`. Expected: `RESULT ok` twice in `dist\install.log`.

- [ ] **Step 7: Round 1 checklist issue and TESTING.md entry.** He plays solo on `Revived Test` with `DebugLog = true`.
  - **Startup log lines:** `Tinkers Revived 0.1.0 loaded`, `Art: TinkersSatchel bundle found`, `Extra equipment slots: applied`, `Artifact of Reconfiguration: registered ...`. No `not applied`, no `placeholder used`.
  - **Artifact on:**
    - The artifact shows his icon in the lobby.
    - He starts with 3 equipment sets: hold interact and press equipment to cycle.
    - Using an equipment empties that slot.
    - A transforming equipment (Trophy Hunter's Tricorn) transforms instead of vanishing.
    - An Equipment Drone keeps its equipment.
    - Each stage logs `spawned <n> of 3` and shows extra equipment barrels at normal prices.
  - **Artifact off (one run):** 1 equipment set, equipment recharges, no extra barrels.
  - **No errors** naming TinkersRevived in `LogOutput.log`.
