using System;
using System.Reflection;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Runs a patch once, at the first run start (Run.onRunStartGlobal), instead of while DLLs load. Patching a game method
    /// can run the static setup of the types it uses, and some of those call into Unity, which isn't safe during loading.
    /// Every PC raises the event, so a change that matters on each PC is in place on each one.
    /// </summary>
    internal static class FirstRunStart
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        public static bool Then(Assembly game, string who, Action patch)
        {
            var ev = game?.GetType("RoR2.Run")?.GetEvent("onRunStartGlobal", Any);
            if (ev == null)
            {
                Preloader.Log.LogWarning($"{who}: Run.onRunStartGlobal not found, not applied");
                return false;
            }
            var once = new Once { Who = who, Patch = patch };
            ev.AddEventHandler(null, Delegate.CreateDelegate(ev.EventHandlerType, once, typeof(Once).GetMethod(nameof(Once.Fire))));
            return true;
        }

        sealed class Once
        {
            public string Who;
            public Action Patch;
            bool done;

            public void Fire(object run)
            {
                if (done) return;
                done = true;
                try { Patch(); }
                catch (Exception e) { Preloader.Log.LogError($"{Who}: not applied: {e}"); }
            }
        }
    }
}
