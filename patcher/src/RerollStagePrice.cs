using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Quantum Recombobulator (#36, off by default). A reroll prices the new interactable at the run's current difficulty,
    /// so late in a stage it costs more than everything the stage spawned with (TinkersSatchel's author noted it should keep
    /// the stage's prices). With this on, a rerolled interactable is priced with the stage's entry difficulty
    /// (Stage.entryDifficultyCoefficient, the value the stage's own interactables were priced with):
    /// - the price TinkersSatchel sets after the reroll (its one Run.GetDifficultyScaledCost(int) call) goes through Price,
    /// - a rerolled multishop, which the game prices in MultiShopController.Start, is priced again right after Start, for
    ///   itself and its terminals. Only multishops TinkersSatchel flagged as rerolled are touched.
    /// Patched at the first run start. Host only: rerolls and prices run on the host, and the prices are synced.
    /// </summary>
    public static class RerollStagePrice
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public const string ItemType = "ThinkInvisible.TinkersSatchel.Recombobulator", Action = "PerformEquipmentAction",
            FlagType = "ThinkInvisible.TinkersSatchel.RecombobulatorFlag", RunType = "RoR2.Run", StageType = "RoR2.Stage",
            ShopType = "RoR2.MultiShopController", PurchaseType = "RoR2.PurchaseInteraction", Scaled = "GetDifficultyScaledCost";

        static MethodInfo scaledAt, scaledNow;
        static PropertyInfo runInstance, stageInstance, entryCoefficient;
        static FieldInfo baseCost, terminals;
        static PropertyInfo shopCost;
        static Type flag, purchase;
        static int replaced;
        static string misfit;
        static bool stopped;
        /// <summary>The flag lookup on a multishop (left null in game, so Unity's GetComponent is used; set by the offline checks).</summary>
        internal static Func<object, Type, object> FlagOf;
        /// <summary>The terminals' purchase components of a multishop (left null in game, so Unity is used; set by the offline checks).</summary>
        internal static Func<object, IEnumerable<object>> TerminalsOf;
        public static int Repriced;

        public static void Apply(Harmony h, Assembly mod, Assembly game) =>
            FirstRunStart.Then(game, "Recombobulator stage price", () => Patch(h, mod, game));

        internal static void Patch(Harmony h, Assembly mod, Assembly game)
        {
            var reroll = mod?.GetType(ItemType)?.GetMethod(Action, Any | BindingFlags.DeclaredOnly);
            flag = mod?.GetType(FlagType);
            string why = Resolve(game);
            if (reroll == null || flag == null)
                why = "Quantum Recombobulator's reroll isn't there or isn't the expected shape (TinkersSatchel changed?)";
            if (why != null)
            {
                Preloader.Log.LogWarning($"Recombobulator stage price: {why}, not applied");
                return;
            }
            int before = replaced;
            misfit = null;
            h.Patch(reroll, transpiler: new HarmonyMethod(typeof(RerollStagePrice).GetMethod(nameof(Transpiler), BindingFlags.NonPublic | BindingFlags.Static)));
            if (replaced == before)
            {
                h.Unpatch(reroll, HarmonyPatchType.Transpiler, h.Id);
                Preloader.Log.LogWarning($"Recombobulator stage price: {misfit ?? "the reroll didn't change"} (TinkersSatchel changed?), not applied");
                return;
            }
            var start = game.GetType(ShopType)?.GetMethod("Start", Any | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
            stopped = false;
            if (start != null)
                h.Patch(start, postfix: new HarmonyMethod(typeof(RerollStagePrice).GetMethod(nameof(ShopPostfix), BindingFlags.NonPublic | BindingFlags.Static)));
            Preloader.Log.LogInfo(start != null
                ? "Recombobulator stage price: a rerolled interactable or multishop is priced with the stage's entry difficulty, like the rest of the stage"
                : "Recombobulator stage price: a rerolled interactable is priced with the stage's entry difficulty; multishops aren't, because the game's multishop start isn't there");
        }

        /// <summary>The game's members the prices need, or why they aren't there.</summary>
        internal static string Resolve(Assembly game)
        {
            var run = game?.GetType(RunType);
            var stage = game?.GetType(StageType);
            var shop = game?.GetType(ShopType);
            purchase = game?.GetType(PurchaseType);
            scaledAt = run?.GetMethod(Scaled, BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(int), typeof(float) }, null);
            scaledNow = run?.GetMethod(Scaled, BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(int) }, null);
            runInstance = run?.GetProperty("instance", BindingFlags.Public | BindingFlags.Static);
            stageInstance = stage?.GetProperty("instance", BindingFlags.Public | BindingFlags.Static);
            entryCoefficient = stage?.GetProperty("entryDifficultyCoefficient", BindingFlags.Public | BindingFlags.Instance);
            baseCost = shop?.GetField("baseCost", Any);
            terminals = shop?.GetField("terminalGameObjects", Any);
            shopCost = shop?.GetProperty("Networkcost", Any);
            return scaledAt?.ReturnType != typeof(int) || scaledNow?.ReturnType != typeof(int) || runInstance == null || stageInstance == null
                || entryCoefficient?.PropertyType != typeof(float) || baseCost?.FieldType != typeof(int) || shopCost?.PropertyType != typeof(int)
                || terminals == null || purchase?.GetProperty("Networkcost", Any)?.PropertyType != typeof(int)
                ? "the game's prices aren't the expected shape (the game changed?)" : null;
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var list = instructions.ToList();
            misfit = Misfit(list, out int at);
            if (misfit != null) return list;
            list[at] = new CodeInstruction(OpCodes.Call, typeof(RerollStagePrice).GetMethod(nameof(Price))).MoveLabelsFrom(list[at]);
            replaced++;
            return list;
        }

        /// <summary>Null when the reroll calls Run.GetDifficultyScaledCost(int) once; <paramref name="at"/> is that call.</summary>
        internal static string Misfit(List<CodeInstruction> list, out int at)
        {
            at = -1;
            var sites = new List<int>();
            for (int i = 0; i < list.Count; i++)
                if ((list[i].opcode == OpCodes.Callvirt || list[i].opcode == OpCodes.Call) && list[i].operand is MethodInfo m && m.Name == Scaled
                    && m.DeclaringType?.FullName == RunType && m.GetParameters().Length == 1)
                    sites.Add(i);
            if (sites.Count != 1) return $"the reroll prices with {Scaled} {sites.Count} times, expected 1";
            at = sites[0];
            return null;
        }

        /// <summary>The reroll's price: the base cost scaled by the stage's entry difficulty. With no stage (or a stage
        /// difficulty that isn't set yet) it falls back to the current difficulty, what TinkersSatchel did.</summary>
        public static int Price(object run, int cost)
        {
            float entry = EntryCoefficient();
            return entry > 0f ? (int)scaledAt.Invoke(run, new object[] { cost, entry }) : (int)scaledNow.Invoke(run, new object[] { cost });
        }

        static float EntryCoefficient()
        {
            var stage = stageInstance?.GetValue(null, null);
            return stage == null ? 0f : (float)entryCoefficient.GetValue(stage, null);
        }

        /// <summary>After the game's MultiShopController.Start: a multishop TinkersSatchel flagged as rerolled gets the stage
        /// price, for itself and each terminal. The game prices it only on the host, and only the host flags it.</summary>
        static void ShopPostfix(object __instance)
        {
            if (stopped || __instance == null) return;
            try
            {
                if ((FlagOf ?? UnityComponent)(__instance, flag) == null) return;
                var run = runInstance.GetValue(null, null);
                if (run == null) return;
                int price = Price(run, (int)baseCost.GetValue(__instance));
                shopCost.SetValue(__instance, price, null);
                foreach (var terminal in (TerminalsOf ?? UnityTerminals)(__instance))
                    terminal?.GetType().GetProperty("Networkcost", Any)?.SetValue(terminal, price, null);
                Repriced++;
            }
            catch (Exception e)
            {
                stopped = true;
                Preloader.Log.LogWarning($"Recombobulator stage price: pricing a rerolled multishop stopped: {Preloader.Innermost(e).Message} (said once)");
            }
        }

        static object UnityComponent(object o, Type t)
        {
            var c = (o as UnityEngine.Component)?.GetComponent(t);
            return c ? c : null;
        }

        static IEnumerable<object> UnityTerminals(object shop)
        {
            if (!(terminals.GetValue(shop) is UnityEngine.GameObject[] all)) yield break;
            foreach (var go in all)
            {
                if (!go) continue;
                var p = go.GetComponent(purchase);
                if (p) yield return p;
            }
        }
    }
}
