using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Go-Faster Stripes on REX. TinkersSatchel's hook on DIRECTIVE: Disperse (Bramble Volley uses the same state) multiplies
    /// the skill's air and ground knockback distances by the item's boost. On game 1.5.x those two values only set how far
    /// REX launches itself, on the REX player's own PC; the push on enemies reads other values. The game turns a distance
    /// into a launch speed with a square root, so a boost of 2 gave 1.41 times the speed. Each of the two multiplies in the
    /// hook is done twice, so the distance grows by the boost squared and the launch speed by the boost itself: the formula
    /// in the item's config text (speed ~ base speed x (1 + BuffFrac x TreebotSonicBoomFrac x stacks)). The game's ground
    /// distance is 0, so a launch from the ground stays as it was. Patched at the first run start.
    /// </summary>
    public static class GoFasterRexLaunch
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public const string ItemType = "ThinkInvisible.TinkersSatchel.GoFaster", Handler = "FireSonicBoom_OnEnter",
            StateType = "EntityStates.Treebot.Weapon.FireSonicBoom";
        public static readonly string[] Fields = { "airKnockbackDistance", "groundKnockbackDistance" };
        static int changed;
        static string misfit;

        public static void Apply(Harmony h, Assembly mod, Assembly game) =>
            FirstRunStart.Then(game, "Go-Faster REX launch", () => Patch(h, mod));

        internal static void Patch(Harmony h, Assembly mod)
        {
            var m = mod.GetType(ItemType)?.GetMethod(Handler, Any);
            if (m == null || m.GetParameters().Length != 2)
            {
                Preloader.Log.LogWarning("Go-Faster REX launch: Go-Faster Stripes' REX hook isn't there or isn't the expected shape (TinkersSatchel changed?), not applied");
                return;
            }
            int before = changed;
            misfit = null;
            h.Patch(m, transpiler: new HarmonyMethod(typeof(GoFasterRexLaunch).GetMethod(nameof(Transpiler), BindingFlags.NonPublic | BindingFlags.Static)));
            if (changed - before != Fields.Length)
            {
                h.Unpatch(m, HarmonyPatchType.Transpiler, h.Id);
                Preloader.Log.LogWarning($"Go-Faster REX launch: {misfit ?? "the hook didn't change"} (TinkersSatchel changed?), not applied");
                return;
            }
            Preloader.Log.LogInfo("Go-Faster REX launch: Go-Faster Stripes grows REX's launch speed from DIRECTIVE: Disperse and Bramble Volley by its whole boost, not its square root");
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var list = instructions.ToList();
            misfit = Misfit(list, out var sites);
            if (misfit != null) return list;
            // Before each "stfld field", which stores field x boost: one more "ldloc boost; mul". From the end, so earlier
            // indexes stay right. New instructions carry no labels; jumps to the store still land on it.
            for (int i = sites.Count - 1; i >= 0; i--)
            {
                int s = sites[i];
                list.InsertRange(s, new[] { new CodeInstruction(list[s - 2].opcode, list[s - 2].operand), new CodeInstruction(OpCodes.Mul) });
            }
            changed += sites.Count;
            return list;
        }

        /// <summary>Null when each knockback field is stored once as "field x boost" (ldloc boost; mul; stfld field), with
        /// the same local as the boost both times, and <paramref name="sites"/> holds the stores in order; otherwise why not.</summary>
        internal static string Misfit(List<CodeInstruction> list, out List<int> sites)
        {
            sites = new List<int>();
            CodeInstruction boost = null;
            foreach (var name in Fields)
            {
                var at = Enumerable.Range(0, list.Count).Where(i => list[i].opcode == OpCodes.Stfld && list[i].operand is FieldInfo f
                    && f.Name == name && f.DeclaringType?.FullName == StateType).ToList();
                if (at.Count != 1) return $"the hook stores {name} {at.Count} times, expected 1";
                int s = at[0];
                if (s < 2 || list[s - 1].opcode != OpCodes.Mul || !RemovedHooks.IsLoadLocal(list[s - 2]))
                    return $"the hook doesn't store {name} as a multiply by a local value";
                if (boost != null && (boost.opcode != list[s - 2].opcode || !Equals(boost.operand, list[s - 2].operand)))
                    return "the hook multiplies the two knockback values by different locals";
                boost = list[s - 2];
                sites.Add(s);
            }
            sites.Sort();
            return null;
        }
    }
}
