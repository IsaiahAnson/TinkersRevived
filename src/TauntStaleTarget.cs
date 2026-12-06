using System;
using System.Reflection;
using HarmonyLib;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// TauntDebuffController.FixedUpdate, while its enemy is taunted, looks up the CharacterBody on the AI's current target
    /// and checks it against its taunt list. When that target's object is still alive but has no CharacterBody, the lookup
    /// is null and the list check throws on every physics tick. Before the tick runs, a taunted enemy whose target has no
    /// body gets that target cleared (the same Reset the tick itself uses), so the tick finds no target and goes on as usual.
    /// Untaunted enemies are left alone (CompatShield's version also cleared targets after a taunt ended). Like
    /// CompatShield's version, the patch waits for the first run start instead of patching while DLLs load.
    /// </summary>
    public static class TauntStaleTarget
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public const string ControllerType = "ThinkInvisible.TinkersSatchel.TauntDebuffController";

        static Harmony harmony;
        static Assembly mod, game;
        static bool tried, reportedClear, reportedError;
        static FieldInfo aiField;
        static PropertyInfo isTaunted, enemyProperty, gameObjectProperty;
        static MethodInfo resetMethod;
        static Type bodyType;
        public static int Cleared;

        /// <summary>Finds the CharacterBody on a target's GameObject; the harness swaps in a stand-in lookup.</summary>
        public static Func<object, Type, object> FindBody;

        public static void Apply(Harmony h, Assembly modAsm, Assembly gameAsm)
        {
            harmony = h;
            mod = modAsm;
            game = gameAsm;
            var ev = gameAsm?.GetType("RoR2.Run")?.GetEvent("onRunStartGlobal", Any);
            if (ev == null)
            {
                Preloader.Log.LogWarning("Taunt stale target: Run.onRunStartGlobal not found, not applied");
                return;
            }
            ev.AddEventHandler(null, Delegate.CreateDelegate(ev.EventHandlerType, typeof(TauntStaleTarget).GetMethod(nameof(OnRunStart), Any)));
        }

        static void OnRunStart(object _)
        {
            if (tried) return;
            tried = true;
            try
            {
                if (PatchNow(harmony, mod, game))
                    Preloader.Log.LogInfo("Taunt stale target: a taunted enemy whose target has no body gets that target cleared before TinkersSatchel's taunt tick");
                else
                    Preloader.Log.LogWarning("Taunt stale target: the taunt tick or the AI target isn't the expected shape (TinkersSatchel or the game changed?), not applied");
            }
            catch (Exception e)
            {
                Preloader.Log.LogError("Taunt stale target: not applied: " + e);
            }
        }

        /// <summary>Resolves the members and patches the tick. Public so the harness can run it on stand-ins.</summary>
        public static bool PatchNow(Harmony h, Assembly modAsm, Assembly gameAsm)
        {
            var t = modAsm?.GetType(ControllerType);
            var tick = t?.GetMethod("FixedUpdate", Any | BindingFlags.DeclaredOnly);
            aiField = t?.GetField("ai", Any);
            isTaunted = t?.GetProperty("isTaunted", Any);
            enemyProperty = gameAsm?.GetType("RoR2.CharacterAI.BaseAI")?.GetProperty("currentEnemy", Any);
            var target = enemyProperty?.PropertyType;
            resetMethod = target?.GetMethod("Reset", Any, null, Type.EmptyTypes, null);
            gameObjectProperty = target?.GetProperty("gameObject", Any);
            bodyType = gameAsm?.GetType("RoR2.CharacterBody");
            if (tick == null || aiField == null || isTaunted == null || enemyProperty == null || resetMethod == null || gameObjectProperty == null || bodyType == null)
                return false;
            h.Patch(tick, prefix: new HarmonyMethod(typeof(TauntStaleTarget).GetMethod(nameof(Prefix), BindingFlags.NonPublic | BindingFlags.Static)));
            return true;
        }

        static bool Prefix(object __instance)
        {
            try
            {
                ClearIfStale(__instance);
            }
            catch (Exception e)
            {
                if (!reportedError)
                {
                    reportedError = true;
                    Preloader.Log.LogWarning("Taunt stale target: couldn't check the target, the tick runs unchanged (logged once): " + Preloader.Innermost(e).Message);
                }
            }
            return true;   // the tick always runs: its timers, cleanup and taunt checks stay as they are
        }

        /// <summary>True when it cleared a target.</summary>
        public static bool ClearIfStale(object controller)
        {
            if (!Alive(controller) || !(bool)isTaunted.GetValue(controller, null)) return false;
            var ai = aiField.GetValue(controller);
            if (!Alive(ai)) return false;
            var enemy = enemyProperty.GetValue(ai, null);
            if (enemy == null) return false;
            var go = gameObjectProperty.GetValue(enemy, null);
            if (!Alive(go)) return false;
            if (Alive((FindBody ?? DefaultFindBody)(go, bodyType))) return false;
            resetMethod.Invoke(enemy, null);
            Cleared++;
            if (!reportedClear)
            {
                reportedClear = true;
                Preloader.Log.LogInfo("Taunt stale target: cleared a taunted enemy's target that had no body (logged once)");
            }
            return true;
        }

        static object DefaultFindBody(object go, Type body) =>
            go is UnityEngine.GameObject g ? g.GetComponent(body) : null;

        // Unity objects that were destroyed compare equal to null.
        static bool Alive(object x) => x != null && !x.Equals(null);

        internal static void ResetForTest() { tried = reportedClear = reportedError = false; Cleared = 0; }
    }
}
