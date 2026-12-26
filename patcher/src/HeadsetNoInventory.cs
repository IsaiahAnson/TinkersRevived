using System;
using System.Reflection;
using HarmonyLib;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Headset hooks CharacterBody.FixedUpdate for every body in the game. For a body with no inventory it has no item work
    /// to do, so this calls the game's own FixedUpdate directly and skips the item's part. Off by default: in CompatShield's
    /// review it saved no more than the check itself costs.
    /// </summary>
    public static class HeadsetNoInventory
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public const string HeadsetType = "ThinkInvisible.TinkersSatchel.Headset";
        static bool reported;
        public static int Skipped;

        public static void Apply(Harmony h, Assembly mod)
        {
            var m = mod.GetType(HeadsetType)?.GetMethod("CharacterBody_FixedUpdate", Any);
            var ps = m?.GetParameters();
            if (m == null || ps.Length != 2 || ps[1].ParameterType.FullName != "RoR2.CharacterBody")
            {
                Preloader.Log.LogWarning("Headset no inventory: the Headset body hook isn't the expected shape (TinkersSatchel changed?), not applied");
                return;
            }
            h.Patch(m, prefix: new HarmonyMethod(typeof(HeadsetNoInventory).GetMethod(nameof(Prefix), BindingFlags.NonPublic | BindingFlags.Static)));
            Preloader.Log.LogInfo("Headset no inventory: bodies with no inventory skip Headset's per-tick item work");
        }

        // orig and self are the hook's own arguments: (orig_FixedUpdate orig, CharacterBody self).
        static bool Prefix(Delegate __0, object __1)
        {
            object inventory;
            try
            {
                inventory = __1?.GetType().GetProperty("inventory", Any)?.GetValue(__1, null);
            }
            catch (Exception e)
            {
                Report("couldn't read the body's inventory, the hook runs unchanged: " + Preloader.Innermost(e).Message);
                return true;
            }
            if (inventory != null && !inventory.Equals(null))
                return true;
            Skipped++;
            try
            {
                __0.DynamicInvoke(__1);
            }
            catch (Exception e)
            {
                Report("the game's FixedUpdate threw: " + Preloader.Innermost(e));
            }
            return false;
        }

        static void Report(string what)
        {
            if (reported) return;
            reported = true;
            Preloader.Log.LogWarning("Headset no inventory: " + what + " (logged once)");
        }
    }
}
