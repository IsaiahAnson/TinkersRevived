using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MonoMod.RuntimeDetour.HookGen;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// When a game update changes a method, MonoMod refuses an old On.* hook for it ("Parameter ... of hook for X doesn't
    /// match", "Return type of hook for X doesn't match"), or a hook type the mod was built against no longer exists. The
    /// error comes out of the mod's own setup and stops everything after it. In our pack TinkersSatchel 6.0.1 hit three on
    /// game 1.5.1: Module.SetupModuleClass's language hook (first, in its Awake, so nothing else of the mod loaded), Timelost
    /// Rum's item link and Unstable Bomb's zone hook.
    ///
    /// Only hooks whose method lives in TinkersSatchel's assembly are touched. For those, the add goes through a try with
    /// an exception filter: these errors are logged once and the hook is skipped, anything else is not caught at all, so
    /// its stack trace stays intact. Removing a hook whose add was skipped ("Stack empty") is ignored the same way. Every
    /// other mod's hooks pass straight through.
    /// </summary>
    public static class OutdatedHookGuard
    {
        static Assembly owner;
        static bool skip;
        static Action languageHookRejected;
        static bool languageHandled;
        [ThreadStatic] static int depth;   // our own call into the original passes straight through
        static readonly HashSet<string> reported = new HashSet<string>();
        public static int SkippedAdds, IgnoredRemoves;

        /// <summary>Raised after a TinkersSatchel hook is skipped (target, hook) and after removing a skipped hook is ignored,
        /// so a replacement for that hook can switch on and off with its item (RemovedHooks: Unstable Bomb).</summary>
        public static event Action<MethodBase, Delegate> HookSkipped, RemoveIgnored;

        static void Raise(Action<MethodBase, Delegate> ev, MethodBase target, Delegate hook)
        {
            try { ev?.Invoke(target, hook); }
            catch (Exception e) { Preloader.Log.LogError("Outdated hooks: a listener threw: " + e); }
        }

        public static MethodInfo Target(string name) =>
            typeof(HookEndpointManager).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .First(m => m.Name == name && !m.IsGenericMethodDefinition && m.GetParameters().Length == 2
                    && m.GetParameters()[0].ParameterType == typeof(MethodBase) && m.GetParameters()[1].ParameterType == typeof(Delegate));

        /// <param name="skipOutdated">skip hooks that don't match the game (SkipOutdatedHooks)</param>
        /// <param name="onLanguageHook">run once when TinkersSatchel's language hook can't fit the game's method (ItemTextRefresh)</param>
        public static void Apply(Harmony h, Assembly mod, bool skipOutdated, Action onLanguageHook)
        {
            owner = mod;
            skip = skipOutdated;
            languageHookRejected = onLanguageHook;
            var names = skipOutdated ? new[] { "Add", "Modify", "Remove", "Unmodify" } : new[] { "Add" };
            var done = new List<MethodInfo>();
            try
            {
                foreach (var name in names)
                {
                    var target = Target(name);
                    done.Add(target);
                    h.Patch(target, prefix: new HarmonyMethod(typeof(OutdatedHookGuard).GetMethod(name + "Prefix", BindingFlags.NonPublic | BindingFlags.Static)));
                }
            }
            catch
            {
                foreach (var m in done)
                    try { h.Unpatch(m, HarmonyPatchType.Prefix, h.Id); } catch { }
                throw;
            }
            Preloader.Log.LogInfo(skipOutdated
                ? "Outdated hooks: a TinkersSatchel hook that doesn't match this game version is skipped and logged, so its setup keeps going"
                : "Outdated hooks: watching for TinkersSatchel's language hook only (SkipOutdatedHooks is off or left to CompatShield)");
        }

        static bool Owned(Delegate hook)
        {
            try { return hook != null && owner != null && hook.Method.DeclaringType?.Assembly == owner; }
            catch { return false; }
        }

        static bool AddPrefix(MethodBase __0, Delegate __1)
        {
            if (depth > 0 || !Owned(__1)) return true;
            if (languageHookRejected != null && !languageHandled && IsLanguageTarget(__0) && !ShapeFits(__0, __1))
            {
                languageHandled = true;
                try { languageHookRejected(); }
                catch (Exception e) { Preloader.Log.LogError("Item text: not applied: " + e); }
            }
            if (!skip) return true;
            depth++;
            try { HookEndpointManager.Add(__0, __1); }
            catch (Exception e) when (IsOutdated(e)) { SkippedAdds++; Report("Skipped a hook that doesn't match this game version", __0, __1, Preloader.Innermost(e).Message); Raise(HookSkipped, __0, __1); }
            finally { depth--; }
            return false;
        }

        static bool ModifyPrefix(MethodBase __0, Delegate __1)
        {
            if (depth > 0 || !Owned(__1)) return true;
            depth++;
            try { HookEndpointManager.Modify(__0, __1); }
            catch (Exception e) when (IsOutdated(e)) { SkippedAdds++; Report("Skipped an IL hook that doesn't match this game version", __0, __1, Preloader.Innermost(e).Message); }
            finally { depth--; }
            return false;
        }

        static bool RemovePrefix(MethodBase __0, Delegate __1)
        {
            if (depth > 0 || !Owned(__1)) return true;
            depth++;
            try { HookEndpointManager.Remove(__0, __1); }
            catch (InvalidOperationException e) when (IsNeverAdded(e)) { IgnoredRemoves++; Report("Ignored removing a hook that was skipped", __0, __1, null); Raise(RemoveIgnored, __0, __1); }
            finally { depth--; }
            return false;
        }

        static bool UnmodifyPrefix(MethodBase __0, Delegate __1)
        {
            if (depth > 0 || !Owned(__1)) return true;
            depth++;
            try { HookEndpointManager.Unmodify(__0, __1); }
            catch (InvalidOperationException e) when (IsNeverAdded(e)) { IgnoredRemoves++; Report("Ignored removing an IL hook that was skipped", __0, __1, null); }
            finally { depth--; }
            return false;
        }

        /// <summary>The errors MonoMod raises for a hook written against an older game. Errors raised in OnAdd handlers
        /// arrive wrapped in TargetInvocationException.</summary>
        public static bool IsOutdated(Exception e)
        {
            if (e is InvalidOperationException && e.Message != null && e.Message.Contains("of hook for") && e.Message.Contains("doesn't match"))
                return true;
            var inner = Preloader.Innermost(e);
            return inner is TypeLoadException && inner.Message != null
                && (inner.Message.Contains("expected class 'orig_") || inner.Message.Contains("expected class 'hook_"));
        }

        public static bool IsNeverAdded(Exception e) => e is InvalidOperationException && e.Message != null && e.Message.StartsWith("Stack empty");

        public static bool IsLanguageTarget(MethodBase m) => m != null && m.Name == "SetCurrentLanguage" && m.DeclaringType?.FullName == "RoR2.Language";

        /// <summary>
        /// An On.* hook takes orig, then self for an instance method, then the method's parameters. TinkersSatchel's language
        /// hook takes (orig, string); the game's method is now (string, bool), so it can never attach.
        /// </summary>
        public static bool ShapeFits(MethodBase target, Delegate hook)
        {
            try
            {
                var hp = hook.Method.GetParameters();
                var tp = target.GetParameters();
                if (hp.Length != tp.Length + 1 + (target.IsStatic ? 0 : 1)) return false;
                for (int i = 0; i < tp.Length; i++)
                    if (hp[hp.Length - tp.Length + i].ParameterType.FullName != tp[i].ParameterType.FullName) return false;
                return true;
            }
            catch
            {
                return false;   // a type in the hook's signature no longer loads: it can't attach either
            }
        }

        static void Report(string what, MethodBase target, Delegate hook, string detail)
        {
            string from;
            try { from = $"{hook.Method.DeclaringType?.Name}.{hook.Method.Name}"; }
            catch { from = "?"; }
            string to = target == null ? "?" : $"{target.DeclaringType?.FullName}.{target.Name}";
            if (reported.Add($"{what}|{from}|{to}"))
                Preloader.Log.LogWarning($"{what}: {from} -> {to}" + (detail != null ? $" ({detail})" : ""));
        }

        internal static void ResetForTest(Assembly newOwner, bool skipOutdated, Action onLanguageHook)
        {
            owner = newOwner;
            skip = skipOutdated;
            languageHookRejected = onLanguageHook;
            languageHandled = false;
            reported.Clear();
            SkippedAdds = IgnoredRemoves = 0;
        }
    }
}
