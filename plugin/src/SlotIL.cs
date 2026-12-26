using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;
using MonoMod.Cil;

namespace TinkersRevived
{
    // The IL edit behind the extra-slot hook, kept apart from ExtraSlots so the offline harness can run it on the
    // real RoR2.dll: no game types here, and names are matched as strings.
    // Inventory.RecalculateEquipmentSetsServer counts slots as 1 + GetItemCountTotal(DLC3Content.Items.ExtraEquipment),
    // and the same with GetItemCountEffective. After each of those two calls this adds ldarg.0 (the inventory) and a
    // call to addTotal or addEffective (int count, Inventory inventory) -> int. Any other shape: change nothing.
    public static class SlotIL
    {
        public static bool Manipulate(ILContext il, MethodBase addTotal, MethodBase addEffective)
        {
            Instruction total = null, effective = null;
            int totals = 0, effectives = 0;
            foreach (var ins in il.Instrs)
            {
                if (ins.OpCode != OpCodes.Call && ins.OpCode != OpCodes.Callvirt) continue;
                if (!(ins.Operand is MethodReference called) || called.DeclaringType?.Name != "Inventory") continue;
                if (!LoadsExtraEquipment(ins.Previous)) continue;
                if (called.Name == "GetItemCountTotal") { totals++; total = ins; }
                else if (called.Name == "GetItemCountEffective") { effectives++; effective = ins; }
            }
            if (totals != 1 || effectives != 1) return false;

            var cursor = new ILCursor(il);
            cursor.Goto(total, MoveType.After);
            cursor.Emit(OpCodes.Ldarg_0);
            cursor.Emit(OpCodes.Call, addTotal);
            cursor.Goto(effective, MoveType.After);
            cursor.Emit(OpCodes.Ldarg_0);
            cursor.Emit(OpCodes.Call, addEffective);
            return true;
        }

        static bool LoadsExtraEquipment(Instruction ins) =>
            ins != null && ins.OpCode == OpCodes.Ldsfld && ins.Operand is FieldReference field
            && field.Name == "ExtraEquipment" && field.DeclaringType?.Name == "Items";
    }
}
