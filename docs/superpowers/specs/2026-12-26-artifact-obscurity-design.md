# Artifact of Obscurity (`TKREVArtifactObscurity`): design draft

Status: **draft for approval (#10).** Nothing is built yet.

## Intent

ThinkInvis drafted `ArtifactObscurity` on a side branch in 2020 (~186 lines) and never merged it: while active, each run scrambles item names and looks so players identify items by picking them up and observing their effects. Per issue `#10`, it needs artifact icons (`on`/`off`) and a clean port to Risk of Rain 2 1.5.x without touching TinkersSatchel's files.

## Goals

- Register `TKREVArtifactObscurity` (`ArtifactDef`) on every PC so multiplayer lobbies always match (`NetworkCompatibility` unchanged).
- Scramble **display presentation only** — never mutate real `ItemIndex` grants, drops, loot tables, scrapper logic, recipes, or networked item IDs.
- Deterministic per-run shuffle seeded from the host's run seed (`Run.instance.seed`), so every player in the same multiplayer run sees the **same** scrambled disguise for each item (players can compare notes: "the 'Paul's Goat Hoof' actually gave me bleed!").
- Cleanly restore original names/descriptions/icons/pickup visuals when the run ends or the artifact is disabled.

## Non-goals / Anti-goals

- Do not scramble hidden items, `NoTier` counters (`TKREVGupCounter`, `TKREVExtraSlot`), scrap (`ScrapWhite`/`Green`/`Red`/`Yellow`), or quest/key items.
- Do not break item catalog indexing, `ItemAPI`, printers/scrappers (wait — decide below whether printer/shop UI shows the disguise or real item!).
- Do not mutate `ItemDef.nameToken` permanently across runs (use dynamic display interception or snapshot-and-restore on `Run.onRunStartGlobal` / `Run.onRunDestroyGlobal`, guarded against exceptions).
- Do not scramble equipment, lunar coins, or survivor skills in v1 unless explicitly requested.

## Proposed Mechanics (for approval)

- **Mapping (every PC, seeded from `Run.instance.seed`):**
  - On `Run.onRunStartGlobal` (when `RunArtifactManager.instance.IsArtifactEnabled(Def)`):
    - Group eligible visible items **within the same tier** (White ↔ White, Green ↔ Green, Red ↔ Red, Boss ↔ Boss, Void ↔ Void) so item rarity silhouettes still make sense and nobody mistakes a Red for a White (configurable option `ScrambleAcrossTiers = false`).
    - Run a Fisher-Yates shuffle per tier using a dedicated `Xoroshiro128Plus(run.seed ^ 0x4F425343UL)` so gameplay RNG streams are never disturbed.
    - Store `realItemIndex -> disguiseItemIndex` bijective map.
- **What gets disguised (presentation hooks, client-side + host-side from same seed):**
  - **Name & pickup/description text:** intercept `Language.GetString(token)` (or `ItemDef` token lookups inside `PickupDef`, `ItemInventoryDisplay`, `ItemNotification`, and `GenericPickupController` tooltip/inspect panels — verify exact 1.5.1 UI call sites before coding!). Replace with the disguise's name + `"???"` or the disguise's pickup line (`HideDescriptions = true` proposed default).
  - **Icons:** intercept `PickupDef.iconSprite` / `ItemIcon.SetItemIndex` display reads so top-bar HUD, tab screen, pickup popups, and choice pickers show the disguise's icon.
  - **World pickup models:** option `ScrambleModels = true` — swap `PickupDisplay.SetPickupIndex` display index visually to the disguise's model without changing the underlying `UniquePickup`.
- **Reveal on pickup (optional, recommended):**
  - Proposed `RevealAfterPickup = false` (pure obscurity all run, true to the 2020 branch) vs `true` (once picked up once in the run, reveals its true identity with a subtle `"Revealed!"` chat/notification line). Make this a host config toggle!
- **Icons (`on`/`off` sprites, needed before release):**
  - Option A: draw original `on`/`off` artifact icons (e.g., masked/question-mark cube in RoR2's artifact palette) shipped in `TinkersRevived`.
  - Option B: temporary tinted vanilla artifact silhouette for initial lab testing only.
- **Lobby / Step-aside:**
  - Always register `TKREVArtifactObscurity`; lobby artifact toggle turns it on/off.
  - Step aside if `TKSATArtifactObscurity` (or ThinkInvis's internal name) ever appears.

## Open Questions for Approval

1. **Tier scope:** scramble **within each tier** (White↔White, Green↔Green, etc.) or **across all tiers**?
2. **Reveal behavior:** stay obscured all run (`RevealAfterPickup = false`), or reveal each item once someone picks it up (`true`)?
3. **Printers & shops:** should printers/multishops also display the disguise (true mystery!) or show real items?
4. **World pickup models:** disguise 3D world models (`PickupDisplay`), or only HUD names/icons/descriptions?
5. **Icons:** commission/draw original `on`/`off` icons before testing, or start with a temporary placeholder?
