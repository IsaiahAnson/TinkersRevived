using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Lemurian's Claw (MonkeysPaw) pays a chest's cost itself and then runs the chest's two purchase events, but not the
    /// game's global purchase event, PurchaseInteraction.onPurchaseGlobalServer, which a normal purchase runs right after
    /// those two. Anything that listens for every purchase missed the Claw's. The global event now runs once, right after
    /// the chest's own two, with the same two values (the cost context and the results). A listener that throws is logged
    /// and the others still run, so the Claw's purchase goes on to open the chest. Patched at the first run start; the
    /// Claw's purchase runs on the host.
    /// </summary>
    public static class ClawPurchaseEvent
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public const string ClawType = "ThinkInvisible.TinkersSatchel.MonkeysPaw", Action = "PerformEquipmentAction",
            PurchaseType = "RoR2.PurchaseInteraction", ChestEvent = "onDetailedPurchaseServer", GlobalEvent = "onPurchaseGlobalServer";

        static FieldInfo global;
        static int inserted;
        static string misfit;
        static bool reported;
        public static int Raised, ListenerErrors;

        public static void Apply(Harmony h, Assembly mod, Assembly game) =>
            FirstRunStart.Then(game, "Claw purchase event", () => Patch(h, mod, game));

        internal static void Patch(Harmony h, Assembly mod, Assembly game)
        {
            var m = mod.GetType(ClawType)?.GetMethod(Action, Any);
            global = game.GetType(PurchaseType)?.GetField(GlobalEvent, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (m == null || global == null || !typeof(Delegate).IsAssignableFrom(global.FieldType) || global.FieldType.GetMethod("Invoke")?.GetParameters().Length != 2)
            {
                Preloader.Log.LogWarning("Claw purchase event: Lemurian's Claw's purchase or the game's global purchase event isn't the expected shape (TinkersSatchel or the game changed?), not applied");
                return;
            }
            int before = inserted;
            misfit = null;
            h.Patch(m, transpiler: new HarmonyMethod(typeof(ClawPurchaseEvent).GetMethod(nameof(Transpiler), BindingFlags.NonPublic | BindingFlags.Static)));
            if (inserted == before)
            {
                h.Unpatch(m, HarmonyPatchType.Transpiler, h.Id);
                Preloader.Log.LogWarning($"Claw purchase event: {misfit ?? "the purchase didn't change"} (TinkersSatchel changed?), not applied");
                return;
            }
            Preloader.Log.LogInfo("Claw purchase event: a chest bought with Lemurian's Claw runs the game's global purchase event, like a normal purchase");
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var list = instructions.ToList();
            misfit = Misfit(list, out int at);
            if (misfit != null) return list;
            list.InsertRange(at + 1, new[]
            {
                new CodeInstruction(list[at - 2].opcode, list[at - 2].operand),
                new CodeInstruction(list[at - 1].opcode, list[at - 1].operand),
                new CodeInstruction(OpCodes.Call, typeof(ClawPurchaseEvent).GetMethod(nameof(Raise))),
            });
            inserted++;
            return list;
        }

        /// <summary>Null when the purchase invokes the chest's onDetailedPurchaseServer once, with two local variables, and
        /// doesn't touch the global event itself; <paramref name="at"/> is that Invoke call. Otherwise why not.</summary>
        internal static string Misfit(List<CodeInstruction> list, out int at)
        {
            at = -1;
            if (list.Any(ci => ci.operand is MemberInfo mi && (mi.Name == GlobalEvent || mi.Name == "add_" + GlobalEvent || mi.Name == "remove_" + GlobalEvent)))
                return "the purchase already uses the global purchase event";
            var sites = new List<int>();
            for (int i = 3; i < list.Count; i++)
            {
                if ((list[i].opcode == OpCodes.Callvirt || list[i].opcode == OpCodes.Call) && list[i].operand is MethodInfo inv && inv.Name == "Invoke"
                    && inv.GetParameters().Length == 2 && list[i - 3].opcode == OpCodes.Ldfld && list[i - 3].operand is FieldInfo f
                    && f.Name == ChestEvent && f.DeclaringType?.FullName == PurchaseType)
                    sites.Add(i);
            }
            if (sites.Count != 1) return $"the purchase invokes {ChestEvent} {sites.Count} times, expected 1";
            int s = sites[0];
            if (!RemovedHooks.IsLoadLocal(list[s - 2]) || !RemovedHooks.IsLoadLocal(list[s - 1]))
                return $"the purchase doesn't pass {ChestEvent} two local variables";
            at = s;
            return null;
        }

        /// <summary>Runs PurchaseInteraction.onPurchaseGlobalServer(context, results), one listener at a time.</summary>
        public static void Raise(object context, object results)
        {
            Delegate d;
            try { d = global?.GetValue(null) as Delegate; }
            catch (Exception e) { Report("reading the event", e); return; }
            if (d == null) return;
            Raised++;
            foreach (var listener in d.GetInvocationList())
            {
                try { listener.DynamicInvoke(context, results); }
                catch (Exception e)
                {
                    ListenerErrors++;
                    Report($"the listener {listener.Method.DeclaringType?.FullName}.{listener.Method.Name}", e);
                }
            }
        }

        static void Report(string what, Exception e)
        {
            if (reported) return;
            reported = true;
            Preloader.Log.LogWarning($"Claw purchase event: {what} threw on a Claw purchase and was skipped (logged once): {Preloader.Innermost(e)}");
        }
    }
}
