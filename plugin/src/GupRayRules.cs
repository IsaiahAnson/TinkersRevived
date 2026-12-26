using System;

namespace TinkersRevived
{
    // Pure rules for Gup Ray (TKREVGupRay). No Unity types here, so revivetest can run every check directly.
    public static class GupRayRules
    {
        public const string Pickup = "Split enemies in two on hit, making weaker copies.";
        public static readonly string[] ExcludedSubstrings = { "Brother", "VoidRaidCrab", "ScavLunar" };

        public static string Description(float cooldownSeconds) =>
            $"Hitting an enemy splits it into 2 smaller, weaker copies with <style=cIsDamage>25% health and damage</style> "
            + $"and <style=cIsUtility>50% size and speed</style>, up to your stack count per enemy lineage. "
            + $"Recharges every <style=cIsUtility>{cooldownSeconds:0.#}s</style>. <style=cIsVoid>Corrupts all Shrink Rays</style>.";

        public static bool IsExcludedBody(string bodyName)
        {
            if (string.IsNullOrEmpty(bodyName)) return true;
            foreach (var part in ExcludedSubstrings)
                if (bodyName.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        public static bool CanSplit(
            bool isOn,
            int attackerGupRays,
            bool hasVictimMaster,
            bool hasVictimInventory,
            bool isSelf,
            string victimBodyName,
            int victimCounter,
            float now,
            float lastSplitAt,
            float cooldown,
            int livingMonsters,
            int splitLimit)
        {
            if (!isOn || attackerGupRays <= 0) return false;
            if (!hasVictimMaster || !hasVictimInventory || isSelf) return false;
            if (IsExcludedBody(victimBodyName)) return false;
            if (victimCounter >= attackerGupRays) return false;
            if (livingMonsters >= splitLimit) return false;
            if (!float.IsNaN(lastSplitAt) && now - lastSplitAt < cooldown) return false;
            return true;
        }

        public static float HealthDamageMultiplier(int counter) => counter <= 0 ? 1f : (float)Math.Pow(0.25, counter);

        public static float SpeedScaleMultiplier(int counter) => counter <= 0 ? 1f : (float)Math.Pow(0.5, counter);

        public static float CopyHealth(float origFraction, float newMaxHealth)
        {
            if (newMaxHealth <= 1f) return 1f;
            float clamped = origFraction < 0f ? 0f : origFraction > 1f ? 1f : origFraction;
            float scaled = clamped * newMaxHealth;
            return scaled < 1f ? 1f : scaled;
        }

        // Only despawn the original when at least one copy spawned and every boss group holding the original now holds all copies.
        public static bool SafeToRemoveOriginal(int copiesMade, bool inSquad, int copiesInAllSquads) =>
            copiesMade > 0 && (!inSquad || copiesInAllSquads == copiesMade);

        public static string SplitLine(string victimName, int newCounter, int copiesMade) =>
            $"Gup Ray: split {victimName} (counter {newCounter}) into {copiesMade} copies";
    }
}
