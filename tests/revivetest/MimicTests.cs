// Mostly-Tame Mimic: the pure rules (MimicRules), then the game facts they rely on, read from the real RoR2.dll.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TinkersRevived;

namespace ReviveTest
{
    // A repeatable random source for the pick tests.
    sealed class SeededRandom : IRandomSource
    {
        readonly Random random;
        public SeededRandom(int seed) { random = new Random(seed); }
        public float NextFloat() => (float)random.NextDouble();
        public int NextInt(int maxExclusive) => random.Next(maxExclusive);
    }

    public static partial class Program
    {
        static void MimicMode()
        {
            // Tier map: ItemTier ints from RoR2 1.5.1; void tiers fold into their base tier.
            Check("TierOf maps 0..9", new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 }.Select(MimicRules.TierOf).SequenceEqual(new[] {
                MimicTier.White, MimicTier.Green, MimicTier.Red, MimicTier.Lunar, MimicTier.Boss, MimicTier.None,
                MimicTier.White, MimicTier.Green, MimicTier.Red, MimicTier.Boss }));
            Check("TierOf: Food, Cursed, Page, Hex and runtime tiers are Other", new[] { 10, 11, 12, 13, 1000 }.All(t => MimicRules.TierOf(t) == MimicTier.Other));

            // Eligibility: owned permanently, visible, a real tier, not ours, not scrap, copyable, not used up, not excluded.
            Check("IsEligible: a plain owned white", MimicRules.IsEligible(1, false, 0, false, false, false, false, false));
            foreach (var (why, ok) in new[] {
                ("not owned permanently", MimicRules.IsEligible(0, false, 0, false, false, false, false, false)),
                ("hidden", MimicRules.IsEligible(1, true, 0, false, false, false, false, false)),
                ("NoTier", MimicRules.IsEligible(1, false, 5, false, false, false, false, false)),
                ("ours", MimicRules.IsEligible(1, false, 0, true, false, false, false, false)),
                ("scrap", MimicRules.IsEligible(1, false, 0, false, true, false, false, false)),
                ("CannotCopy", MimicRules.IsEligible(1, false, 0, false, false, true, false, false)),
                ("used up", MimicRules.IsEligible(1, false, 0, false, false, false, true, false)),
                ("excluded", MimicRules.IsEligible(1, false, 0, false, false, false, false, true)) })
                Check("IsEligible is false when " + why, !ok);
            Check("KeepCount", MimicRules.KeepCount(10, 0.8f) == 2 && MimicRules.KeepCount(5, 0.8f) == 1 && MimicRules.KeepCount(1, 0.8f) == 1
                && MimicRules.KeepCount(3, 0f) == 3 && MimicRules.KeepCount(7, 1f) == 1);

            // Pick
            var w = new MimicWeights(0.8f, 0.2f, 0.1f, 0.05f, 0.05f, 0f);
            Check("Review Focus 4: Pick with nothing eligible gives nothing", MimicRules.Pick(new MimicCandidate[0], 3, w, 0.8f, new SeededRandom(1)).Count == 0);
            Check("Review Focus 4: Pick with only zero-weight tiers gives nothing", MimicRules.Pick(new[] { new MimicCandidate(7, MimicTier.Other) }, 3, w, 0.8f, new SeededRandom(1)).Count == 0);
            Check("Pick: one candidate fills every stack", MimicRules.Pick(new[] { new MimicCandidate(7, MimicTier.White) }, 4, w, 0.8f, new SeededRandom(1)).SequenceEqual(new[] { 7, 7, 7, 7 }));
            var mixed = Enumerable.Range(0, 10).Select(i => new MimicCandidate(i, MimicTier.White))
                .Concat(Enumerable.Range(10, 10).Select(i => new MimicCandidate(i, MimicTier.Green))).ToArray();
            Check("Pick: white weight 0 never picks a white", MimicRules.Pick(mixed, 500, new MimicWeights(0f, 1f, 0f, 0f, 0f, 0f), 0f, new SeededRandom(2)).All(i => i >= 10));
            Check("Pick: spikiness 0.8 keeps 2 of 10 white types", MimicRules.Pick(mixed.Take(10).ToArray(), 500, w, 0.8f, new SeededRandom(3)).Distinct().Count() == 2);
            Check("Pick: returns one pick per stack", MimicRules.Pick(mixed, 6, w, 0.8f, new SeededRandom(4)).Count == 6);

