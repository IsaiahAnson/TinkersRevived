using BepInEx.Configuration;

namespace TinkersRevived
{
    /// <summary>Mentalize.TinkersRevived.cfg. Gameplay values are read on the host; text uses each PC's own copy.</summary>
    public sealed class Settings
    {
        const string General = "General";
        const string Artifact = "Artifact of Reconfiguration";
        const string Mimic = "Mostly-Tame Mimic";
        const string Rucksack = "Scavengers Rucksack"; // BepInEx refuses an apostrophe in a section name
        const string GupRay = "Gup Ray";
        const string ItemDrone = "Item Drone";

        ConfigEntry<bool> debugLog;
        ConfigEntry<int> extraSlots, extraEquipmentSpawns;
        ConfigEntry<float> multishopChance;
        ConfigEntry<bool> mimicEnabled;
        ConfigEntry<float> mimicScrambleSeconds, mimicSpikiness, weightWhite, weightGreen, weightRed, weightBoss, weightLunar, weightOther;
        ConfigEntry<string> mimicExclude;
        ConfigEntry<bool> rucksackEnabled;
        ConfigEntry<float> rucksackDropChance;
        ConfigEntry<bool> gupRayEnabled;
        ConfigEntry<float> gupRaySplitCooldown;
        ConfigEntry<int> gupRaySplitLimit;
        ConfigEntry<bool> itemDroneEnabled, itemDroneShareWithMinions, itemDroneReturnItemsOnDeath;
        ConfigEntry<float> itemDroneShareRange, itemDroneShareCheckFrequency;

        public bool DebugLog => debugLog.Value;
        public int ExtraSlots => extraSlots.Value;
        public int ExtraEquipmentSpawns => extraEquipmentSpawns.Value;
        public float MultishopChance => multishopChance.Value;
        public bool MimicEnabled => mimicEnabled.Value;
        public float MimicScrambleSeconds => mimicScrambleSeconds.Value;
        public float MimicSpikiness => mimicSpikiness.Value;
        public MimicWeights MimicWeights => new MimicWeights(weightWhite.Value, weightGreen.Value, weightRed.Value, weightBoss.Value, weightLunar.Value, weightOther.Value);
        public string MimicExclude => mimicExclude.Value;
        public bool RucksackEnabled => rucksackEnabled.Value;
        public float RucksackDropChance => rucksackDropChance.Value;
        public bool GupRayEnabled => gupRayEnabled.Value;
        public float GupRaySplitCooldown => gupRaySplitCooldown.Value;
        public int GupRaySplitLimit => gupRaySplitLimit.Value;
        public bool ItemDroneEnabled => itemDroneEnabled.Value;
        public float ItemDroneShareRange => itemDroneShareRange.Value;
        public float ItemDroneShareCheckFrequency => itemDroneShareCheckFrequency.Value;
        public bool ItemDroneShareWithMinions => itemDroneShareWithMinions.Value;
        public bool ItemDroneReturnItemsOnDeath => itemDroneReturnItemsOnDeath.Value;

