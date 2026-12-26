using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Engineer's Speedispenser (#38, off by default). The dispenser holds charges; taking the speed boost costs a full
    /// charge and is refused while the boost is still on. TinkersSatchel's author noted it should be possible to top the
    /// boost up from part of a charge. With this on, while the boost is on, using the dispenser costs only the used part of
    /// it, (15 - seconds left) / 15 of a charge, at least 0.1, and starts the boost over at 15 s.
    /// - GetInteractability: "already have" becomes available when the dispenser holds enough for the top-up.
    /// - GetContextString: the prompt says "Top up speed boost" then.
    /// - OnInteractionBegin: with the boost on, the top-up takes its part of a charge and restarts the boost.
    /// The host knows the seconds left (timed buffs live there) and works out the exact cost; another player's PC only knows
    /// the boost is on, so it offers the top-up from the 0.1 minimum. Patched at the first run start. The host's setting
    /// decides the cost; each PC's own setting decides whether its player sees the top-up prompt.
    /// </summary>
    public static class SpeedispenserTopUp
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public const string ModuleType = "ThinkInvisible.TinkersSatchel.EngiUtilitySpeedispenser", StateType = ModuleType + "+DispenserMainState",
            BuffProperty = "speedBuff", BodyType = "RoR2.CharacterBody", InteractabilityType = "RoR2.Interactability", Prompt = "Top up speed boost";
        public const float Duration = 15f, MinimumCost = 0.1f;

        static object module;
        static PropertyInfo speedBuff, energy;
        static FieldInfo energyComponent, timedBuffs, timedIndex, timedTimer, timedTotal;
        static Func<object, object> indexOf;
        static MethodInfo hasBuff, addTimedBuff, takeEnergy;
        static int conditionsNotMet = -1, available = -1, adjusted;
        static string misfit;
        static bool stopped;
        static readonly object[] one = new object[1], two = new object[2];
        /// <summary>The body of an interactor (left null in game, so Unity's GetComponent is used; set by the offline checks).</summary>
        internal static Func<object, object> BodyOf;
        static Type bodyType;
        public static int TopUps;

        public static void Apply(Harmony h, Assembly mod, Assembly game) =>
            FirstRunStart.Then(game, "Speedispenser top-up", () => Patch(h, mod, game));

        internal static void Patch(Harmony h, Assembly mod, Assembly game)
        {
            var state = mod?.GetType(StateType);
            var interact = state?.GetMethod("GetInteractability", Any | BindingFlags.DeclaredOnly);
            var context = state?.GetMethod("GetContextString", Any | BindingFlags.DeclaredOnly);
            var begin = state?.GetMethod("OnInteractionBegin", Any | BindingFlags.DeclaredOnly);
            module = mod == null ? null : BrokenDroneEffects.StaticInstance(mod.GetType(ModuleType));
            speedBuff = module?.GetType().GetProperty(BuffProperty, Any);
            string why = interact == null || context?.ReturnType != typeof(string) || begin == null || speedBuff == null || speedBuff.GetValue(module, null) == null
                ? "Speedispenser's dispenser isn't there or isn't the expected shape (TinkersSatchel changed?)" : Resolve(game, state, interact);
            if (why != null)
            {
                Preloader.Log.LogWarning($"Speedispenser top-up: {why}, not applied");
                return;
            }
            int before = adjusted;
            misfit = null;
            stopped = false;
            h.Patch(interact, transpiler: new HarmonyMethod(typeof(SpeedispenserTopUp).GetMethod(nameof(InteractTranspiler), BindingFlags.NonPublic | BindingFlags.Static)));
            if (adjusted == before)
            {
                h.Unpatch(interact, HarmonyPatchType.Transpiler, h.Id);
                Preloader.Log.LogWarning($"Speedispenser top-up: {misfit ?? "the dispenser's check didn't change"} (TinkersSatchel changed?), not applied");
                return;
            }
            h.Patch(context, postfix: new HarmonyMethod(typeof(SpeedispenserTopUp).GetMethod(nameof(ContextPostfix), BindingFlags.NonPublic | BindingFlags.Static)));
            h.Patch(begin, prefix: new HarmonyMethod(typeof(SpeedispenserTopUp).GetMethod(nameof(BeginPrefix), BindingFlags.NonPublic | BindingFlags.Static)));
            Preloader.Log.LogInfo("Speedispenser top-up: while the speed boost is on, the dispenser tops it up for the used part of a charge (at least 0.1)");
        }

        /// <summary>The game's members the top-up needs, or why they aren't there.</summary>
        internal static string Resolve(Assembly game, Type state, MethodInfo interact)
        {
            bodyType = game?.GetType(BodyType);
            var buffDef = speedBuff.PropertyType;
            var flags = game?.GetType(InteractabilityType);
            hasBuff = bodyType?.GetMethod("HasBuff", new[] { buffDef });
            addTimedBuff = bodyType?.GetMethod("AddTimedBuff", new[] { buffDef, typeof(float) });
            timedBuffs = bodyType?.GetField("timedBuffs", Any);
            var timed = bodyType?.GetNestedType("TimedBuff", Any);
            timedIndex = timed?.GetField("buffIndex");
            timedTimer = timed?.GetField("timer");
            timedTotal = timed?.GetField("totalDuration");
            // BuffDef.buffIndex is a property on game 1.5.1; a field is taken too.
            var indexProperty = buffDef.GetProperty("buffIndex", BindingFlags.Public | BindingFlags.Instance);
            var indexField = buffDef.GetField("buffIndex", BindingFlags.Public | BindingFlags.Instance);
            indexOf = indexProperty != null ? (b => indexProperty.GetValue(b, null)) : indexField != null ? (Func<object, object>)(b => indexField.GetValue(b)) : null;
            energyComponent = null;
            conditionsNotMet = available = -1;
            for (var t = state; t != null && energyComponent == null; t = t.BaseType) energyComponent = t.GetField("energyComponent", Any | BindingFlags.DeclaredOnly);
            energy = energyComponent?.FieldType.GetProperty("energy", Any);
            takeEnergy = energyComponent?.FieldType.GetMethod("TakeEnergy", new[] { typeof(float) });
            if (flags != null && flags.IsEnum && Enum.GetUnderlyingType(flags) == typeof(int) && Enum.IsDefined(flags, "ConditionsNotMet") && Enum.IsDefined(flags, "Available"))
            {
                conditionsNotMet = (int)Enum.Parse(flags, "ConditionsNotMet");
                available = (int)Enum.Parse(flags, "Available");
            }
            return hasBuff == null || addTimedBuff == null || timedBuffs == null || !typeof(IList).IsAssignableFrom(timedBuffs.FieldType) || timedIndex == null
                || timedTimer?.FieldType != typeof(float) || timedTotal?.FieldType != typeof(float) || indexOf == null || energy?.PropertyType != typeof(float)
                || takeEnergy == null || conditionsNotMet < 0 || interact.ReturnType != flags
                ? "the game's buffs or the dispenser's charges aren't the expected shape (the game changed?)" : null;
        }

        /// <summary>Before each return of the dispenser's GetInteractability: Adjust(result, this, activator). The result is
        /// the game's Interactability, an int on the IL stack.</summary>
        static IEnumerable<CodeInstruction> InteractTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var list = instructions.ToList();
            var rets = list.Select((ci, i) => ci.opcode == OpCodes.Ret ? i : -1).Where(i => i >= 0).ToList();
            if (rets.Count == 0) { misfit = "the dispenser's check has no return"; return list; }
            var adjust = typeof(SpeedispenserTopUp).GetMethod(nameof(Adjust));
            for (int k = rets.Count - 1; k >= 0; k--)
            {
                int at = rets[k];
                var first = new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(list[at]);
                list.InsertRange(at, new[] { first, new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Call, adjust) });
                // The result is under the two arguments; Adjust takes them in that order.
            }
            adjusted++;
            return list;
        }

        /// <summary>The dispenser's answer, with "conditions not met" turned into "available" when the activator has the
        /// boost and the dispenser holds enough for the top-up.</summary>
        public static int Adjust(int result, object state, object activator)
        {
            if (result != conditionsNotMet || stopped) return result;
            try { return Ready(state, (BodyOf ?? UnityBody)(activator), out _) ? available : result; }
            catch (Exception e) { Stop(e); return result; }
        }

        /// <summary>Whether the body has the boost and the dispenser holds the top-up's cost.</summary>
        internal static bool Ready(object state, object body, out float cost)
        {
            cost = 0f;
            if (body == null || state == null) return false;
            var buff = speedBuff.GetValue(module, null);
            one[0] = buff;
            try { if (!(bool)hasBuff.Invoke(body, one)) return false; }
            finally { one[0] = null; }
            cost = Cost(body, buff);
            var component = energyComponent.GetValue(state);
            return component != null && (float)energy.GetValue(component, null) >= cost;
        }

        /// <summary>(full - left) / full of a charge, at least MinimumCost, where left is the boost's seconds left and full its
        /// whole length (15 s unless something changed it). Where the seconds left aren't known (another player's PC), the
        /// minimum.</summary>
        internal static float Cost(object body, object buff)
        {
            var index = indexOf(buff);
            if (timedBuffs.GetValue(body) is IList list)
                foreach (var t in list)
                {
                    if (t == null || !Equals(timedIndex.GetValue(t), index)) continue;
                    float left = (float)timedTimer.GetValue(t), total = (float)timedTotal.GetValue(t);
                    return CostFor(left, total > 0f ? total : Duration);
                }
            return MinimumCost;
        }

        internal static float CostFor(float left, float total) => Math.Min(1f, Math.Max(MinimumCost, (total - left) / total));

        static void ContextPostfix(object __instance, object __0, ref string __result)
        {
            if (stopped) return;
            try { if (Ready(__instance, (BodyOf ?? UnityBody)(__0), out _)) __result = Prompt; }
            catch (Exception e) { Stop(e); }
        }

        /// <summary>With the boost on: take the top-up's cost and restart the boost at full length, instead of the full
        /// charge the dispenser takes (runs on the host, where interactions run).</summary>
        static bool BeginPrefix(object __instance, object __0)
        {
            if (stopped) return true;
            try
            {
                var body = (BodyOf ?? UnityBody)(__0);
                if (!Ready(__instance, body, out float cost)) return true;
                var component = energyComponent.GetValue(__instance);
                one[0] = cost;
                bool took;
                try { took = (bool)takeEnergy.Invoke(component, one); }
                finally { one[0] = null; }
                if (took)
                {
                    two[0] = speedBuff.GetValue(module, null);
                    two[1] = Duration;
                    try { addTimedBuff.Invoke(body, two); }
                    finally { two[0] = two[1] = null; }
                    TopUps++;
                }
                return false;
            }
            catch (Exception e) { Stop(e); return true; }
        }

        static void Stop(Exception e)
        {
            if (stopped) return;
            stopped = true;
            Preloader.Log.LogWarning($"Speedispenser top-up: stopped: {Preloader.Innermost(e).Message} (said once); the dispenser works as before");
        }

        static object UnityBody(object activator)
        {
            var b = (activator as UnityEngine.Component)?.GetComponent(bodyType);
            return b ? b : null;
        }
    }
}
