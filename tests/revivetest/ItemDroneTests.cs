using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TinkersRevived;

namespace ReviveTest
{
    public static partial class Program
    {
        static void ItemDroneMode()
        {
            Check("TakeCount: up to 5 white, 3 green, 1 red/boss, 0 if none",
                ItemDroneRules.TakeCount(0, ItemDroneRules.Tier1) == 0
                && ItemDroneRules.TakeCount(3, ItemDroneRules.Tier1) == 3
                && ItemDroneRules.TakeCount(9, ItemDroneRules.Tier1) == 5
                && ItemDroneRules.TakeCount(2, ItemDroneRules.Tier2) == 2
                && ItemDroneRules.TakeCount(7, ItemDroneRules.Tier2) == 3
                && ItemDroneRules.TakeCount(4, ItemDroneRules.Tier3) == 1
                && ItemDroneRules.TakeCount(4, ItemDroneRules.Boss) == 1);

            Check("IsAllowedTier blocks Lunar, Void, NoTier, Cursed, Hex and allows white/green/red/boss",
                ItemDroneRules.IsAllowedTier(ItemDroneRules.Tier1)
                && ItemDroneRules.IsAllowedTier(ItemDroneRules.Tier2)
                && ItemDroneRules.IsAllowedTier(ItemDroneRules.Tier3)
                && ItemDroneRules.IsAllowedTier(ItemDroneRules.Boss)
                && !ItemDroneRules.IsAllowedTier(ItemDroneRules.Lunar)
                && !ItemDroneRules.IsAllowedTier(ItemDroneRules.NoTier)
                && !ItemDroneRules.IsAllowedTier(ItemDroneRules.VoidTier1)
                && !ItemDroneRules.IsAllowedTier(ItemDroneRules.VoidTier2)
                && !ItemDroneRules.IsAllowedTier(ItemDroneRules.VoidTier3)
                && !ItemDroneRules.IsAllowedTier(ItemDroneRules.VoidBoss)
                && !ItemDroneRules.IsAllowedTier(ItemDroneRules.Cursed)
                && !ItemDroneRules.IsAllowedTier(ItemDroneRules.Hex));

            var ex = MimicRules.ParseList(MimicRules.DefaultExcludeText);
            Check("IsAllowedItem allows normal white Hoof and rejects scrap/consumed/summons/TKREV/exclude",
                ItemDroneRules.IsAllowedItem(2, false, ItemDroneRules.Tier1, "Hoof", false, false, false, ex)
                && !ItemDroneRules.IsAllowedItem(0, false, ItemDroneRules.Tier1, "Hoof", false, false, false, ex)
                && !ItemDroneRules.IsAllowedItem(2, true, ItemDroneRules.Tier1, "Hoof", false, false, false, ex)
                && !ItemDroneRules.IsAllowedItem(2, false, ItemDroneRules.Tier1, "ScrapWhite", true, false, false, ex)
                && !ItemDroneRules.IsAllowedItem(2, false, ItemDroneRules.Tier1, "Hoof", false, true, false, ex)
                && !ItemDroneRules.IsAllowedItem(2, false, ItemDroneRules.Tier1, "Hoof", false, false, true, ex)
                && !ItemDroneRules.IsAllowedItem(2, false, ItemDroneRules.Tier1, "TKREVMimic", false, false, false, ex)
                && !ItemDroneRules.IsAllowedItem(2, false, ItemDroneRules.Boss, "BeetleGland", false, false, false, ex));

            Check("IsEligibleShareTarget respects team, inventory, range, and ShareWithMinions",
                ItemDroneRules.IsEligibleShareTarget(true, false, false, true, true, 100f, 3600f)
                && !ItemDroneRules.IsEligibleShareTarget(true, false, false, true, true, 4000f, 3600f)
                && !ItemDroneRules.IsEligibleShareTarget(true, false, false, false, true, 100f, 3600f)
                && !ItemDroneRules.IsEligibleShareTarget(false, true, false, true, true, 100f, 3600f)
                && ItemDroneRules.IsEligibleShareTarget(false, true, true, true, true, 100f, 3600f));

            var cur = new List<string> { "a", "b", "c" };
            var des = new List<string> { "b", "d" };
            var rem = new List<string>();
            var add = new List<string>();
            ItemDroneRules.ComputeShareDiff(cur, des, rem, add);
            Check("ComputeShareDiff computes exact removals and additions safely",
                rem.SequenceEqual(new[] { "a", "c" }) && add.SequenceEqual(new[] { "d" }));
            Check("OriginalItemDroneBodyName is TKREV-unrelated TKSATItemDroneBody",
                StepAside.OriginalItemDroneBodyName == "TKSATItemDroneBody");

            var drone = File.Exists(ShippedDll) ? Read(ShippedDll).MainModule.GetType("TinkersRevived.ItemDrone") : null;
            Check("built plugin has TinkersRevived.ItemDrone", drone != null);
            foreach (var m in new[] { "Register", "OnCatalogReady", "OnCharacterDeath" })
                Check($"ItemDrone.{m} catches its own errors", drone?.Methods.FirstOrDefault(x => x.Name == m)?.Body.HasExceptionHandlers == true);
            var shareType = drone?.NestedTypes.FirstOrDefault(t => t.Name == "ItemDroneShareController");
            Check("ItemDroneShareController.SyncFromLedger activates isSharing and calls UpdateShare",
                shareType?.Methods.FirstOrDefault(x => x.Name == "SyncFromLedger")?.Body.Instructions
                    .Any(i => CalledName(i) == "set_isSharing_Safe") == true
                && shareType?.Methods.FirstOrDefault(x => x.Name == "SyncFromLedger")?.Body.Instructions
                    .Any(i => CalledName(i) == "UpdateShare") == true);
            Check("ItemDrone.TrySwapModel strips AimAnimator, HurtBox, and HealthComponent from cloned visual",
                drone?.Methods.FirstOrDefault(x => x.Name == "TrySwapModel")?.Body.Instructions
                    .Select(i => (i.Operand as Mono.Cecil.GenericInstanceMethod)?.GenericArguments.FirstOrDefault()?.Name)
                    .Intersect(new[] { "AimAnimator", "HurtBox", "HealthComponent" }).Count() == 3);

            if (!File.Exists(RoR2Dll)) { Skip("RoR2.dll not found"); return; }
            var dd = FindType(RoR2Dll, "RoR2.DroneDef");
            Check("DroneDef has canScrap, canCombine, canDrop, droneBrokenSpawnCard",
                dd?.Fields.Any(f => f.Name == "canScrap") == true
                && dd.Fields.Any(f => f.Name == "canCombine") == true
                && dd.Fields.Any(f => f.Name == "canDrop") == true
                && dd.Fields.Any(f => f.Name == "droneBrokenSpawnCard") == true);
            Check("DroneScrapperController reads DroneDef.canScrap",
                FindType(RoR2Dll, "RoR2.DroneScrapperController")?.Methods
                    .Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
                    .Any(i => (i.Operand as Mono.Cecil.FieldReference)?.Name == "canScrap") == true);
            var isc = FindType(RoR2Dll, "RoR2.Scripts.GameBehaviors.ItemShareController");
            Check("ItemShareController has virtual protected UpdateShare and protected _shareObjects",
                isc?.Methods.Any(m => m.Name == "UpdateShare" && m.IsVirtual && m.IsFamily) == true
                && isc.Fields.Any(f => f.Name == "_shareObjects" && f.IsFamily));
            Check("PickupPickerController has SetOptionsServer, onServerInteractionBegin, onUniquePickupSelected",
                FindType(RoR2Dll, "RoR2.PickupPickerController")?.Methods.Any(m => m.Name == "SetOptionsServer") == true
                && FindType(RoR2Dll, "RoR2.PickupPickerController")?.Fields.Any(f => f.Name == "onServerInteractionBegin") == true
                && FindType(RoR2Dll, "RoR2.PickupPickerController")?.Fields.Any(f => f.Name == "onUniquePickupSelected") == true);
        }
    }
}
