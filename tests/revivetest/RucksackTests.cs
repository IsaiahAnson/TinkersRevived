// Scavenger's Rucksack: the pure rules (RucksackRules), then the game facts they rely on, read from the real RoR2.dll,
// then the shape of the built plugin.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TinkersRevived;
using Cecil = Mono.Cecil;
using Cil = Mono.Cecil.Cil;

namespace ReviveTest
{
    public static partial class Program
    {
        static void RucksackMode()
        {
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

            // ---------- the item: step aside, the built plugin ----------
            Check("StepAside.OriginalRucksackName is TKSATExtraEquipment", StepAside.OriginalRucksackName == "TKSATExtraEquipment");
            var rucksackItem = File.Exists(ShippedDll) ? Read(ShippedDll).MainModule.GetType("TinkersRevived.RucksackItem") : null;
            Check("built plugin has TinkersRevived.RucksackItem", rucksackItem != null);
            foreach (var name in new[] { "OnCatalogReady", "OnRuleBook" })
                Check($"RucksackItem.{name} catches its own errors", rucksackItem?.Methods.FirstOrDefault(m => m.Name == name)?.Body.HasExceptionHandlers == true);
            Check("RucksackItem.OnRuleBook calls ItemMask.Remove", CodeOf(rucksackItem, "OnRuleBook")
                .Any(i => CalledName(i) == "Remove" && (i.Operand as Cecil.MethodReference)?.DeclaringType.FullName == "RoR2.ItemMask"));
            var extraSlots = File.Exists(ShippedDll) ? Read(ShippedDll).MainModule.GetType("TinkersRevived.ExtraSlots") : null;
            Check("ExtraSlots.Count adds the Rucksack through RucksackRules.ExtraSets", CodeOf(extraSlots, "Count")
                .Any(i => CalledName(i) == "ExtraSets" && (i.Operand as Cecil.MethodReference)?.DeclaringType.Name == "RucksackRules"));
            Check("ExtraSlots.Count reads RucksackItem.IsOn", CodeOf(extraSlots, "Count")
                .Any(i => CalledName(i) == "get_IsOn" && (i.Operand as Cecil.MethodReference)?.DeclaringType.Name == "RucksackItem"));

            // The backpack drop (Task 4)
            var onRollItem = rucksackItem?.Methods.FirstOrDefault(m => m.Name == "OnRollItem");
            Check("RucksackItem.OnRollItem exists", onRollItem != null);
            Check("RucksackItem.OnRollItem catches its own errors", onRollItem?.Body.HasExceptionHandlers == true);
            Check("Review Focus 5: RucksackItem.OnRollItem checks NetworkServer.active", CodeOf(rucksackItem, "OnRollItem").Any(IsServerCheck));
            Check("RucksackItem.OnRollItem calls PickupCatalog.FindPickupIndex", CodeOf(rucksackItem, "OnRollItem")
                .Any(i => CalledName(i) == "FindPickupIndex" && (i.Operand as Cecil.MethodReference)?.DeclaringType.FullName == "RoR2.PickupCatalog"));
            Check("RucksackItem.OnRollItem builds a UniquePickup", CodeOf(rucksackItem, "OnRollItem")
                .Any(i => i.OpCode == Cil.OpCodes.Newobj && (i.Operand as Cecil.MethodReference)?.DeclaringType.FullName == "RoR2.UniquePickup"));
            var hook = rucksackItem?.Methods.FirstOrDefault(m => m.Name == "Hook");
            foreach (var name in new[] { "RollItem", "currentPickup" })
                Check($"RucksackItem.Hook looks up \"{name}\" by name", hook != null && HasString(hook, name));

            // The Rummage (Task 5)
            bool CallsOn(string method, string callee, string declaringType) => CodeOf(rucksackItem, method)
                .Any(i => CalledName(i) == callee && (i.Operand as Cecil.MethodReference)?.DeclaringType.FullName == declaringType);
            var onUsed = rucksackItem?.Methods.FirstOrDefault(m => m.Name == "OnEquipmentUsed");
            Check("RucksackItem.OnEquipmentUsed exists", onUsed != null);
            Check("RucksackItem.OnEquipmentUsed catches its own errors", onUsed?.Body.HasExceptionHandlers == true);
            Check("Review Focus 5: RucksackItem.OnEquipmentUsed checks NetworkServer.active", CodeOf(rucksackItem, "OnEquipmentUsed").Any(IsServerCheck));
            Check("Review Focus 1: RucksackItem.OnEquipmentUsed never switches sets inside the game's use", onUsed != null
                && !CodeOf(rucksackItem, "OnEquipmentUsed").Any(i => CalledName(i) == "SetActiveEquipmentSet" || CalledName(i) == "TrySetActiveEquipmentLocation"));
            var process = rucksackItem?.Methods.FirstOrDefault(m => m.Name == "ProcessPending");
            Check("RucksackItem.ProcessPending exists", process != null);
            Check("RucksackItem.ProcessPending catches its own errors", process?.Body.HasExceptionHandlers == true);
            Check("Review Focus 5: RucksackItem.ProcessPending checks NetworkServer.active", CodeOf(rucksackItem, "ProcessPending").Any(IsServerCheck));
            foreach (var rule in new[] { "IsDue", "NeedsRummage", "NextChargedSet" })
                Check($"RucksackItem.ProcessPending calls RucksackRules.{rule}", CallsOn("ProcessPending", rule, "TinkersRevived.RucksackRules"));
            Check("RucksackItem.ProcessPending calls Inventory.SetActiveEquipmentSet", CallsOn("ProcessPending", "SetActiveEquipmentSet", "RoR2.Inventory"));
            Check("RucksackItem.ProcessPending reads Inventory.activeEquipmentLocation", CallsOn("ProcessPending", "get_activeEquipmentLocation", "RoR2.Inventory"));
            Check("Review Focus 2: RucksackItem.ProcessPending never calls TrySetActiveEquipmentLocation (it would move the active slot)", process != null
                && !CodeOf(rucksackItem, "ProcessPending").Any(i => CalledName(i) == "TrySetActiveEquipmentLocation"));
            Check("RucksackItem never gives or takes items", rucksackItem != null && !AllMethods(rucksackItem).Where(m => m.HasBody)
                .SelectMany(m => m.Body.Instructions).Any(i => CalledName(i)?.StartsWith("GiveItem") == true || CalledName(i)?.StartsWith("RemoveItem") == true));

            // ---------- game facts (RoR2.dll) ----------
            if (!File.Exists(RoR2Dll)) { Skip("RoR2.dll not found: " + RoR2Dll); return; }
            var itemTag = FindType(RoR2Dll, "RoR2.ItemTag");
            foreach (var tag in new[] { "Utility", "EquipmentRelated", "WorldUnique" })
                Check("ItemTag has " + tag, ConstOf(itemTag, tag) is int);
            var run = FindType(RoR2Dll, "RoR2.Run");
            var buildDrops = run?.Methods.FirstOrDefault(m => m.Name == "BuildDropTable")?.Body.Instructions.ToList();
            Check("Run.BuildDropTable loads ItemTag.WorldUnique, then calls ItemDef.DoesNotContainTag (WorldUnique stays out of drop lists)",
                ConstOf(itemTag, "WorldUnique") is int worldUnique && buildDrops != null && buildDrops.Select((ins, k) => (ins, k)).Any(p =>
                    LdcValue(p.ins) == worldUnique && buildDrops.Skip(p.k + 1).Take(2).Any(n => CalledName(n) == "DoesNotContainTag"
                        && (n.Operand as Cecil.MethodReference)?.DeclaringType.FullName == "RoR2.ItemDef")));
            var inventory = FindType(RoR2Dll, "RoR2.Inventory");
            Check("Inventory.MyFixedUpdate calls RefreshInventoryStateServer (set counts follow item changes within a tick)",
                inventory?.Methods.FirstOrDefault(m => m.Name == "MyFixedUpdate")?.Body.Instructions.Any(i => CalledName(i) == "RefreshInventoryStateServer") == true);
            Check("Inventory.RefreshInventoryStateServer calls RecalculateEquipmentSetsServer",
                inventory?.Methods.FirstOrDefault(m => m.Name == "RefreshInventoryStateServer")?.Body.Instructions.Any(i => CalledName(i) == "RecalculateEquipmentSetsServer") == true);

            // The backpack drop (Task 4)
            var chest = FindType(RoR2Dll, "RoR2.ChestBehavior");
            Check("ChestBehavior.RollItem() is a public instance method with no parameters", chest?.Methods.Any(m => m.Name == "RollItem"
                && m.IsPublic && !m.IsStatic && m.Parameters.Count == 0) == true);
            Check("ChestBehavior.ItemDrop() is public", chest?.Methods.Any(m => m.Name == "ItemDrop" && m.IsPublic && m.Parameters.Count == 0) == true);
            var current = chest?.Properties.FirstOrDefault(p => p.Name == "currentPickup");
            Check("ChestBehavior.currentPickup is a UniquePickup with a public getter and a non-public setter",
                current?.PropertyType.FullName == "RoR2.UniquePickup" && current.GetMethod?.IsPublic == true
                && current.SetMethod != null && !current.SetMethod.IsPublic);
            var opening = FindType(RoR2Dll, "EntityStates.ScavBackpack.Opening")?.Methods.FirstOrDefault(m => m.Name == "FixedUpdate" && m.HasBody)?.Body.Instructions.ToList();
            int openActive = opening?.FindIndex(IsServerCheck) ?? -1;
            int openRoll = opening?.FindIndex(i => CalledName(i) == "RollItem" && (i.Operand as Cecil.MethodReference)?.DeclaringType.FullName == "RoR2.ChestBehavior") ?? -1;
            int openDrop = opening?.FindIndex(i => CalledName(i) == "ItemDrop" && (i.Operand as Cecil.MethodReference)?.DeclaringType.FullName == "RoR2.ChestBehavior") ?? -1;
            Check("ScavBackpack.Opening.FixedUpdate checks NetworkServer.active, then calls ChestBehavior.RollItem, then ItemDrop",
                openActive >= 0 && openRoll > openActive && openDrop > openRoll);
            Check("UniquePickup has a public constructor taking one PickupIndex", FindType(RoR2Dll, "RoR2.UniquePickup")?.Methods.Any(m => m.IsConstructor
                && !m.IsStatic && m.IsPublic && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "RoR2.PickupIndex") == true);
            Check("PickupCatalog.FindPickupIndex(ItemIndex) is public static", FindType(RoR2Dll, "RoR2.PickupCatalog")?.Methods.Any(m => m.Name == "FindPickupIndex"
                && m.IsPublic && m.IsStatic && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "RoR2.ItemIndex") == true);
            Check("Run.treasureRng is a public instance field", run?.Fields.Any(f => f.Name == "treasureRng" && f.IsPublic && !f.IsStatic) == true);

            // The Rummage (Task 5)
            var slot = FindType(RoR2Dll, "RoR2.EquipmentSlot");
            var executed = slot?.Methods.FirstOrDefault(m => m.Name == "OnEquipmentExecuted" && m.Parameters.Count == 2
                && TypeName(m.Parameters[0].ParameterType) == "RoR2.EquipmentLocation&" && m.Parameters[1].ParameterType.FullName == "RoR2.EquipmentIndex")?.Body.Instructions.ToList();
            int deduct = executed?.FindIndex(i => CalledName(i) == "DeductEquipmentCharges" && (i.Operand as Cecil.MethodReference)?.DeclaringType.FullName == "RoR2.Inventory") ?? -1;
            int fired = executed?.FindIndex(i => i.OpCode == Cil.OpCodes.Ldsfld && (i.Operand as Cecil.FieldReference)?.Name == "onServerEquipmentActivatedDetailed") ?? -1;
            int chaos = executed?.FindIndex(i => i.OpCode == Cil.OpCodes.Ldsfld && (i.Operand as Cecil.FieldReference)?.Name == "RandomEquipmentTrigger"
                && (i.Operand as Cecil.FieldReference)?.DeclaringType.FullName == "RoR2.DLC1Content/Items") ?? -1;
            Check("Review Focus 1: OnEquipmentExecuted spends the charge, fires the detailed event, then reads Bottled Chaos (so the rummage waits a tick)",
                deduct >= 0 && fired > deduct && chaos > fired);
            Check("RoR2Application.onFixedUpdate is a public static event of Action", FindType(RoR2Dll, "RoR2.RoR2Application")?.Events.Any(e =>
                e.Name == "onFixedUpdate" && e.AddMethod.IsStatic && e.AddMethod.IsPublic && e.EventType.FullName == "System.Action") == true);
            Check("Run.onRunDestroyGlobal is a public static event of Action<Run>", run?.Events.Any(e =>
                e.Name == "onRunDestroyGlobal" && e.AddMethod.IsStatic && e.AddMethod.IsPublic && e.EventType.FullName == "System.Action`1<RoR2.Run>") == true);
            var setActive = inventory?.Methods.FirstOrDefault(m => m.Name == "SetActiveEquipmentSet" && m.IsPublic && m.Parameters.Count == 1
                && m.Parameters[0].ParameterType.FullName == "System.Byte")?.Body.Instructions.ToList();
            int readsActive = setActive?.FindIndex(i => CalledName(i) == "get_activeEquipmentLocation") ?? -1;
            int trySet = setActive?.FindIndex(i => CalledName(i) == "TrySetActiveEquipmentLocation") ?? -1;
            Check("Review Focus 2: Inventory.SetActiveEquipmentSet(byte) is public and keeps the active slot (reads activeEquipmentLocation, then TrySetActiveEquipmentLocation)",
                readsActive >= 0 && trySet > readsActive);
            Check("Inventory.activeEquipmentLocation is an EquipmentLocation", inventory?.Properties.Any(p => p.Name == "activeEquipmentLocation"
                && p.PropertyType.FullName == "RoR2.EquipmentLocation") == true);
            Check("Inventory.accessibleEquipmentSetCount is a byte", inventory?.Properties.Any(p => p.Name == "accessibleEquipmentSetCount"
                && p.PropertyType.FullName == "System.Byte") == true);
            Check("Inventory.GetEquipment(in EquipmentLocation) returns an EquipmentState", inventory?.Methods.Any(m => m.Name == "GetEquipment" && m.Parameters.Count == 1
                && TypeName(m.Parameters[0].ParameterType) == "RoR2.EquipmentLocation&" && m.ReturnType.FullName == "RoR2.EquipmentState") == true);
            var location = FindType(RoR2Dll, "RoR2.EquipmentLocation");
            var slotField = location?.Fields.FirstOrDefault(f => f.Name == "slot" && f.IsPublic && !f.IsStatic);
            var setField = location?.Fields.FirstOrDefault(f => f.Name == "set" && f.IsPublic && !f.IsStatic);
            Check("EquipmentLocation has public slot and set fields of the same integer type", slotField != null && setField != null
                && slotField.FieldType.FullName == setField.FieldType.FullName
                && new[] { "System.Byte", "System.UInt16", "System.UInt32", "System.Int32" }.Contains(slotField.FieldType.FullName));
            Check("EquipmentLocation has op_Equality", location?.Methods.Any(m => m.Name == "op_Equality" && m.IsStatic) == true);
            var state = FindType(RoR2Dll, "RoR2.EquipmentState");
            Check("EquipmentState.equipmentIndex is an EquipmentIndex", state?.Fields.Any(f => f.Name == "equipmentIndex" && f.FieldType.FullName == "RoR2.EquipmentIndex") == true);
            Check("EquipmentState.charges is a byte", state?.Fields.Any(f => f.Name == "charges" && f.FieldType.FullName == "System.Byte") == true);
        }

        // The int an ldc.i4 instruction pushes, or null for anything else.
        static int? LdcValue(Cil.Instruction i)
        {
            var op = i.OpCode;
            if (op == Cil.OpCodes.Ldc_I4) return (int)i.Operand;
            if (op == Cil.OpCodes.Ldc_I4_S) return (sbyte)i.Operand;
            if (op == Cil.OpCodes.Ldc_I4_M1) return -1;
            var small = new[] { Cil.OpCodes.Ldc_I4_0, Cil.OpCodes.Ldc_I4_1, Cil.OpCodes.Ldc_I4_2, Cil.OpCodes.Ldc_I4_3, Cil.OpCodes.Ldc_I4_4,
                Cil.OpCodes.Ldc_I4_5, Cil.OpCodes.Ldc_I4_6, Cil.OpCodes.Ldc_I4_7, Cil.OpCodes.Ldc_I4_8 };
            int at = Array.IndexOf(small, op);
            return at >= 0 ? at : (int?)null;
        }
    }
}
