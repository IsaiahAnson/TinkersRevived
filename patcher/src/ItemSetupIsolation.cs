using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// TinkersSatchel sets up its items in loops (Module.SetupAll_PluginAwake: SetupConfig, SetupAttributes, SetupBehavior
    /// for every item; SetupAll_PluginStart: SetupLate, Install), and the first item that throws stops the loop for every
    /// item after it. Each of those calls is swapped for a guarded one, so a failing step is logged and skipped and the
    /// loop carries on. The item's own override still runs: the call is made through reflection, which dispatches virtually.
    /// </summary>
    public static class ItemSetupIsolation
    {
        public const string ModuleType = "ThinkInvisible.TinkersSatchel.Module";
        static readonly Dictionary<MethodInfo, string> steps = new Dictionary<MethodInfo, string>();
        static readonly Dictionary<string, MethodInfo> byName = new Dictionary<string, MethodInfo>();
        static int replaced;
        public static int Skipped;

        public static void Apply(Harmony h, Assembly mod, string loopName, params string[] stepNames)
        {
            var module = mod.GetType(ModuleType);
            var loop = module?.GetMethod(loopName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            Apply(h, module, loop, stepNames);
        }

        public static void Apply(Harmony h, Type module, MethodInfo loop, params string[] stepNames)
        {
            if (module == null || loop == null)
            {
                Preloader.Log.LogWarning("Item setup isolation: setup loop not found (TinkersSatchel changed?), not applied");
                return;
            }
            int found = 0;
            foreach (var n in stepNames)
            {
                var m = module.GetMethod(n, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (m == null) continue;
                steps[m] = n;
                byName[n] = m;
                found++;
            }
            int before = replaced;
            h.Patch(loop, transpiler: new HarmonyMethod(typeof(ItemSetupIsolation).GetMethod(nameof(Transpiler), BindingFlags.NonPublic | BindingFlags.Static)));
            int guarded = replaced - before;
            if (guarded < stepNames.Length)
                Preloader.Log.LogWarning($"Item setup isolation: {loop.Name} has {guarded} of the {stepNames.Length} expected step calls guarded (TinkersSatchel changed?)");
            else
                Preloader.Log.LogInfo($"Item setup isolation: each item runs {loop.Name}'s steps on its own ({guarded} calls guarded)");
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var safe = typeof(ItemSetupIsolation).GetMethod(nameof(SafeCall));
            foreach (var ins in instructions)
            {
                if ((ins.opcode == OpCodes.Callvirt || ins.opcode == OpCodes.Call) && ins.operand is MethodInfo mi && steps.TryGetValue(mi, out var step))
                {
                    // stack before: [module]  ->  ldstr step; call SafeCall(object, string)
                    // The instruction itself is reused, so any labels or exception blocks on it stay attached.
                    ins.opcode = OpCodes.Ldstr;
                    ins.operand = step;
                    yield return ins;
                    yield return new CodeInstruction(OpCodes.Call, safe);
                    replaced++;
                    continue;
                }
                yield return ins;
            }
        }

        public static void SafeCall(object module, string step)
        {
            try
            {
                // Items whose Install or Uninstall uses a removed hook run their rebuilt steps instead (RemovedHookReplacements).
                if (ItemRebuild.TryRun(module, step)) return;
                byName[step].Invoke(module, null);
            }
            catch (Exception e)
            {
                Skipped++;
                var inner = e is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : e;
                Preloader.Log.LogWarning($"Item setup isolation: {module?.GetType().Name}.{step} threw and was skipped; the next items still load ({inner.GetType().Name}: {inner.Message})");
            }
        }
    }
}