        public static Settings Bind(ConfigFile file)
        {
            var s = new Settings();
            s.debugLog = file.Bind(General, "DebugLog", false,
                "Log one line per event (slots given, extra barrels spawned). Off keeps the log quiet.");
            s.extraSlots = file.Bind(Artifact, "ExtraSlots", 2, new ConfigDescription(
                "Equipment slots each player gets on top of the normal one when the artifact is on. Host setting.",
                new AcceptableValueRange<int>(0, 10)));
            s.extraEquipmentSpawns = file.Bind(Artifact, "ExtraEquipmentSpawns", 3, new ConfigDescription(
                "Extra equipment barrels or shops per player on each stage when the artifact is on. Host setting.",
                new AcceptableValueRange<int>(0, 10)));
            s.multishopChance = file.Bind(Artifact, "MultishopChance", 0.2f, new ConfigDescription(
                "Chance that an extra equipment spawn is a multishop instead of a barrel. Host setting.",
                new AcceptableValueRange<float>(0f, 1f)));

            s.mimicEnabled = file.Bind(Mimic, "Enabled", true,
                "Off: Mostly-Tame Mimic never drops and Mimics already held do nothing. Host setting.");
            s.mimicScrambleSeconds = file.Bind(Mimic, "ScrambleSeconds", 15f, new ConfigDescription(
                "Seconds between reshuffles of what each Mimic copies. Host setting.",
                new AcceptableValueRange<float>(1f, 600f)));
            s.mimicSpikiness = file.Bind(Mimic, "Spikiness", 0.8f, new ConfigDescription(
                "How much of each tier is left out of a reshuffle: 0 keeps every item you own in the running, 1 keeps one item type per tier. Host setting.",
                new AcceptableValueRange<float>(0f, 1f)));
            s.weightWhite = BindWeight(file, "WeightWhite", 0.8f, "white (and void white)");
            s.weightGreen = BindWeight(file, "WeightGreen", 0.2f, "green (and void green)");
            s.weightRed = BindWeight(file, "WeightRed", 0.1f, "red (and void red)");
            s.weightBoss = BindWeight(file, "WeightBoss", 0.05f, "boss (and void boss)");
            s.weightLunar = BindWeight(file, "WeightLunar", 0.05f, "lunar");
            s.weightOther = BindWeight(file, "WeightOther", 0f, "any other tier (food, cursed and so on)");
            s.mimicExclude = file.Bind(Mimic, "Exclude", MimicRules.DefaultExcludeText,
                "Internal item names Mimic never copies, comma-separated. Host setting.");

            s.rucksackEnabled = file.Bind(Rucksack, "Enabled", true,
                "Off: Scavenger's Rucksack never drops, and Rucksacks already held give no equipment sets and don't switch sets. Host setting.");
            s.rucksackDropChance = file.Bind(Rucksack, "DropChance", 0.05f, new ConfigDescription(
                "Chance that each item a Scavenger's backpack drops becomes a Scavenger's Rucksack. 0.05 = 5%. Host setting.",
                new AcceptableValueRange<float>(0f, 1f)));

            s.gupRayEnabled = file.Bind(GupRay, "Enabled", true,
                "Off: Gup Ray never drops, doesn't corrupt Shrink Ray, and held Gup Rays do nothing. Host setting.");
            s.gupRaySplitCooldown = file.Bind(GupRay, "SplitCooldown", 5f, new ConfigDescription(
                "Seconds before the same attacker can trigger another Gup Ray split. Host setting.",
                new AcceptableValueRange<float>(0.5f, 60f)));
            s.gupRaySplitLimit = file.Bind(GupRay, "SplitLimit", 20, new ConfigDescription(
                "Stop splitting once the monster team has at least this many living members. Host setting.",
                new AcceptableValueRange<int>(2, 100)));

            s.itemDroneEnabled = file.Bind(ItemDrone, "Enabled", true,
                "Off: Item Drone never spawns and existing Item Drones won't share or accept items. Host setting.");
            s.itemDroneShareRange = file.Bind(ItemDrone, "ShareRange", 60f, new ConfigDescription(
                "Radius in meters within which Item Drone shares its fed items. Host setting.",
                new AcceptableValueRange<float>(5f, 1000f)));
            s.itemDroneShareCheckFrequency = file.Bind(ItemDrone, "ShareCheckFrequency", 1f, new ConfigDescription(
                "Seconds between Item Drone share range updates. Host setting.",
                new AcceptableValueRange<float>(0.25f, 10f)));
            s.itemDroneShareWithMinions = file.Bind(ItemDrone, "ShareWithMinions", false,
                "On: share fed items with players' minions as well as players. Host setting.");
            s.itemDroneReturnItemsOnDeath = file.Bind(ItemDrone, "ReturnItemsOnDeath", true,
                "On: return fed items to the player who fed them when the drone dies (drops them if that player is gone). Host setting.");
            return s;
        }

        static ConfigEntry<float> BindWeight(ConfigFile file, string key, float value, string tier) =>
            file.Bind(Mimic, key, value, new ConfigDescription(
                $"How likely each Mimic copy is to come from a {tier} item, compared with the other weights. 0 never picks that tier. Host setting.",
                new AcceptableValueRange<float>(0f, 1f)));
    }
}
