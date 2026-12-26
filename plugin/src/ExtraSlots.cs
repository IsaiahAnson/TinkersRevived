using System;
using System.Reflection;
using HarmonyLib;
using MonoMod.RuntimeDetour;
using R2API;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace TinkersRevived
{
    // A hidden item that gives extra equipment slots, counted next to the game's own Extra Equipment item by an
    // IL hook on Inventory.RecalculateEquipmentSetsServer (see SlotIL). The artifact grants it at run start.
    public static class ExtraSlots
    {
        public const string NameToken = "TKREV_EXTRASLOT_NAME";
        const string NotApplied = "Extra equipment slots: not applied (the game's slot count has changed)";

        public static ItemDef Def { get; private set; }
        public static bool Applied { get; private set; }
        static ILHook hook;

        public static void Register()
        {
            var def = ScriptableObject.CreateInstance<ItemDef>();
            def.name = "TKREVExtraSlot";
            def.nameToken = NameToken;
            def.hidden = true;
            def.canRemove = false;
            def.tags = new[]
            {
                ItemTag.CannotSteal, ItemTag.CannotCopy, ItemTag.CannotDuplicate, ItemTag.CannotTransform,
                ItemTag.CannotDisable, ItemTag.CannotShare, ItemTag.CannotMagnify,
            };
            // The tier setter looks the tier up in ItemTierCatalog, which isn't ready yet: set the stored value directly.
            AccessTools.FieldRefAccess<ItemDef, ItemTier>("deprecatedTier")(def) = ItemTier.NoTier;
            LanguageAPI.Add(NameToken, "Extra equipment slot");
            ItemAPI.Add(new CustomItem(def, new ItemDisplayRuleDict(null)));
            Def = def;
        }

        public static void Hook()
        {
            try
            {
                var target = typeof(Inventory).GetMethod("RecalculateEquipmentSetsServer",
                    BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
                if (target == null)
                {
                    Applied = false;
                    TinkersRevivedPlugin.Log.LogWarning(NotApplied);
                    return;
                }
                var addTotal = typeof(ExtraSlots).GetMethod(nameof(AddTotal));
                var addEffective = typeof(ExtraSlots).GetMethod(nameof(AddEffective));
                hook = new ILHook(target, il => Applied = SlotIL.Manipulate(il, addTotal, addEffective));
            }
            catch (Exception e)
            {
                Applied = false;
                TinkersRevivedPlugin.Log.LogWarning($"Extra equipment slots: not applied ({e.GetType().Name}: {e.Message})");
                return;
            }
            if (Applied) TinkersRevivedPlugin.Log.LogInfo("Extra equipment slots: applied");
            else TinkersRevivedPlugin.Log.LogWarning(NotApplied);
        }

        // Called from inside RecalculateEquipmentSetsServer: must never throw.
        public static int AddTotal(int vanilla, Inventory inventory) => Rules.AddSlots(vanilla, Count(inventory, total: true));
        public static int AddEffective(int vanilla, Inventory inventory) => Rules.AddSlots(vanilla, Count(inventory, total: false));

        // Our hidden counter (the artifact's slots) plus Scavenger's Rucksacks while the Rucksack is on.
        static int Count(Inventory inventory, bool total)
        {
            if (inventory == null) return 0;
            int counter = CountOf(inventory, Def, total);
            int rucksacks = CountOf(inventory, RucksackItem.Def, total);
            return RucksackRules.ExtraSets(counter, rucksacks, RucksackItem.IsOn);
        }

        static int CountOf(Inventory inventory, ItemDef def, bool total)
        {
            if (def == null || def.itemIndex == ItemIndex.None) return 0;
            return total ? inventory.GetItemCountTotal(def) : inventory.GetItemCountEffective(def);
        }

        // Server only. Always refreshes, so the slot count follows at once.
        public static void Grant(Inventory inventory, int count)
        {
            if (!NetworkServer.active || inventory == null) return;
            if (count > 0 && Def != null && Def.itemIndex != ItemIndex.None) inventory.GiveItemPermanent(Def.itemIndex, count);
            inventory.RefreshInventoryStateServer();
        }
    }
}
