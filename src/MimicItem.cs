using System;
using System.Collections.Generic;
using HarmonyLib;
using R2API;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace TinkersRevived
{
    // Mostly-Tame Mimic (TKREVMimic): registered on every PC whatever the switch says. The host's Enabled decides whether
    // it drops and whether held Mimics do anything; MimicCopier does the copying, on the host only.
    public static class MimicItem
    {
        public const string NameToken = "TKREV_MIMIC_NAME";
        public const string PickupToken = "TKREV_MIMIC_PICKUP";
        public const string DescToken = "TKREV_MIMIC_DESC";

        public static ItemDef Def { get; private set; }
        static bool steppedAside, reportedCatalogError, reportedRuleBookError, reportedInventoryError;

        public static bool IsOn => TinkersRevivedPlugin.Cfg.MimicEnabled && !steppedAside && Def != null && Def.itemIndex != ItemIndex.None;

        public static void Register()
        {
            var def = ScriptableObject.CreateInstance<ItemDef>();
            def.name = "TKREVMimic";
            def.nameToken = NameToken;
            def.pickupToken = PickupToken;
            def.descriptionToken = DescToken;
            def.canRemove = true;
            def.tags = new[] { ItemTag.Utility, ItemTag.CannotCopy };
            // The tier setter looks the tier up in ItemTierCatalog, which isn't ready yet: set the stored value directly.
            AccessTools.FieldRefAccess<ItemDef, ItemTier>("deprecatedTier")(def) = ItemTier.Tier1;
#pragma warning disable CS0618 // the pickup reads these when the Addressables references are empty
            def.pickupIconSprite = Art.Sprite(AssetPaths.MimicIcon);
            def.pickupModelPrefab = Art.Prefab(AssetPaths.MimicPrefab);
#pragma warning restore CS0618
            LanguageAPI.Add(NameToken, "Mostly-Tame Mimic");
            LanguageAPI.Add(PickupToken, MimicRules.Pickup);
            LanguageAPI.Add(DescToken, MimicRules.Description(TinkersRevivedPlugin.Cfg.MimicScrambleSeconds));
            if (ItemAPI.Add(new CustomItem(def, new ItemDisplayRuleDict(null))))
            {
                Def = def;
                TinkersRevivedPlugin.Log.LogInfo($"Mostly-Tame Mimic: registered (Enabled = {(TinkersRevivedPlugin.Cfg.MimicEnabled ? "true" : "false")} in this PC's config; the host's setting decides)");
            }
            else TinkersRevivedPlugin.Log.LogWarning("Mostly-Tame Mimic: not registered (R2API refused it)");
        }

        public static void Hook()
        {
            ItemCatalog.availability.CallWhenAvailable(OnCatalogReady);
            Run.onServerRunSetRuleBookGlobal += OnRuleBook;
            Inventory.onInventoryChangedGlobal += OnAnyInventoryChanged;
        }

        // Steps aside if TinkersSatchel's own Mimic is back, and names Exclude entries no item uses.
        static void OnCatalogReady()
        {
            try
            {
                if (ItemCatalog.FindItemIndex(StepAside.OriginalMimicName) != ItemIndex.None)
                {
                    steppedAside = true;
                    TinkersRevivedPlugin.Log.LogWarning("Mostly-Tame Mimic: TinkersSatchel's own version is back; ours stays off");
                }
                // Exclude matches names without regard to case, so this check does too.
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < ItemCatalog.itemCount; i++)
                {
                    var def = ItemCatalog.GetItemDef((ItemIndex)i);
                    if (def != null) names.Add(def.name);
                }
                var unknown = MimicRules.Unknown(MimicRules.ParseList(TinkersRevivedPlugin.Cfg.MimicExclude), names.Contains);
                if (unknown.Count > 0)
                    TinkersRevivedPlugin.Log.LogWarning("Mostly-Tame Mimic: Exclude names no item uses: " + string.Join(", ", unknown));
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
                if (TinkersRevivedPlugin.Cfg.DebugLog) TinkersRevivedPlugin.Log.LogInfo("Mostly-Tame Mimic: off, kept out of this run's drops");
            }
            catch (Exception e) { ReportOnce(ref reportedRuleBookError, "drop removal", e); }
        }

        // Host only: an inventory that now holds Mimics gets a copier, unless it has a working one already.
        // A copier that tore itself down this frame is disabled and on its way out, so it doesn't count.
        static void OnAnyInventoryChanged(Inventory inventory)
        {
            try
            {
                if (!NetworkServer.active || inventory == null || !IsOn || inventory.GetItemCountEffective(Def) <= 0) return;
                foreach (var existing in inventory.GetComponents<MimicCopier>())
                    if (existing.enabled) return;
                inventory.gameObject.AddComponent<MimicCopier>();
            }
            catch (Exception e) { ReportOnce(ref reportedInventoryError, "inventory check", e); }
        }

        static void ReportOnce(ref bool reported, string what, Exception e)
        {
            if (reported) return;
            reported = true;
            TinkersRevivedPlugin.Log.LogWarning($"Mostly-Tame Mimic: {what} failed; shown once: {e.GetType().Name}: {e.Message}");
        }
    }
}
