using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Go-Faster Stripes on survivors TinkersSatchel 6.0.1 leaves out. Huntress (#42): its handled list looks up Blink and
    /// Phase Blink by names game 1.5.x no longer uses, so both got the generic speed buff on top of their own boost; the
    /// real skill defs are added to the list. Seven newer survivors (#29): their utility skills only got the generic buff;
    /// each listed skill now moves its user by 1 + BuffFrac x frac x stacks (frac from the Go Faster section) and joins
    /// the handled list. Movement only. Patched at the first run start.
    /// </summary>
    public static class GoFasterBoosts
    {
        public static readonly string[] HuntressDefs = { "HuntressBodyBlink", "HuntressBodyMiniBlink" };
        internal static Dictionary<string, float> Fracs = Settings.Numbers.ToDictionary(n => n.key, n => n.value);

        public static void Apply(Harmony h, Assembly mod, Assembly game, bool huntress, bool survivors) =>
            FirstRunStart.Then(game, "Go Faster", () => Patch(h, mod, game, huntress, survivors));

        internal static void Patch(Harmony h, Assembly mod, Assembly game, bool huntress, bool survivors)
        {
            string why = GoFasterItem.Find(mod);
            if (why != null)
            {
                Preloader.Log.LogWarning($"Go Faster: {why} (TinkersSatchel changed?), not applied");
                return;
            }
            if (huntress)
            {
                var missing = new List<string>();
                int on = GoFasterItem.AddHandled(game, HuntressDefs, missing);
                if (missing.Count == 0) Preloader.Log.LogInfo("Go Faster: Huntress's Blink and Phase Blink count as handled, so they get only their own boost");
                else Preloader.Log.LogWarning($"Go Faster: Huntress skill(s) {string.Join(", ", missing)} not found ({on} handled), the rest applied");
            }
            if (survivors) SurvivorBoosts.Patch(h, game);
        }
    }
}
