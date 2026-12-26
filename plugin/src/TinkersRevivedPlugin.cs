using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using R2API.Utils;

namespace TinkersRevived
{
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency("com.ThinkInvisible.TinkersSatchel", BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency(R2API.R2API.PluginGUID, BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency(R2API.ContentManagement.R2APIContentManager.PluginGUID, BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency(R2API.ItemAPI.PluginGUID, BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency(R2API.LanguageAPI.PluginGUID, BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency(R2API.PrefabAPI.PluginGUID, BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency(R2API.DirectorAPI.PluginGUID, BepInDependency.DependencyFlags.HardDependency)]
    [NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.EveryoneNeedSameModVersion)]
    public sealed class TinkersRevivedPlugin : BaseUnityPlugin
    {
        public const string Guid = "com.Mentalize.TinkersRevived";
        public const string Name = "Tinkers Revived";
        public const string Version = "0.4.0";

        public static ManualLogSource Log { get; private set; }
        public static Settings Cfg { get; private set; }

        void Awake()
        {
            Log = Logger;
            Cfg = Settings.Bind(new ConfigFile(Path.Combine(Paths.ConfigPath, "Mentalize.TinkersRevived.cfg"), true));
            Log.LogInfo($"{Name} {Version} loaded");
            Art.Init();
            ExtraSlots.Register();
            ExtraSlots.Hook();
            Reconfiguration.Register();
            Reconfiguration.Hook();
            MimicItem.Register();
            MimicItem.Hook();
            RucksackItem.Register();
            RucksackItem.Hook();
            var harmony = new HarmonyLib.Harmony(Guid);
            GupRayItem.Register();
            GupRayItem.Hook(harmony);
            ItemDrone.Register();
            ItemDrone.Hook();
        }
    }
}
