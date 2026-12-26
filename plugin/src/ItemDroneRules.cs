using System;
using System.Collections.Generic;
using System.Linq;

namespace TinkersRevived
{
    // Pure rules for Item Drone (TKREVItemDrone). No Unity types here, so revivetest can run every check directly.
    public static class ItemDroneRules
    {
        public const string ContextToken = "TKREV_ITEMDRONE_CONTEXT";
        public const int Tier1 = 0;
        public const int Tier2 = 1;
        public const int Tier3 = 2;
        public const int Lunar = 3;
        public const int Boss = 4;
        public const int NoTier = 5;
        public const int VoidTier1 = 6;
        public const int VoidTier2 = 7;
        public const int VoidTier3 = 8;
        public const int VoidBoss = 9;
        public const int Cursed = 11;
        public const int Hex = 13;

        // Matches design spec section 5: up to 5 white, 3 green, or 1 of any other allowed tier.
        public static int TakeCount(int owned, int tier)
        {
            if (owned <= 0) return 0;
            if (tier == Tier1) return Math.Min(owned, 5);
            if (tier == Tier2) return Math.Min(owned, 3);
            return 1;
        }

        public static bool IsAllowedTier(int tier) =>
            tier != Lunar && tier != VoidTier1 && tier != VoidTier2 && tier != VoidTier3 && tier != VoidBoss
            && tier != NoTier && tier != Cursed && tier != Hex;

        public static bool IsAllowedItem(
            int permanentCount,
            bool hidden,
            int tier,
            string itemName,
            bool isScrap,
            bool isCannotCopy,
            bool isConsumed,
            ISet<string> exclude)
        {
            if (permanentCount <= 0 || hidden || !IsAllowedTier(tier)) return false;
            if (string.IsNullOrEmpty(itemName) || itemName.StartsWith("TKREV", StringComparison.Ordinal)) return false;
            if (isScrap || isCannotCopy || isConsumed) return false;
            if (exclude != null && exclude.Contains(itemName)) return false;
            return true;
        }

        public static bool IsEligibleShareTarget(
            bool isPlayer,
            bool isPlayerMinion,
            bool shareWithMinions,
            bool sameTeam,
            bool hasInventory,
            float distanceSqr,
            float shareRangeSqr)
        {
            if (!sameTeam || !hasInventory || distanceSqr > shareRangeSqr) return false;
            return isPlayer || (shareWithMinions && isPlayerMinion);
        }

        // Safe set difference so callers never mutate the tracked share list while iterating forward over it.
        public static void ComputeShareDiff<T>(ICollection<T> current, ICollection<T> desired, List<T> toRemove, List<T> toAdd)
        {
            toRemove.Clear();
            toAdd.Clear();
            foreach (var item in current)
                if (!desired.Contains(item)) toRemove.Add(item);
            foreach (var item in desired)
                if (!current.Contains(item)) toAdd.Add(item);
        }

        public static string FeedLine(string itemName, int count) =>
            $"Item Drone: took {count}x {itemName}";

        public static string ReturnLine(int entryCount, bool droppedFallback) =>
            droppedFallback
                ? $"Item Drone: returned stored items ({entryCount} stack(s), some dropped for missing owner)"
                : $"Item Drone: returned {entryCount} stored stack(s) to owner(s)";
    }
}
