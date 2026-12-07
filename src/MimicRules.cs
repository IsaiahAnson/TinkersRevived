using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TinkersRevived
{
    // Mostly-Tame Mimic's tiers, as its pick weights see them. Void tiers fold into their base tier.
    public enum MimicTier { None, White, Green, Red, Boss, Lunar, Other }

    public readonly struct MimicWeights
    {
        readonly float white, green, red, boss, lunar, other;

        public MimicWeights(float white, float green, float red, float boss, float lunar, float other)
        {
            this.white = white; this.green = green; this.red = red; this.boss = boss; this.lunar = lunar; this.other = other;
        }

        public float For(MimicTier tier) => tier switch
        {
            MimicTier.White => white,
            MimicTier.Green => green,
            MimicTier.Red => red,
            MimicTier.Boss => boss,
            MimicTier.Lunar => lunar,
            MimicTier.Other => other,
            _ => 0f,
        };
    }

    public readonly struct MimicCandidate
    {
        public MimicCandidate(int item, MimicTier tier) { Item = item; Tier = tier; }
        public int Item { get; }
        public MimicTier Tier { get; }
    }

    public interface IRandomSource
    {
        float NextFloat();               // [0, 1)
        int NextInt(int maxExclusive);   // [0, maxExclusive)
    }

    // Pure decisions for Mostly-Tame Mimic, free of game types so the offline harness can test them.
    public static class MimicRules
    {
        static readonly MimicTier[] PickOrder = { MimicTier.White, MimicTier.Green, MimicTier.Red, MimicTier.Boss, MimicTier.Lunar, MimicTier.Other };

        // RoR2 ItemTier ints: Tier1 0, Tier2 1, Tier3 2, Lunar 3, Boss 4, NoTier 5, VoidTier1-3 6-8, VoidBoss 9.
        public static MimicTier TierOf(int itemTier) => itemTier switch
        {
            0 or 6 => MimicTier.White,
            1 or 7 => MimicTier.Green,
            2 or 8 => MimicTier.Red,
            3 => MimicTier.Lunar,
            4 or 9 => MimicTier.Boss,
            5 => MimicTier.None,
            _ => MimicTier.Other,
        };

        // "scrap" is true for either the Scrap or the PriorityScrap tag.
        public static bool IsEligible(int permanentCount, bool hidden, int itemTier, bool ours, bool scrap, bool cannotCopy, bool consumed, bool excluded) =>
            permanentCount > 0 && !hidden && TierOf(itemTier) != MimicTier.None && !ours && !scrap && !cannotCopy && !consumed && !excluded;

        // How many item types of one tier stay in the running: ceil(n * (1 - spikiness)), at least 1.
        // Rounded first so float noise (0.8f is 0.80000001) can't turn 2.0 into 1.9999999 or 2.0000001.
        public static int KeepCount(int typesInTier, float spikiness) =>
            Math.Max(1, (int)Math.Ceiling(Math.Round(typesInTier * (1.0 - spikiness), 4)));

        // One pick per Mimic stack. Groups by tier, keeps a random KeepCount types per tier, then rolls a tier by weight
        // and an item from that tier's kept list for each stack. Empty when nothing is eligible or every tier weighs 0.
        public static List<int> Pick(IReadOnlyList<MimicCandidate> eligible, int stacks, MimicWeights weights, float spikiness, IRandomSource rng)
        {
            var picks = new List<int>();
            if (eligible == null || stacks <= 0) return picks;
            var groups = new List<(float weight, List<int> kept)>();
            foreach (var tier in PickOrder)
            {
                float weight = weights.For(tier);
                if (!(weight > 0f)) continue;
                var items = eligible.Where(c => c.Tier == tier).Select(c => c.Item).ToList();
                if (items.Count == 0) continue;
                for (int i = items.Count - 1; i > 0; i--)
                {
                    int j = rng.NextInt(i + 1);
                    (items[i], items[j]) = (items[j], items[i]);
                }
                groups.Add((weight, items.Take(KeepCount(items.Count, spikiness)).ToList()));
            }
            if (groups.Count == 0) return picks;
            float total = groups.Sum(g => g.weight);
            for (int s = 0; s < stacks; s++)
            {
                float roll = rng.NextFloat() * total;
                var chosen = groups[groups.Count - 1];
                foreach (var g in groups)
                {
                    if (roll < g.weight) { chosen = g; break; }
                    roll -= g.weight;
                }
                picks.Add(chosen.kept[rng.NextInt(chosen.kept.Count)]);
            }
            return picks;
        }

        // What to change to go from the copies recorded to the new picks: item -> count delta, non-zero only.
        public static Dictionary<int, int> Diff(IReadOnlyDictionary<int, int> given, IReadOnlyList<int> picks)
        {
            var delta = new Dictionary<int, int>();
            if (given != null)
                foreach (var kv in given) delta[kv.Key] = -kv.Value;
            if (picks != null)
                foreach (var item in picks) delta[item] = (delta.TryGetValue(item, out var d) ? d : 0) + 1;
            return delta.Where(kv => kv.Value != 0).ToDictionary(kv => kv.Key, kv => kv.Value);
        }

        // Notes one change in the record of copies as it is made: item -> count, with no zero or negative entries.
        // A removal drops the whole recorded amount even when fewer stacks were left to take.
        public static void Record(IDictionary<int, int> given, int item, int delta)
        {
            int count = (given.TryGetValue(item, out var n) ? n : 0) + delta;
            if (count > 0) given[item] = count;
            else given.Remove(item);
        }

        // Removes at most what this Mimic recorded and what is still there as channeled stacks; never negative.
        public static int SafeRemoveCount(int recorded, int channeledNow) => Math.Max(0, Math.Min(recorded, channeledNow));

        // Never inside our own change (busy) and never with no Mimics; otherwise on the timer, a Mimic count change,
        // or a copied item the holder no longer owns.
        public static bool ShouldReshuffle(bool busy, bool timerDue, int lastMimics, int mimics, bool copiedItemGone) =>
            !busy && mimics > 0 && (timerDue || lastMimics != mimics || copiedItemGone);

        public static HashSet<string> ParseList(string list)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(list)) return set;
            foreach (var part in list.Split(','))
            {
                var name = part.Trim();
                if (name.Length > 0) set.Add(name);
            }
            return set;
        }

        public static List<string> Unknown(IEnumerable<string> names, Func<string, bool> exists) =>
            names.Where(n => !exists(n)).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();

        // Consumables and their used-up versions, items that summon allies or drones, keys, and hand-in quest items.
        public static readonly string[] DefaultExclude =
        {
            "ExtraLife", "ExtraLifeConsumed", "ExtraLifeVoid", "ExtraLifeVoidConsumed",
            "FragileDamageBonus", "FragileDamageBonusConsumed", "HealingPotion", "HealingPotionConsumed",
            "RegeneratingScrap", "RegeneratingScrapConsumed",
            "BeetleGland", "RoboBallBuddy", "MinorConstructOnKill", "TitanGoldDuringTP", "DroneWeapons", "DronesDropDynamite",
            "TreasureCache", "TreasureCacheVoid",
            "LowerPricedChests", "LowerPricedChestsConsumed", "TeleportOnLowHealth", "TeleportOnLowHealthConsumed",
            "LowHealthOrbSpawner", "LowHealthOrbSpawnerConsumed",
            "VoidMegaCrabItem", "VengefulSpirit",
            "PowerCube", "PowerOrbSphere", "PowerPyramid", "MasterBattery", "MasterCore", "HelpWake",
        };

        public static string DefaultExcludeText => string.Join(", ", DefaultExclude);

        public const string Pickup = "Copies one of your other items, changing every few seconds.";

        public static string Description(float scrambleSeconds) =>
            "Each stack copies <style=cIsUtility>1</style> <style=cStack>(+1 per stack)</style> random item you own. " +
            $"The copies change every <style=cIsUtility>{scrambleSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s</style> and favor common items. " +
            "Never copies scrap, consumables or items that summon allies.";

        public static string ReshuffleLine(string holder, int copies, int changes) =>
            $"Mimic: {holder} now copies {copies} item(s), {changes} change(s)";
    }
}