            // Diff, removal, reshuffle triggers
            var given = new Dictionary<int, int> { [1] = 2, [2] = 1 };
            var d = MimicRules.Diff(given, new[] { 1, 3 });
            Check("Diff: {1:2,2:1} -> [1,3] is {1:-1, 2:-1, 3:+1}", d.Count == 3 && d[1] == -1 && d[2] == -1 && d[3] == 1);
            Check("Diff: same picks change nothing", MimicRules.Diff(given, new[] { 1, 1, 2 }).Count == 0);
            Check("Review Focus 3: Diff with no picks removes every recorded copy",
                MimicRules.Diff(given, new int[0]).OrderBy(k => k.Key).Select(k => k.Value).SequenceEqual(new[] { -2, -1 }));
            Check("Review Focus 2: SafeRemoveCount never takes more than is there, never negative", MimicRules.SafeRemoveCount(3, 1) == 1
                && MimicRules.SafeRemoveCount(1, 3) == 1 && MimicRules.SafeRemoveCount(2, 0) == 0 && MimicRules.SafeRemoveCount(-1, 2) == 0);
            Check("Review Focus 1: ShouldReshuffle never while busy", !MimicRules.ShouldReshuffle(true, true, 1, 2, true));
            Check("Review Focus 3: ShouldReshuffle never with 0 Mimics", !MimicRules.ShouldReshuffle(false, true, 1, 0, true));
            Check("ShouldReshuffle: timer, count change, copied item gone",
                MimicRules.ShouldReshuffle(false, true, 1, 1, false) && MimicRules.ShouldReshuffle(false, false, 1, 2, false)
                && MimicRules.ShouldReshuffle(false, false, 1, 1, true) && !MimicRules.ShouldReshuffle(false, false, 1, 1, false));

            // Exclude list and text
            var parsed = MimicRules.ParseList(" ExtraLife, ,beetlegland,,TreasureCache ");
            Check("ParseList trims, drops empties, ignores case", parsed.Count == 3 && parsed.Contains("BeetleGland") && parsed.Contains("extralife"));
            Check("Unknown lists names no item uses, sorted", MimicRules.Unknown(new[] { "Zed", "ExtraLife", "Abc" }, n => n == "ExtraLife").SequenceEqual(new[] { "Abc", "Zed" }));
            foreach (var name in new[] { "ExtraLife", "ExtraLifeConsumed", "ExtraLifeVoid", "ExtraLifeVoidConsumed", "FragileDamageBonus", "FragileDamageBonusConsumed",
                "HealingPotion", "HealingPotionConsumed", "RegeneratingScrap", "RegeneratingScrapConsumed", "BeetleGland", "RoboBallBuddy", "MinorConstructOnKill",
                "TitanGoldDuringTP", "DroneWeapons", "DronesDropDynamite", "TreasureCache", "TreasureCacheVoid" })
                Check("DefaultExclude has " + name, MimicRules.DefaultExclude.Contains(name));
            Check("DefaultExcludeText parses back to DefaultExclude", MimicRules.ParseList(MimicRules.DefaultExcludeText).SetEquals(MimicRules.DefaultExclude));
            Check("Description shows the reshuffle time", MimicRules.Description(15f).Contains("15 s") && MimicRules.Description(7.5f).Contains("7.5 s"));
            Check("ReshuffleLine", MimicRules.ReshuffleLine("CommandoMaster(Clone)", 3, 2) == "Mimic: CommandoMaster(Clone) now copies 3 item(s), 2 change(s)");

            // ---------- game facts (RoR2.dll) ----------
            if (!File.Exists(RoR2Dll)) { Skip("RoR2.dll not found: " + RoR2Dll); return; }
            var tier = FindType(RoR2Dll, "RoR2.ItemTier");
            foreach (var (name, value) in new[] { ("Tier1", 0), ("Tier2", 1), ("Tier3", 2), ("Lunar", 3), ("Boss", 4), ("NoTier", 5),
                ("VoidTier1", 6), ("VoidTier2", 7), ("VoidTier3", 8), ("VoidBoss", 9) })
                Check($"ItemTier.{name} is {value}", ConstOf(tier, name) is int v && v == value);
            var contentItems = new[] { "RoR2.RoR2Content/Items", "RoR2.DLC1Content/Items", "RoR2.DLC2Content/Items", "RoR2.DLC3Content/Items", "RoR2.DLC4Content/Items" }
                .Select(n => FindType(RoR2Dll, n)).Where(t => t != null).ToList();
            Check("found the five Content.Items classes (base game and DLC1-4)", contentItems.Count == 5);
            foreach (var name in MimicRules.DefaultExclude)
                Check("Exclude default names a real item: " + name, contentItems.Any(t => t.Fields.Any(f =>
                    f.Name == name && f.IsStatic && f.FieldType.FullName == "RoR2.ItemDef")));
            var itemDef = FindType(RoR2Dll, "RoR2.ItemDef");
            foreach (var field in new[] { "isConsumed", "hidden" })
                Check($"ItemDef has a public bool field {field}", itemDef?.Fields.Any(f =>
                    f.Name == field && f.IsPublic && !f.IsStatic && f.FieldType.FullName == "System.Boolean") == true);
            Check("ItemDef.ContainsTag(ItemTag) exists", itemDef?.Methods.Any(m => m.Name == "ContainsTag" && m.IsPublic
                && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "RoR2.ItemTag") == true);
            var tag = FindType(RoR2Dll, "RoR2.ItemTag");
            foreach (var name in new[] { "Utility", "Scrap", "PriorityScrap", "CannotCopy" })
                Check("ItemTag." + name + " exists", tag?.Fields.Any(f => f.Name == name && f.HasConstant) == true);
        }
    }
}
