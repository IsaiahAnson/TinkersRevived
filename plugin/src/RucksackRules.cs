using System;
using System.Collections.Generic;

namespace TinkersRevived
{
    /// <summary>
    /// Scavenger's Rucksack decisions with no game types, so the harness can test them: which object is a Scavenger's
    /// backpack, the drop roll, how many extra equipment sets a holder gets, when an equipment use needs a rummage, and
    /// which set it moves to.
    /// </summary>
    public static class RucksackRules
    {
        /// <summary>The object his 5.2.5 hook matched: the normal Scavenger's backpack, not the Twisted Scavenger's.</summary>
        public const string BackpackObjectName = "ScavBackpack(Clone)";

        public static bool IsScavBackpack(string objectName) => string.Equals(objectName, BackpackObjectName, StringComparison.Ordinal);

        /// <summary>A backpack drop becomes a Rucksack when the roll (0 to under 1) is under the chance.</summary>
        public static bool ShouldReplaceDrop(bool on, bool isBackpack, float roll, float chance) => on && isBackpack && roll < chance;

        /// <summary>Extra equipment sets: the artifact's hidden counter, plus one per Rucksack while the Rucksack is on.</summary>
        public static int ExtraSets(int counters, int rucksacks, bool rucksackOn) =>
            Math.Max(0, counters) + (rucksackOn ? Math.Max(0, rucksacks) : 0);

        /// <summary>An equipment use is checked a tick later when the Rucksack is on, the user holds one, and it was a real use.</summary>
        public static bool ShouldQueue(bool on, int rucksacks, bool notARealUse) => on && rucksacks > 0 && !notARealUse;

        /// <summary>A queued use is handled on a later physics tick, never the one it was queued in.</summary>
        public static bool IsDue(float queuedAt, float now) => now > queuedAt;

        /// <summary>Rummage when the used set is still the active one and its equipment is gone or out of charges.</summary>
        public static bool NeedsRummage(bool on, int rucksacks, bool stillActive, bool gone, int charges) =>
            on && rucksacks > 0 && stillActive && (gone || charges <= 0);

        /// <summary>
        /// The next ready set after <paramref name="current"/>, searching forward and wrapping, never current itself.
        /// A current outside the list searches every set from 0. Returns -1 when none is ready.
        /// </summary>
        public static int NextChargedSet(int current, IReadOnlyList<bool> ready)
        {
            int n = ready?.Count ?? 0;
            if (n == 0) return -1;
            if (current < 0 || current >= n)
            {
                for (int i = 0; i < n; i++)
                    if (ready[i]) return i;
                return -1;
            }
            for (int k = 1; k < n; k++)
            {
                int i = (current + k) % n;
                if (ready[i]) return i;
            }
            return -1;
        }

        public const string Pickup = "Hold an extra equipment. When yours runs dry, switch to a charged one.";

        public const string Description =
            "Gain <style=cIsUtility>+1</style> <style=cStack>(+1 per stack)</style> equipment set; switch sets with interact + equipment. " +
            "When your active equipment runs out of charges, you <style=cIsUtility>switch to the next set with a charged equipment</style>.";

        public const string DropLine = "Rucksack: a Scavenger backpack drop became a Scavenger's Rucksack";

        /// <summary>DebugLog line for one rummage; sets count from 1, as a player would.</summary>
        public static string RummageLine(string holder, int from, int to, int sets) =>
            $"Rucksack: {holder} switched from set {from + 1} to set {to + 1} of {sets}";
    }
}
