# Chaotic Effigy (`TKREVChaoticEffigy`): design draft

Status: **draft for approval (#9).** Nothing is built yet. Requires **Mostly-Tame Mimic (`#2`)**, which is already implemented and enabled by default in `0.4.0`.

## Intent

TinkersSatchel pulled Chaotic Effigy in 2023 (commit `a477c3a`) before it was finished: it was a **Void Tier 1 (white)** item corrupting **Mostly-Tame Mimic** (`TKREVMimic`), where kills could raise a totem that lends nearby players temporary items. It never had an icon or lore. Per issue `#9`, `chaoticeffigytotem.prefab` still ships in TinkersSatchel 6.0.1's asset bundle (exact bundle path to confirm with `tools/check_assets.py` once `UnityPy` is available or at runtime).

## Goals

- Reintroduce Chaotic Effigy as a `TKREVChaoticEffigy` **VoidTier1** item that corrupts `TKREVMimic` via `ItemCatalog.SetItemRelationships` (same `newProviders` parameter pattern as `GupRayItem`).
- Built on RoR2 1.5.x's native **temporary item stacks** (`GiveItemTemp` / `RemoveItemTemp` or timed channeled stacks — check exact 1.5.1 API before coding) rather than legacy TILER2 `FakeInventory` / `ItemWard`.
- Host-authoritative spawning, duration, item rolls, and cleanup; respects every lag guard (hard totem cap per stage/team, throttled range checks, no per-frame inventory thrash).
- Own config section `[Chaotic Effigy]` with `Enabled = false` by default until tested solo and with a friend, plus tuning knobs below.

## Non-goals / Anti-goals

- Do not ship any TinkersSatchel asset or code. Reuse `chaoticeffigytotem.prefab` at runtime only; if missing, use a clean vanilla shrine/ward placeholder and log one warning.
- Do not copy banned items (`LockedItems`), `TKREV*` items, scrap, consumables, Lunar/Void items (unless explicitly opted in), or summon items (`MimicRules.DefaultExcludeText`).
- Never spawn unbounded totems or lend items to non-player minions by default (prevents lag and multiplayer desync).
- Never bypass `ItemCatalog.FindItemIndex("TKSATChaoticEffigy")` step-aside check.

## Proposed Mechanics (for approval)

- **Corruption link:** `TKREVMimic` → `TKREVChaoticEffigy` (`DLC1Content.ItemRelationshipTypes.ContagiousItem`). Only registered when `Mostly-Tame Mimic` is registered and `Chaotic Effigy` is enabled.
- **Trigger (host only):** on kill (`GlobalEventManager.onCharacterDeathServer`), roll `SpawnChance` (proposed default: `0.08`, unaffected by luck, configurable `0`–`1`) when killer holds at least 1 `TKREVChaoticEffigy`.
  - Respect per-team active cap `MaxActiveTotems` (proposed default: `3`) and per-killer cooldown `SpawnCooldown` (proposed default: `8 s`). If at cap, refresh or skip (recommend skip to avoid silent despawn popping).
- **Totem behavior:**
  - Spawns at victim's ground position (raycast snapped, skipped if airborne with no ground within `10 m`).
  - Lifetime: `Duration = 12 s` (+`4 s` per stack, capped at `30 s`).
  - Picks `1` random allowed item tier-weighted like Mimic (`White`/`Green`/`Red` weights, respecting `MimicExclude` plus `LockedItems`).
  - Grants `ItemsGranted = 1` (+`1` per extra stack) **channeled** or **temp** stacks (`GiveItemChanneled` / `RemoveItemChanneled`) to **players** within `Radius = 15 m`, checked every `0.5 s`. Using channeled stacks avoids cluttering scrap/printer pools and cleanly removes them on totem expiry, player exit, stage exit, or run end.
  - Visual indicator: subtle vanilla buff/ward ring scaled to `Radius` using a safe `TeamIndicator` / `BuffWard` style sphere (no missing-shader materials).
- **Icon & Lore (needed before release):**
  - Icon: currently none in TinkersSatchel. Option A: commission/draw a small original void-white totem icon shipped in `TinkersRevived` assets (matching project GPL-3.0). Option B: tint/recompose a clean vanilla shrine/idol icon temporarily while in testing.
  - Pickup text proposal: `"Kills may raise a totem that lends nearby allies a random temporary item. Corrupts all Mostly-Tame Mimics."`
  - Lore: original short draft once Mentalize approves the tone.

## Open Questions for Approval

1. **Stacking:** should extra stacks raise totem **duration** (`+4 s`), **items lent** (`+1`), **spawn chance**, or all three?
2. **Tier pool:** reuse Mimic's exact tier weights (`White`/`Green`/`Red`) and `MimicExclude`, or allow Boss/Void items too?
3. **Temp vs channeled:** confirm **channeled** (cannot be scrapped/printed, auto-removed when leaving the circle) vs true timed **temp** stacks.
4. **Icon:** draw an original void-white icon, or start with a placeholder vanilla icon for the first test round?
5. **Default enabled:** ship `Enabled = false` first until solo + friend rounds pass, then flip to `true` like Mimic/Rucksack/Gup Ray/Item Drone?
