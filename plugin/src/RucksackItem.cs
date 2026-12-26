using System;
using System.Collections.Generic;
using HarmonyLib;
using MonoMod.RuntimeDetour;
using R2API;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace TinkersRevived
{
    // Scavenger's Rucksack (TKREVRucksack): registered on every PC whatever the switch says. Each stack is one more
    // equipment set, counted in ExtraSlots' hook. The host's Enabled decides whether it drops and whether held ones count.
    public static class RucksackItem
    {
        public const string NameToken = "TKREV_RUCKSACK_NAME";
        public const string PickupToken = "TKREV_RUCKSACK_PICKUP";
        public const string DescToken = "TKREV_RUCKSACK_DESC";

        public static ItemDef Def { get; private set; }
        static bool steppedAside, reportedCatalogError, reportedRuleBookError, reportedDropError;
        static Hook rollItemHook; // keeps the RollItem detour alive
        static Action<ChestBehavior, UniquePickup> setPickup; // ChestBehavior.currentPickup's private setter
        static AccessTools.FieldRef<EquipmentSlot, EquipmentSlot.FireEquipmentResult> fireEquipmentResult;
        static bool reportedUseError, reportedRummageError;

        // A use that may have emptied its equipment, checked on a later tick (after Bottled Chaos and the rest of the use).
        struct Pending
        {
            public Inventory inventory;
            public EquipmentLocation location;
            public float queuedAt;
            public Pending(Inventory inventory, EquipmentLocation location, float queuedAt)
            {
                this.inventory = inventory;
                this.location = location;
                this.queuedAt = queuedAt;
            }
        }
        static readonly List<Pending> pending = new List<Pending>();

        public static bool IsOn => TinkersRevivedPlugin.Cfg.RucksackEnabled && !steppedAside && Def != null && Def.itemIndex != ItemIndex.None;

        public static void Register()
        {
            var def = ScriptableObject.CreateInstance<ItemDef>();
            def.name = "TKREVRucksack";
            def.nameToken = NameToken;
            def.pickupToken = PickupToken;
            def.descriptionToken = DescToken;
            def.canRemove = true;
            // WorldUnique keeps it out of the run's drop lists; it comes from Scavenger's backpacks only.
            def.tags = new[] { ItemTag.Utility, ItemTag.EquipmentRelated, ItemTag.WorldUnique };
            // The tier setter looks the tier up in ItemTierCatalog, which isn't ready yet: set the stored value directly.
            AccessTools.FieldRefAccess<ItemDef, ItemTier>("deprecatedTier")(def) = ItemTier.Boss;
#pragma warning disable CS0618 // the pickup reads these when the Addressables references are empty
            def.pickupIconSprite = Art.Sprite(AssetPaths.RucksackIcon);
            def.pickupModelPrefab = Art.Prefab(AssetPaths.RucksackPrefab);
#pragma warning restore CS0618
            LanguageAPI.Add(NameToken, "Scavenger's Rucksack");
            LanguageAPI.Add(PickupToken, RucksackRules.Pickup);
            LanguageAPI.Add(DescToken, RucksackRules.Description);
            if (ItemAPI.Add(new CustomItem(def, new ItemDisplayRuleDict(null))))
            {
                Def = def;
                TinkersRevivedPlugin.Log.LogInfo($"Scavenger's Rucksack: registered (Enabled = {(TinkersRevivedPlugin.Cfg.RucksackEnabled ? "true" : "false")} in this PC's config; the host's setting decides)");
            }
            else TinkersRevivedPlugin.Log.LogWarning("Scavenger's Rucksack: not registered (R2API refused it)");
        }

        public static void Hook()
        {
            ItemCatalog.availability.CallWhenAvailable(OnCatalogReady);
            Run.onServerRunSetRuleBookGlobal += OnRuleBook;
            try
            {
                // By name: RollItem is marked [Obsolete], and the setter is private.
                var rollItem = AccessTools.Method(typeof(ChestBehavior), "RollItem", Type.EmptyTypes)
                    ?? throw new MissingMethodException("ChestBehavior", "RollItem");
                var setter = AccessTools.PropertySetter(typeof(ChestBehavior), "currentPickup")
                    ?? throw new MissingMethodException("ChestBehavior", "set_currentPickup");
                setPickup = AccessTools.MethodDelegate<Action<ChestBehavior, UniquePickup>>(setter);
                rollItemHook = new Hook(rollItem, new Action<Action<ChestBehavior>, ChestBehavior>(OnRollItem));
                TinkersRevivedPlugin.Log.LogInfo("Scavenger's Rucksack: backpack drop applied");
            }
            catch (Exception e)
            {
                TinkersRevivedPlugin.Log.LogWarning($"Scavenger's Rucksack: backpack drop not applied ({e.GetType().Name}: {e.Message})");
            }
            Run.onRunDestroyGlobal += run => pending.Clear();
            try
            {
                fireEquipmentResult = AccessTools.FieldRefAccess<EquipmentSlot, EquipmentSlot.FireEquipmentResult>("fireEquipmentResult");
            }
            catch (Exception e)
            {
                TinkersRevivedPlugin.Log.LogWarning($"Scavenger's Rucksack: rummage not applied ({e.GetType().Name}: {e.Message})");
                return;
            }
            EquipmentSlot.onServerEquipmentActivatedDetailed += OnEquipmentUsed;
            RoR2Application.onFixedUpdate += ProcessPending;
            TinkersRevivedPlugin.Log.LogInfo("Scavenger's Rucksack: rummage applied");
        }

        // Host. Runs inside EquipmentSlot.OnEquipmentExecuted, after the charge is spent: a throw here would skip the rest
        // of the game's use, so nothing escapes. Only queues; switching sets here would move Bottled Chaos onto the new set.
        static void OnEquipmentUsed(EquipmentSlot slot, EquipmentIndex index, in EquipmentLocation location)
        {
            try
            {
                if (!NetworkServer.active || !IsOn || slot == null) return;
                var body = slot.characterBody;
                var inventory = body != null ? body.inventory : null;
                if (inventory == null) return;
                bool notARealUse = fireEquipmentResult(slot).dontActivateOnEquipmentUseEffects; // the Totem of Sacrifice's first press
                if (!RucksackRules.ShouldQueue(true, inventory.GetItemCountEffective(Def), notARealUse)) return;
                pending.Add(new Pending(inventory, location, Time.fixedTime));
            }
            catch (Exception e) { ReportRuntimeOnce(ref reportedUseError, "use check", e); }
        }

        // Host, every fixed tick. A queued use whose equipment ran dry (or is gone) while still the active one moves the
        // holder to the next set with a charged equipment, in the same slot. Nothing to switch to: it stays put.
        static void ProcessPending()
        {
            if (pending.Count == 0) return;
            try
            {
                if (!NetworkServer.active) { pending.Clear(); return; }
                float now = Time.fixedTime;
                for (int k = 0; k < pending.Count;)
                {
                    var entry = pending[k];
                    if (!RucksackRules.IsDue(entry.queuedAt, now)) { k++; continue; }
                    pending.RemoveAt(k);
                    var inv = entry.inventory;
                    if (inv == null) continue; // the holder is gone
                    var state = inv.GetEquipment(in entry.location);
                    var active = inv.activeEquipmentLocation;
                    bool stillActive = active == entry.location;
                    if (!RucksackRules.NeedsRummage(IsOn, inv.GetItemCountEffective(Def), stillActive,
                        state.equipmentIndex == EquipmentIndex.None, state.charges)) continue;
                    int sets = inv.accessibleEquipmentSetCount;
                    var ready = new List<bool>(sets);
                    for (uint s = 0; s < sets; s++)
                    {
                        var at = new EquipmentLocation { slot = entry.location.slot, set = s };
                        var there = inv.GetEquipment(in at);
                        ready.Add(there.equipmentIndex != EquipmentIndex.None && there.charges >= 1);
                    }
                    int next = RucksackRules.NextChargedSet((int)entry.location.set, ready);
                    if (next < 0) continue;
                    inv.SetActiveEquipmentSet((byte)next); // keeps the active slot
                    if (TinkersRevivedPlugin.Cfg.DebugLog)
                        TinkersRevivedPlugin.Log.LogInfo(RucksackRules.RummageLine(inv.gameObject.name, (int)entry.location.set, next, ready.Count));
                }
            }
            catch (Exception e)
            {
                pending.Clear();
                ReportRuntimeOnce(ref reportedRummageError, "rummage", e);
            }
        }

        // A Scavenger's backpack rolls its drop here (server, just before ItemDrop). On the host, with the Rucksack on,
        // each roll can become a Rucksack. Other chests never use up a roll.
        static void OnRollItem(Action<ChestBehavior> orig, ChestBehavior self)
        {
            orig(self);
            try
            {
                if (!NetworkServer.active || !IsOn || self == null || setPickup == null || !RucksackRules.IsScavBackpack(self.gameObject.name)) return;
                var rng = Run.instance?.treasureRng;
                if (rng == null || !RucksackRules.ShouldReplaceDrop(true, true, rng.nextNormalizedFloat, TinkersRevivedPlugin.Cfg.RucksackDropChance)) return;
                var pickup = PickupCatalog.FindPickupIndex(Def.itemIndex);
                if (pickup.Equals(PickupIndex.none)) return; // keep the rolled drop rather than drop nothing
                setPickup(self, new UniquePickup(pickup));
                if (TinkersRevivedPlugin.Cfg.DebugLog) TinkersRevivedPlugin.Log.LogInfo(RucksackRules.DropLine);
            }
            catch (Exception e) { ReportRuntimeOnce(ref reportedDropError, "backpack drop", e); }
        }

        // Steps aside if TinkersSatchel's own Rucksack is back.
        static void OnCatalogReady()
        {
            try
            {
                if (ItemCatalog.FindItemIndex(StepAside.OriginalRucksackName) == ItemIndex.None) return;
                steppedAside = true;
                TinkersRevivedPlugin.Log.LogWarning("Scavenger's Rucksack: TinkersSatchel's own version is back; ours stays off");
            }
            catch (Exception e) { ReportOnce(ref reportedCatalogError, "catalog check", e); }
        }

        // Host only (the game fires this under NetworkServer.active): an item that's off never drops.
        static void OnRuleBook(Run run, RuleBook ruleBook)
        {
            try
            {
                if (IsOn || run == null || run.availableItems == null || Def == null || Def.itemIndex == ItemIndex.None) return;
                run.availableItems.Remove(Def.itemIndex);
                if (TinkersRevivedPlugin.Cfg.DebugLog) TinkersRevivedPlugin.Log.LogInfo("Scavenger's Rucksack: off, kept out of this run's drops");
            }
            catch (Exception e) { ReportOnce(ref reportedRuleBookError, "drop removal", e); }
        }

        static void ReportOnce(ref bool reported, string what, Exception e)
        {
            if (reported) return;
            reported = true;
            TinkersRevivedPlugin.Log.LogWarning($"Scavenger's Rucksack: {what} failed; shown once: {e.GetType().Name}: {e.Message}");
        }

        // In-run errors: short prefix, like MimicCopier's. The game carries on as if the Rucksack did nothing.
        static void ReportRuntimeOnce(ref bool reported, string what, Exception e)
        {
            if (reported) return;
            reported = true;
            TinkersRevivedPlugin.Log.LogWarning($"Rucksack: {what} failed; shown once: {e.GetType().Name}: {e.Message}");
        }
    }
}
