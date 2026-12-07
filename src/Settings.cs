using BepInEx.Configuration;

namespace TinkersRevived
{
    /// <summary>Mentalize.TinkersRevived.cfg. Gameplay values are read on the host; text uses each PC's own copy.</summary>
    public sealed class Settings
    {
        const string General = "General";
        const string Artifact = "Artifact of Reconfiguration";

        ConfigEntry<bool> debugLog;
        ConfigEntry<int> extraSlots, extraEquipmentSpawns;
        ConfigEntry<float> multishopChance;

        public bool DebugLog => debugLog.Value;
        public int ExtraSlots => extraSlots.Value;
        public int ExtraEquipmentSpawns => extraEquipmentSpawns.Value;
        public float MultishopChance => multishopChance.Value;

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
            return s;
        }
    }
}
