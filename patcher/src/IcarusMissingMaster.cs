using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// IcarusTracker's damage handler rolls the ignite chance with the attacker master's luck. A hit whose attacker has a
    /// body but no master (some summons and projectiles) throws there. Each read of CharacterMaster.luck in that handler
    /// is swapped for one that reads a missing master's luck as zero, which is the luck a roll with no master would use.
    /// </summary>
    public static class IcarusMissingMaster
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public const string TrackerType = "ThinkInvisible.TinkersSatchel.IcarusTracker", Handler = "GlobalEventManager_onServerDamageDealt";
        static PropertyInfo luck;
        static int replaced;

        public static void Apply(Harmony h, Assembly mod, Assembly game)
        {
            var m = mod.GetType(TrackerType)?.GetMethod(Handler, Any);
            luck = game?.GetType("RoR2.CharacterMaster")?.GetProperty("luck", Any);
            if (m == null || m.GetParameters().Length != 1 || luck == null)
            {
                Preloader.Log.LogWarning("Icarus missing master: the damage handler or CharacterMaster.luck isn't the expected shape (TinkersSatchel or the game changed?), not applied");
                return;
            }
            int before = replaced;
            h.Patch(m, transpiler: new HarmonyMethod(typeof(IcarusMissingMaster).GetMethod(nameof(Transpiler), BindingFlags.NonPublic | BindingFlags.Static)));
            if (replaced == before)
            {
                h.Unpatch(m, HarmonyPatchType.Transpiler, h.Id);
                Preloader.Log.LogWarning("Icarus missing master: the handler no longer reads CharacterMaster.luck (TinkersSatchel changed?), not applied");
                return;
            }
            Preloader.Log.LogInfo($"Icarus missing master: Icarus's ignite roll reads a missing attacker master's luck as zero ({replaced - before} read(s) changed)");
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var safe = typeof(IcarusMissingMaster).GetMethod(nameof(LuckOrZero));
            foreach (var ins in instructions)
            {
                if ((ins.opcode == OpCodes.Callvirt || ins.opcode == OpCodes.Call) && ins.operand is MethodInfo mi
                    && mi.Name == "get_luck" && mi.DeclaringType?.FullName == "RoR2.CharacterMaster")
                {
                    // stack: [master] -> float, same as the getter. Same instruction object, so labels stay attached.
                    ins.opcode = OpCodes.Call;
                    ins.operand = safe;
                    replaced++;
                }
                yield return ins;
            }
        }

        public static float LuckOrZero(object master)
        {
            if (master == null || master.Equals(null)) return 0f;
            return (float)luck.GetValue(master, null);
        }

        internal static void UseLuckForTest(PropertyInfo p) => luck = p;
    }
}
