using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MonoMod.RuntimeDetour.HookGen;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// CompatShield (the author's earlier, private patcher) made these same changes. Running both would patch the same
    /// methods twice, so this patch leaves each change to CompatShield while CompatShield's matching setting is on.
    /// Read when TinkersSatchel's DLL loads; every preloader patcher's Finish has run by then.
    /// </summary>
    public sealed class CompatShieldState
    {
        public const string AssemblyName = "CompatShield";
        public const string HarmonyId = "local.compatshield";

        public bool Present, TinkersSatchelFixes, ErrorLoopGuards, HeadsetCostFix, HookShield;

        public static CompatShieldState Read() =>
            From(AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => Preloader.NameOf(a) == AssemblyName), HookShieldPatched());

        /// <summary>
        /// A CompatShield build without TinkersSatchel code (a later split) counts as off for those parts. A build that has
        /// the code but not the expected setting field counts as on, its default.
        /// </summary>
        public static CompatShieldState From(Assembly cs, bool hookShieldPatched)
        {
            var s = new CompatShieldState { HookShield = hookShieldPatched };
            if (cs == null) return s;
            s.Present = true;
            var patcher = cs.GetType("CompatShield.CompatShieldPatcher");
            s.TinkersSatchelFixes = cs.GetType("CompatShield.TinkersAutoConfigFix") != null && Flag(patcher, "tinkersIsolationEnabled", true);
            s.ErrorLoopGuards = cs.GetType("CompatShield.TauntDebuffGuard") != null && Flag(patcher, "errorLoopGuards", true);
            s.HeadsetCostFix = cs.GetType("CompatShield.HeadsetCostFix") != null && Flag(patcher, "headsetCostFix", false);
            return s;
        }

        static bool Flag(Type patcher, string name, bool fallback)
        {
            var f = patcher?.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            return f != null && f.FieldType == typeof(bool) ? (bool)f.GetValue(null) : fallback;
        }

        /// <summary>CompatShield's outdated-hook guard is a finalizer on HookEndpointManager.Add under its Harmony id.</summary>
        public static bool HookShieldPatched()
        {
            try
            {
                var info = Harmony.GetPatchInfo(OutdatedHookGuard.Target("Add"));
                return info != null && info.Finalizers.Any(p => p.owner == HarmonyId);
            }
            catch
            {
                return false;
            }
        }
    }
}
