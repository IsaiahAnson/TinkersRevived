// Offline checks for Tinkers Revived. One mode per process:
//   revivetest.exe <mode>      revivetest.exe modes   (lists them for tools\run_tests.ps1)
// Each mode tests the plugin's pure pieces (Rules, Settings, SlotIL, StepAside, AssetPaths), then reads the real RoR2.dll,
// TinkersSatchel.dll, R2API and the built plugin with Cecil to check the members and IL shapes the plugin relies on.
// A real DLL that is missing gives SKIP lines. Only a game launch confirms the plugin in the game.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BepInEx.Configuration;
using MonoMod.Cil;
using TinkersRevived;
using Cecil = Mono.Cecil;
using Cil = Mono.Cecil.Cil;

namespace ReviveTest
{
    public static partial class Program
    {
        public static readonly string[] Modes = { "meta", "settings", "art", "slots", "artifact", "barrels", "mimic", "rucksack", "gupray", "itemdrone" };

        static int failures, skips;
        static string profile, managed, root;

        static int Main(string[] args)
        {
            profile = Environment.GetEnvironmentVariable("REVIVETEST_PROFILE") ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Thunderstore Mod Manager\DataFolder\RiskOfRain2\profiles\Default\BepInEx");
            managed = Environment.GetEnvironmentVariable("REVIVETEST_MANAGED") ?? @"C:\Program Files (x86)\Steam\steamapps\common\Risk of Rain 2\Risk of Rain 2_Data\Managed";
            // bin\Release\net472 -> the repo root
            root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\..\..\.."));
            var core = Path.Combine(profile, "core");
            // Like BepInEx: its own Mono.Cecil and MonoMod for any version asked for; Unity's DLLs only from the game.
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
            {
                var name = new AssemblyName(e.Name).Name;
                var fromCore = Path.Combine(core, name + ".dll");
                if (File.Exists(fromCore)) return Assembly.LoadFrom(fromCore);
                var fromGame = Path.Combine(managed, name + ".dll");
                if ((name.StartsWith("UnityEngine") || name == "netstandard") && File.Exists(fromGame)) return Assembly.LoadFrom(fromGame);
                return null;
            };

            var mode = args.Length > 0 ? args[0] : Environment.GetEnvironmentVariable("REVIVETEST_MODE");
            if (mode == "modes")
            {
                Console.WriteLine(string.Join(" ", Modes));
                return 0;
            }
            Console.WriteLine($"== {mode}");
            try
            {
                switch (mode)
                {
                    case "meta": Meta(); break;
                    case "settings": SettingsFile(); break;
                    case "art": ArtPaths(); break;
                    case "slots": Slots(); break;
                    case "artifact": ArtifactRules(); break;
                    case "barrels": Barrels(); break;
                    case "mimic": MimicMode(); break;
                    case "rucksack": RucksackMode(); break;
                    case "gupray": GupRayMode(); break;
                    case "itemdrone": ItemDroneMode(); break;
                    default:
                        Console.WriteLine("unknown mode; pick one of: " + string.Join(" ", Modes));
                        return 2;
                }
            }
            catch (Exception e)
            {
                Check("mode finished without an unexpected exception: " + e, false);
            }
            Console.WriteLine($"RESULT {mode}: {failures} failed, {skips} skipped");
            return failures == 0 ? 0 : 1;
        }

        // ---------- helpers ----------

        static void Check(string name, bool ok)
        {
            Console.WriteLine((ok ? "PASS  " : "FAIL  ") + name);
            if (!ok) failures++;
        }

        static void Skip(string name)
        {
            Console.WriteLine("SKIP  " + name);
            skips++;
        }

        static string Plugins => Path.Combine(profile, "plugins");
        static string RoR2Dll => Path.Combine(managed, "RoR2.dll");
        static string ShippedDll => Path.Combine(root, @"plugin\bin\Release\netstandard2.1\TinkersRevived.dll");
        static string R2ApiDll(string module) => Path.Combine(Plugins, "RiskofThunder-R2API_" + module, "R2API." + module, "R2API." + module + ".dll");

        static string TinkersDll()
        {
            var dir = Path.Combine(Plugins, "ThinkInvis-TinkersSatchel");
            return Directory.Exists(dir) ? Directory.GetFiles(dir, "TinkersSatchel.dll", SearchOption.AllDirectories).FirstOrDefault() : null;
        }

        // Created on first use: a static initializer would load Mono.Cecil before Main sets up the assembly resolver.
        static Dictionary<string, Cecil.AssemblyDefinition> read;

        // Reads a DLL with Cecil, resolving references from the game, BepInEx core and the DLL's own folder.
        static Cecil.AssemblyDefinition Read(string path)
        {
            read ??= new Dictionary<string, Cecil.AssemblyDefinition>(StringComparer.OrdinalIgnoreCase);
            if (read.TryGetValue(path, out var cached)) return cached;
            var resolver = new Cecil.DefaultAssemblyResolver();
            resolver.AddSearchDirectory(managed);
            resolver.AddSearchDirectory(Path.Combine(profile, "core"));
            resolver.AddSearchDirectory(Path.GetDirectoryName(path));
            foreach (var module in new[] { "Core", "ContentManagement", "Items", "Language", "Prefab", "Director" })
            {
                var dir = Path.GetDirectoryName(R2ApiDll(module));
                if (Directory.Exists(dir)) resolver.AddSearchDirectory(dir);
            }
            var asm = Cecil.AssemblyDefinition.ReadAssembly(path, new Cecil.ReaderParameters { AssemblyResolver = resolver, InMemory = true });
            read[path] = asm;
            return asm;
        }

        static Cecil.TypeDefinition FindType(string dll, string fullName)
        {
            if (dll == null || !File.Exists(dll)) return null;
            return Read(dll).MainModule.GetTypes().FirstOrDefault(t => t.FullName == fullName);
        }

        static object ConstOf(Cecil.TypeDefinition type, string field) => type?.Fields.FirstOrDefault(f => f.Name == field && f.HasConstant)?.Constant;

        // ---------- meta: plugin identity, dependencies, lobby rule, manifest ----------

        static void Meta()
        {
            if (!File.Exists(ShippedDll)) { Check("built plugin exists at " + ShippedDll, false); return; }
            var asm = Read(ShippedDll);
            var plugin = asm.MainModule.Types.FirstOrDefault(t => t.CustomAttributes.Any(a => a.AttributeType.FullName == "BepInEx.BepInPlugin"));
            Check("a class carries [BepInPlugin]", plugin != null);
            if (plugin == null) return;

            var pa = plugin.CustomAttributes.First(a => a.AttributeType.FullName == "BepInEx.BepInPlugin").ConstructorArguments.Select(a => a.Value as string).ToArray();
            Check("BepInPlugin is (com.Mentalize.TinkersRevived, Tinkers Revived, 0.4.0)",
                pa.SequenceEqual(new[] { "com.Mentalize.TinkersRevived", "Tinkers Revived", "0.4.0" }));

            var deps = plugin.CustomAttributes.Where(a => a.AttributeType.FullName == "BepInEx.BepInDependency")
                .Select(a => (guid: a.ConstructorArguments[0].Value as string,
                              hard: a.ConstructorArguments.Count < 2 || Convert.ToInt32(a.ConstructorArguments[1].Value) == 1))
                .ToList();
            Check("hard dependency on com.ThinkInvisible.TinkersSatchel", deps.Any(d => d.guid == "com.ThinkInvisible.TinkersSatchel" && d.hard));
            foreach (var module in new[] { "Core", "ContentManagement", "Items", "Language", "Prefab", "Director" })
            {
                var path = R2ApiDll(module);
                if (!File.Exists(path)) { Skip("R2API " + module + " not installed: " + path); continue; }
                var guid = Read(path).MainModule.GetTypes().Select(t => ConstOf(t, "PluginGUID") as string).FirstOrDefault(g => g != null);
                Check($"hard dependency on R2API {module} ({guid})", guid != null && deps.Any(d => d.guid == guid && d.hard));
            }

            var coreDll = R2ApiDll("Core");
            if (!File.Exists(coreDll)) Skip("R2API Core not installed, lobby rule not checked");
            else
            {
                var level = ConstOf(FindType(coreDll, "R2API.Utils.CompatibilityLevel"), "EveryoneMustHaveMod");
                var strict = ConstOf(FindType(coreDll, "R2API.Utils.VersionStrictness"), "EveryoneNeedSameModVersion");
                var nc = plugin.CustomAttributes.Concat(asm.CustomAttributes).FirstOrDefault(a => a.AttributeType.FullName == "R2API.Utils.NetworkCompatibility");
                Check("R2API.Core has CompatibilityLevel.EveryoneMustHaveMod and VersionStrictness.EveryoneNeedSameModVersion", level != null && strict != null);
                Check("[NetworkCompatibility(EveryoneMustHaveMod, EveryoneNeedSameModVersion)]",
                    nc != null && level != null && strict != null && nc.ConstructorArguments.Count == 2
                    && Convert.ToInt32(nc.ConstructorArguments[0].Value) == Convert.ToInt32(level)
                    && Convert.ToInt32(nc.ConstructorArguments[1].Value) == Convert.ToInt32(strict));
            }

            Check("AssemblyMetadata AI_Assisted_Creation is set", asm.CustomAttributes.Any(a =>
                a.AttributeType.FullName == "System.Reflection.AssemblyMetadataAttribute" && a.ConstructorArguments[0].Value as string == "AI_Assisted_Creation"));

            var manifestPath = Path.Combine(root, "manifest.json");
            if (!File.Exists(manifestPath)) { Check("manifest.json exists", false); return; }
            var manifest = File.ReadAllText(manifestPath);
            string Field(string key) => Regex.Match(manifest, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\"").Groups[1].Value;
            Check("manifest name is TinkersRevived", Field("name") == "TinkersRevived");
            Check("manifest version_number is 0.4.0", Field("version_number") == "0.4.0");
            Check("manifest description is under 250 characters", Field("description").Length > 0 && Field("description").Length < 250);
            foreach (var dep in new[] { "ThinkInvis-TinkersSatchel-6.0.1", "RiskofThunder-R2API_Core-5.3.0", "RiskofThunder-R2API_ContentManagement-1.1.0",
                                        "RiskofThunder-R2API_Items-1.0.8", "RiskofThunder-R2API_Language-1.1.0", "RiskofThunder-R2API_Prefab-1.1.1",
                                        "RiskofThunder-R2API_Director-3.1.3" })
                Check("manifest depends on " + dep, manifest.Contains("\"" + dep + "\""));
        }

        // ---------- settings: Mentalize.TinkersRevived.cfg ----------

        static void SettingsFile()
        {
            var dir = Path.Combine(Path.GetTempPath(), "revivetest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                // ConfigFile's static constructor opens BepInEx's own config under Paths.BepInExRootPath: point that at the
                // temp folder so nothing is written into the game or profile. SetExecutablePath is internal in 5.4.21.
                var set = typeof(BepInEx.Paths).GetMethod("SetExecutablePath", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                var args = new object[set.GetParameters().Length];
                args[0] = Path.Combine(dir, "Risk of Rain 2.exe");
                if (args.Length > 1) args[1] = dir;
                set.Invoke(null, args);

                var path = Path.Combine(dir, "Mentalize.TinkersRevived.cfg");
                var s = Settings.Bind(new ConfigFile(path, true));
                Check("DebugLog defaults to false", s.DebugLog == false);
                Check("ExtraSlots defaults to 2", s.ExtraSlots == 2);
                Check("ExtraEquipmentSpawns defaults to 3", s.ExtraEquipmentSpawns == 3);
                Check("MultishopChance defaults to 0.2", s.MultishopChance == 0.2f);
                var text = File.ReadAllText(path);
                Check("the file has a [General] section", text.Contains("[General]"));
                Check("the file has an [Artifact of Reconfiguration] section", text.Contains("[Artifact of Reconfiguration]"));

                // Mostly-Tame Mimic
                Check("the file has a [Mostly-Tame Mimic] section", text.Contains("[Mostly-Tame Mimic]"));
                Check("Mimic Enabled defaults to true", s.MimicEnabled == true);
                Check("Mimic ScrambleSeconds defaults to 15", s.MimicScrambleSeconds == 15f);
                Check("Mimic Spikiness defaults to 0.8", s.MimicSpikiness == 0.8f);
                Check("Mimic weights default to white 0.8, green 0.2, red 0.1, boss 0.05, lunar 0.05, other 0",
                    s.MimicWeights.For(MimicTier.White) == 0.8f && s.MimicWeights.For(MimicTier.Green) == 0.2f && s.MimicWeights.For(MimicTier.Red) == 0.1f
                    && s.MimicWeights.For(MimicTier.Boss) == 0.05f && s.MimicWeights.For(MimicTier.Lunar) == 0.05f && s.MimicWeights.For(MimicTier.Other) == 0f);
                Check("Mimic Exclude defaults to MimicRules.DefaultExcludeText", s.MimicExclude == MimicRules.DefaultExcludeText);
                foreach (var key in new[] { "Enabled", "ScrambleSeconds", "Spikiness", "WeightWhite", "WeightGreen", "WeightRed", "WeightBoss", "WeightLunar", "WeightOther", "Exclude" })
                    Check("the Mimic section writes " + key, Regex.IsMatch(text, @"\[Mostly-Tame Mimic\][\s\S]*^" + key + " = ", RegexOptions.Multiline));

                // Scavenger's Rucksack
                Check("the file has a [Scavengers Rucksack] section", text.Contains("[Scavengers Rucksack]"));
                Check("Rucksack Enabled defaults to true", s.RucksackEnabled == true);
                Check("Rucksack DropChance defaults to 0.05", s.RucksackDropChance == 0.05f);
                foreach (var key in new[] { "Enabled", "DropChance" })
                    Check("the Rucksack section writes " + key, Regex.IsMatch(text, @"\[Scavengers Rucksack\][\s\S]*^" + key + " = ", RegexOptions.Multiline));

                // Gup Ray
                Check("the file has a [Gup Ray] section", text.Contains("[Gup Ray]"));
                Check("Gup Ray Enabled defaults to true", s.GupRayEnabled == true);
                Check("Gup Ray SplitCooldown defaults to 5", s.GupRaySplitCooldown == 5f);
                Check("Gup Ray SplitLimit defaults to 20", s.GupRaySplitLimit == 20);
                foreach (var key in new[] { "Enabled", "SplitCooldown", "SplitLimit" })
                    Check("the Gup Ray section writes " + key, Regex.IsMatch(text, @"\[Gup Ray\][\s\S]*^" + key + " = ", RegexOptions.Multiline));

                // Item Drone
                Check("the file has an [Item Drone] section", text.Contains("[Item Drone]"));
                Check("Item Drone Enabled defaults to true", s.ItemDroneEnabled == true);
                Check("Item Drone ShareRange defaults to 60", s.ItemDroneShareRange == 60f);
                Check("Item Drone ShareCheckFrequency defaults to 1", s.ItemDroneShareCheckFrequency == 1f);
                Check("Item Drone ShareWithMinions defaults to false", s.ItemDroneShareWithMinions == false);
                Check("Item Drone ReturnItemsOnDeath defaults to true", s.ItemDroneReturnItemsOnDeath == true);
                foreach (var key in new[] { "Enabled", "ShareRange", "ShareCheckFrequency", "ShareWithMinions", "ReturnItemsOnDeath" })
                    Check("the Item Drone section writes " + key, Regex.IsMatch(text, @"\[Item Drone\][\s\S]*^" + key + " = ", RegexOptions.Multiline));

                var path2 = Path.Combine(dir, "out-of-range.cfg");
                File.WriteAllText(path2, "[Artifact of Reconfiguration]\nExtraSlots = 50\nExtraEquipmentSpawns = -4\nMultishopChance = 3\n"
                    + "[Mostly-Tame Mimic]\nScrambleSeconds = 0\nSpikiness = 2\n"
                    + "[Scavengers Rucksack]\nDropChance = 2\n"
                    + "[Gup Ray]\nSplitCooldown = 0\nSplitLimit = 1\n"
                    + "[Item Drone]\nShareRange = 9999\nShareCheckFrequency = 0\n");
                var s2 = Settings.Bind(new ConfigFile(path2, true));
                Check("ExtraSlots above 10 reads back as 10", s2.ExtraSlots == 10);
                Check("ExtraEquipmentSpawns below 0 reads back as 0", s2.ExtraEquipmentSpawns == 0);
                Check("MultishopChance above 1 reads back as 1", s2.MultishopChance == 1f);
                Check("Mimic ScrambleSeconds below 1 reads back as 1", s2.MimicScrambleSeconds == 1f);
                Check("Mimic Spikiness above 1 reads back as 1", s2.MimicSpikiness == 1f);
                Check("Rucksack DropChance above 1 reads back as 1", s2.RucksackDropChance == 1f);
                Check("Gup Ray SplitCooldown below 0.5 reads back as 0.5", s2.GupRaySplitCooldown == 0.5f);
                Check("Gup Ray SplitLimit below 2 reads back as 2", s2.GupRaySplitLimit == 2);
                Check("Item Drone ShareRange above 1000 reads back as 1000", s2.ItemDroneShareRange == 1000f);
                Check("Item Drone ShareCheckFrequency below 0.25 reads back as 0.25", s2.ItemDroneShareCheckFrequency == 0.25f);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        // ---------- art: where the plugin finds TinkersSatchel's bundle, and the paths it asks for ----------
        // tools\check_assets.py (mode "assets" in run_tests.ps1) checks the same list against the real bundle and catalog.

        static void ArtPaths()
        {
            var tks = TinkersDll();
            if (tks == null) Skip("TinkersSatchel not installed in " + Plugins);
            else
            {
                var plugin = FindType(tks, "ThinkInvisible.TinkersSatchel.TinkersSatchelPlugin");
                var field = plugin?.Fields.FirstOrDefault(f => f.Name == "resources");
                Check("TinkersSatchelPlugin has a static field resources of type UnityEngine.AssetBundle",
                    field != null && field.IsStatic && field.FieldType.FullName == "UnityEngine.AssetBundle");
            }

            Check("AssetPaths.All has 11 entries", AssetPaths.All.Length == 11);
            Check("every AssetPaths.All entry starts with Assets/TinkersSatchel/", AssetPaths.All.All(p => p.StartsWith("Assets/TinkersSatchel/")));
            Check("AssetPaths.All holds ArtifactOn and ArtifactOff",
                AssetPaths.All.Contains(AssetPaths.ArtifactOn) && AssetPaths.All.Contains(AssetPaths.ArtifactOff));

            var list = Path.Combine(root, @"tools\asset-paths.txt");
            if (!File.Exists(list)) { Check("tools\\asset-paths.txt exists", false); return; }
            var lines = File.ReadAllLines(list).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#")).ToList();
            var bundlePaths = lines.Where(l => !l.StartsWith("key ")).ToList();
            var keys = lines.Where(l => l.StartsWith("key ")).Select(l => l.Substring(4).Trim()).ToList();
            Check("AssetPaths.All matches the bundle lines of tools\\asset-paths.txt",
                bundlePaths.Count == AssetPaths.All.Length && new HashSet<string>(AssetPaths.All).SetEquals(bundlePaths));
            Check("the ten Addressables keys match the key lines of tools\\asset-paths.txt",
                keys.Count == 10 && new HashSet<string> { AssetPaths.EquipmentBarrelCard, AssetPaths.EquipmentMultishopCard, AssetPaths.PlaceholderIcon,
                    AssetPaths.PlaceholderModel, AssetPaths.GupSplitEffect, AssetPaths.EquipmentDroneBody, AssetPaths.EquipmentDroneMaster,
                    AssetPaths.EquipmentDroneBroken, AssetPaths.EquipmentDroneSpawnCard, AssetPaths.ScrapperPickerPanel }.SetEquals(keys));
            Check("PlaceholderModel is the game's mystery pickup model", AssetPaths.PlaceholderModel == "RoR2/Base/Mystery/PickupMystery.prefab");
        }

        // ---------- slots: the hidden extra-slot item's count, and the IL edit that adds it ----------

        static string CalledName(Cil.Instruction i) =>
            (i.OpCode == Cil.OpCodes.Call || i.OpCode == Cil.OpCodes.Callvirt) ? (i.Operand as Cecil.MethodReference)?.Name : null;

        static void Slots()
        {
            Check("AddSlots(1, 2) is 3", Rules.AddSlots(1, 2) == 3);
            Check("AddSlots(1, 0) is 1", Rules.AddSlots(1, 0) == 1);
            Check("AddSlots(1, -3) is 1", Rules.AddSlots(1, -3) == 1);

            var totalStandIn = typeof(Shapes).GetMethod(nameof(Shapes.TotalStandIn));
            var effectiveStandIn = typeof(Shapes).GetMethod(nameof(Shapes.EffectiveStandIn));

            // Review Focus 5: a game update changes the slot code. The hook must leave any other shape alone.
            var shapes = FindType(typeof(Shapes).Assembly.Location, "ReviveTest.Shapes");
            foreach (var name in new[] { nameof(Shapes.OnlyTotal), nameof(Shapes.TotalWithoutEffective), nameof(Shapes.TwoTotals) })
            {
                var md = shapes.Methods.First(m => m.Name == name);
                var before = md.Body.Instructions.Count;
                var applied = SlotIL.Manipulate(new ILContext(md), totalStandIn, effectiveStandIn);
                Check($"Shapes.{name}: Manipulate returns false and changes nothing", !applied && md.Body.Instructions.Count == before);
            }

            if (!File.Exists(RoR2Dll)) { Skip("RoR2.dll not found: " + RoR2Dll); return; }
            var inventory = FindType(RoR2Dll, "RoR2.Inventory");
            var recalc = inventory?.Methods.FirstOrDefault(m => m.Name == "RecalculateEquipmentSetsServer" && !m.HasParameters);
            Check("Inventory.RecalculateEquipmentSetsServer() exists", recalc != null);
            if (recalc != null)
            {
                Check("Manipulate applies to the real RecalculateEquipmentSetsServer", SlotIL.Manipulate(new ILContext(recalc), totalStandIn, effectiveStandIn));
                var ins = recalc.Body.Instructions;
                bool Follows(string countMethod, string standIn) =>
                    ins.Count(i => CalledName(i) == countMethod) == 1
                    && ins.Count(i => CalledName(i) == standIn) == 1
                    && ins.Any(i => CalledName(i) == countMethod && i.Next?.OpCode == Cil.OpCodes.Ldarg_0
                                    && i.Next.Next?.OpCode == Cil.OpCodes.Call && CalledName(i.Next.Next) == standIn);
                Check("after it, the one GetItemCountTotal call is followed by ldarg.0, call TotalStandIn", Follows("GetItemCountTotal", "TotalStandIn"));
                Check("after it, the one GetItemCountEffective call is followed by ldarg.0, call EffectiveStandIn", Follows("GetItemCountEffective", "EffectiveStandIn"));
            }

            var refresh = inventory?.Methods.FirstOrDefault(m => m.Name == "RefreshInventoryStateServer" && !m.HasParameters);
            Check("Inventory.RefreshInventoryStateServer() is public and calls RecalculateEquipmentSetsServer",
                refresh != null && refresh.IsPublic && refresh.Body.Instructions.Any(i => CalledName(i) == "RecalculateEquipmentSetsServer"));
            Check("Inventory.GiveItemPermanent(ItemIndex, int) exists", inventory?.Methods.Any(m => m.Name == "GiveItemPermanent" && m.Parameters.Count == 2
                && m.Parameters[0].ParameterType.FullName == "RoR2.ItemIndex" && m.Parameters[1].ParameterType.FullName == "System.Int32") == true);
            foreach (var count in new[] { "GetItemCountTotal", "GetItemCountEffective" })
                Check($"Inventory.{count}(ItemDef) exists", inventory?.Methods.Any(m => m.Name == count && m.IsPublic && m.Parameters.Count == 1
                    && m.Parameters[0].ParameterType.FullName == "RoR2.ItemDef") == true);
            var itemDef = FindType(RoR2Dll, "RoR2.ItemDef");
            Check("ItemDef has a non-public field deprecatedTier of type ItemTier",
                itemDef?.Fields.Any(f => f.Name == "deprecatedTier" && !f.IsPublic && f.FieldType.FullName == "RoR2.ItemTier") == true);
            var tag = FindType(RoR2Dll, "RoR2.ItemTag");
            foreach (var t in new[] { "CannotSteal", "CannotCopy", "CannotDuplicate", "CannotTransform", "CannotDisable", "CannotShare", "CannotMagnify" })
                Check("ItemTag has " + t, tag?.Fields.Any(f => f.Name == t) == true);
        }

        // ---------- artifact: Artifact of Reconfiguration's rules, and the game members it hooks ----------

        // A parameter type without modreq/modopt wrappers: "in" parameters on delegates carry modreq(InAttribute).
        static string TypeName(Cecil.TypeReference t)
        {
            while (t is Cecil.IModifierType mod) t = mod.ElementType;
            return t?.FullName;
        }

        static bool Stores(Cil.Instruction i, string member) =>
            ((i.OpCode == Cil.OpCodes.Stfld || i.OpCode == Cil.OpCodes.Stsfld) && i.Operand is Cecil.FieldReference f
                && (f.Name == member || f.Name == "<" + member + ">k__BackingField"))
            || (CalledName(i) == "set_" + member);

        static bool HasString(Cecil.MethodDefinition m, string s) =>
            m.HasBody && m.Body.Instructions.Any(i => i.OpCode == Cil.OpCodes.Ldstr && i.Operand as string == s);

        static void ArtifactRules()
        {
            Check("ShouldEmpty: artifact on, a player, no transform -> emptied", Rules.ShouldEmpty(true, true, false, false));
            Check("ShouldEmpty: not a player (drone or AI) -> kept", !Rules.ShouldEmpty(true, false, false, false));
            Check("ShouldEmpty: equipment that transforms on use -> kept, the game transforms it", !Rules.ShouldEmpty(true, true, true, false));
            Check("ShouldEmpty: artifact off -> kept", !Rules.ShouldEmpty(false, true, false, false));
            Check("Final review: the Totem of Sacrifice's first press (placement, not a real use) -> kept", !Rules.ShouldEmpty(true, true, false, true));
            Check("Description(2) reads 3 slots", Rules.Description(2) ==
                "Start with 3 equipment slots. Equipment is used up instead of recharging, and equipment barrels are more common.");
            Check("Description(0) reads 1 slot, singular", Rules.Description(0) ==
                "Start with 1 equipment slot. Equipment is used up instead of recharging, and equipment barrels are more common.");
            Check("OriginalArtifactToken is TINKERSSATCHEL_DISPOSABLEEQUIP_NAME_RENDERED",
                StepAside.OriginalArtifactToken == "TINKERSSATCHEL_DISPOSABLEEQUIP_NAME_RENDERED");
            Check("IsBack finds the original token", StepAside.IsBack(new[] { "A", "TINKERSSATCHEL_DISPOSABLEEQUIP_NAME_RENDERED" }, StepAside.OriginalArtifactToken));
            Check("IsBack is false without it", !StepAside.IsBack(new[] { "A" }, StepAside.OriginalArtifactToken));
            Check("IsBack skips artifacts with no name token", !StepAside.IsBack(new string[] { null, "A" }, StepAside.OriginalArtifactToken));

            if (!File.Exists(RoR2Dll)) Skip("RoR2.dll not found: " + RoR2Dll);
            else
            {
                var slot = FindType(RoR2Dll, "RoR2.EquipmentSlot");
                var executed = slot?.Methods.FirstOrDefault(m => m.Name == "OnEquipmentExecuted" && m.Parameters.Count == 2
                    && TypeName(m.Parameters[0].ParameterType) == "RoR2.EquipmentLocation&" && m.Parameters[1].ParameterType.FullName == "RoR2.EquipmentIndex");
                Check("EquipmentSlot.OnEquipmentExecuted(in EquipmentLocation, EquipmentIndex) exists", executed != null);
                if (executed != null)
                {
                    var ins = executed.Body.Instructions.ToList();
                    int fired = ins.FindIndex(i => i.OpCode == Cil.OpCodes.Ldsfld && (i.Operand as Cecil.FieldReference)?.Name == "onServerEquipmentActivatedDetailed");
                    int transform = ins.FindIndex(i => (i.OpCode == Cil.OpCodes.Ldfld || i.OpCode == Cil.OpCodes.Ldflda)
                        && (i.Operand as Cecil.FieldReference)?.Name == "fireEquipmentResult"
                        && (i.Next?.OpCode == Cil.OpCodes.Ldfld || i.Next?.OpCode == Cil.OpCodes.Ldflda)
                        && (i.Next.Operand as Cecil.FieldReference)?.Name == "equipmentIndexToTransformInto");
                    Check("Review Focus 1: the detailed event fires before the transform-on-use check", fired >= 0 && transform >= 0 && fired < transform);
                    int notRealUse = ins.FindIndex(i => i.OpCode == Cil.OpCodes.Ldfld && (i.Operand as Cecil.FieldReference)?.Name == "dontActivateOnEquipmentUseEffects");
                    Check("Final review: the detailed event fires before the game reads and clears dontActivateOnEquipmentUseEffects",
                        fired >= 0 && notRealUse >= 0 && fired < notRealUse);
                }
                var detailed = slot?.NestedTypes.FirstOrDefault(t => t.Name == "EquipmentActivatedDetailedDelegate")?.Methods.FirstOrDefault(m => m.Name == "Invoke");
                Check("EquipmentActivatedDetailedDelegate.Invoke takes (EquipmentSlot, EquipmentIndex, in EquipmentLocation)",
                    detailed != null && detailed.Parameters.Select(p => TypeName(p.ParameterType))
                        .SequenceEqual(new[] { "RoR2.EquipmentSlot", "RoR2.EquipmentIndex", "RoR2.EquipmentLocation&" }));
                Check("EquipmentSlot.onServerEquipmentActivatedDetailed is a static event of that delegate", slot?.Events.Any(e =>
                    e.Name == "onServerEquipmentActivatedDetailed" && e.AddMethod.IsStatic && e.EventType.FullName == "RoR2.EquipmentSlot/EquipmentActivatedDetailedDelegate") == true);
                var result = slot?.Fields.FirstOrDefault(f => f.Name == "fireEquipmentResult");
                Check("EquipmentSlot has a private field fireEquipmentResult of type FireEquipmentResult",
                    result != null && result.IsPrivate && result.FieldType.FullName == "RoR2.EquipmentSlot/FireEquipmentResult");
                Check("FireEquipmentResult has a field equipmentIndexToTransformInto", slot?.NestedTypes.FirstOrDefault(t => t.Name == "FireEquipmentResult")
                    ?.Fields.Any(f => f.Name == "equipmentIndexToTransformInto") == true);
                Check("FireEquipmentResult has a bool field dontActivateOnEquipmentUseEffects", slot?.NestedTypes.FirstOrDefault(t => t.Name == "FireEquipmentResult")
                    ?.Fields.Any(f => f.Name == "dontActivateOnEquipmentUseEffects" && f.FieldType.FullName == "System.Boolean") == true);

                Check("Run.onPlayerFirstCreatedServer is a static event of Action<Run, PlayerCharacterMasterController>", FindType(RoR2Dll, "RoR2.Run")?.Events.Any(e =>
                    e.Name == "onPlayerFirstCreatedServer" && e.AddMethod.IsStatic
                    && e.EventType.FullName == "System.Action`2<RoR2.Run,RoR2.PlayerCharacterMasterController>") == true);
                Check("EquipmentState.empty is a static field", FindType(RoR2Dll, "RoR2.EquipmentState")?.Fields.Any(f => f.Name == "empty" && f.IsStatic) == true);
                Check("Inventory.SetEquipment(in EquipmentState, in EquipmentLocation) exists", FindType(RoR2Dll, "RoR2.Inventory")?.Methods.Any(m =>
                    m.Name == "SetEquipment" && m.IsPublic && m.Parameters.Count == 2 && TypeName(m.Parameters[0].ParameterType) == "RoR2.EquipmentState&"
                    && TypeName(m.Parameters[1].ParameterType) == "RoR2.EquipmentLocation&") == true);
                Check("RunArtifactManager.IsArtifactEnabled(ArtifactDef) exists", FindType(RoR2Dll, "RoR2.RunArtifactManager")?.Methods.Any(m =>
                    m.Name == "IsArtifactEnabled" && m.IsPublic && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "RoR2.ArtifactDef") == true);
                Check("ArtifactDef.cachedName has a public setter", FindType(RoR2Dll, "RoR2.ArtifactDef")?.Properties.Any(p =>
                    p.Name == "cachedName" && p.SetMethod != null && p.SetMethod.IsPublic) == true);
                var catalog = FindType(RoR2Dll, "RoR2.ArtifactCatalog");
                Check("ArtifactCatalog has artifactCount, GetArtifactDef(ArtifactIndex) and a static availability field",
                    catalog != null && catalog.Properties.Any(p => p.Name == "artifactCount" && p.GetMethod.IsStatic)
                    && catalog.Methods.Any(m => m.Name == "GetArtifactDef" && m.IsStatic && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "RoR2.ArtifactIndex")
                    && catalog.Fields.Any(f => f.Name == "availability" && f.IsStatic && f.IsPublic));
            }

            // The built plugin: every game event handler catches its own errors, and used-up equipment skips the Totem's placement press.
            var reconfig = File.Exists(ShippedDll) ? Read(ShippedDll).MainModule.GetType("TinkersRevived.Reconfiguration") : null;
            Check("built plugin has TinkersRevived.Reconfiguration", reconfig != null);
            foreach (var handler in new[] { "OnPlayerFirstCreated", "OnEquipmentUsed", "OnScenePopulated", "OnScenePrePopulate" })
                Check($"Final review: Reconfiguration.{handler} catches its own errors", reconfig?.Methods.FirstOrDefault(m => m.Name == handler)?.Body.HasExceptionHandlers == true);
            Check("Final review: Reconfiguration.OnEquipmentUsed reads dontActivateOnEquipmentUseEffects", reconfig?.Methods.FirstOrDefault(m => m.Name == "OnEquipmentUsed")
                ?.Body.Instructions.Any(i => i.OpCode == Cil.OpCodes.Ldfld && (i.Operand as Cecil.FieldReference)?.Name == "dontActivateOnEquipmentUseEffects") == true);

            // The step-aside token: how TinkersSatchel 6.0.1 names its artifacts.
            var tks = TinkersDll();
            if (tks == null) { Skip("TinkersSatchel not installed in " + Plugins); return; }
            var methods = Read(tks).MainModule.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody).ToList();
            Check("TinkersSatchel's longIdentifier is \"TinkersSatchel\"", methods.Any(m => m.Body.Instructions.Any(i =>
                i.OpCode == Cil.OpCodes.Ldstr && i.Operand as string == "TinkersSatchel" && i.Next != null && Stores(i.Next, "longIdentifier"))));
            Check("a TinkersSatchel module method builds nameToken with \"_NAME\"", methods.Any(m =>
                HasString(m, "_NAME") && m.Body.Instructions.Any(i => Stores(i, "nameToken"))));
            Check("TinkersSatchel's Artifact base adds \"_RENDERED\" to the ArtifactDef's nameToken", methods.Any(m =>
                m.DeclaringType.FullName == "ThinkInvisible.TinkersSatchel.Artifact" && HasString(m, "_RENDERED")
                && m.Body.Instructions.Any(i => i.OpCode == Cil.OpCodes.Stfld && (i.Operand as Cecil.FieldReference)?.DeclaringType.FullName == "RoR2.ArtifactDef"
                                               && (i.Operand as Cecil.FieldReference)?.Name == "nameToken")));
        }

        // ---------- barrels: extra equipment barrels each stage ----------

        static void Barrels()
        {
            Check("ShouldSpawnExtras: artifact on, director, ground nodes, interactables -> spawn", Rules.ShouldSpawnExtras(true, true, true, true));
            Check("Review Focus 3: no director -> skip", !Rules.ShouldSpawnExtras(true, false, true, true));
            Check("Review Focus 3: no ground nodes -> skip", !Rules.ShouldSpawnExtras(true, true, false, true));
            Check("Review Focus 4: artifact off -> skip", !Rules.ShouldSpawnExtras(false, true, true, true));
            Check("Final review: a stage with no interactable budget (hub or special stage) -> skip", !Rules.ShouldSpawnExtras(true, true, true, false));
            Check("ExtraSpawnCount(2 players, 3 each) is 6", Rules.ExtraSpawnCount(2, 3) == 6);
            Check("ExtraSpawnCount(0 players, 3 each) is 0", Rules.ExtraSpawnCount(0, 3) == 0);
            Check("ExtraSpawnCount(2 players, -1 each) is 0", Rules.ExtraSpawnCount(2, -1) == 0);
            Check("IsMultishop(0.1, 0.2) is true", Rules.IsMultishop(0.1f, 0.2f));
            Check("IsMultishop(0.5, 0.2) is false", !Rules.IsMultishop(0.5f, 0.2f));
            Check("IsMultishop(0, 0) is false: a chance of 0 never picks the multishop", !Rules.IsMultishop(0f, 0f));
            Check("NeedsManualScale: money, not scaled by the game -> scale it", Rules.NeedsManualScale(true, false));
            Check("NeedsManualScale: money the game already scales -> leave it", !Rules.NeedsManualScale(true, true));
            Check("NeedsManualScale: not money -> leave it", !Rules.NeedsManualScale(false, false));

            // #12: under Sacrifice, a multishop the game would refuse becomes a barrel; a refused barrel is skipped, never retried.
            Check("PickExtra: multishop rolled and allowed -> multishop", Rules.PickExtra(true, true, true) == Rules.ExtraPick.Multishop);
            Check("#12: multishop rolled but refused by Sacrifice -> barrel", Rules.PickExtra(true, false, true) == Rules.ExtraPick.Barrel);
            Check("PickExtra: barrel rolled and allowed -> barrel", Rules.PickExtra(false, true, true) == Rules.ExtraPick.Barrel);
            Check("#12: barrel rolled but refused by Sacrifice -> skipped", Rules.PickExtra(false, true, false) == Rules.ExtraPick.None);
            Check("#12: both refused by Sacrifice -> skipped", Rules.PickExtra(true, false, false) == Rules.ExtraPick.None);
            Check("SpawnSummary with nothing changed by Sacrifice", Rules.SpawnSummary(3, 3, 0, 0) ==
                "Reconfiguration: spawned 3 of 3 extra equipment interactables");
            Check("SpawnSummary names Sacrifice swaps and skips", Rules.SpawnSummary(2, 3, 1, 1) ==
                "Reconfiguration: spawned 2 of 3 extra equipment interactables (under Sacrifice: multishops swapped for barrels 1, skipped 1)");

            var reconfig = File.Exists(ShippedDll) ? Read(ShippedDll).MainModule.GetType("TinkersRevived.Reconfiguration") : null;
            Check("Final review: Reconfiguration.Hook subscribes to SceneDirector.onPrePopulateSceneServer", reconfig?.Methods.FirstOrDefault(m => m.Name == "Hook")
                ?.Body.Instructions.Any(i => CalledName(i) == "add_onPrePopulateSceneServer") == true);
            var populated = reconfig?.Methods.FirstOrDefault(m => m.Name == "OnScenePopulated")?.Body.Instructions;
            Check("#12: Reconfiguration.OnScenePopulated reads skipSpawnWhenSacrificeArtifactEnabled and calls Rules.PickExtra", populated != null
                && populated.Any(i => i.OpCode == Cil.OpCodes.Ldfld && (i.Operand as Cecil.FieldReference)?.Name == "skipSpawnWhenSacrificeArtifactEnabled")
                && populated.Any(i => CalledName(i) == "PickExtra"));

            if (!File.Exists(RoR2Dll)) { Skip("RoR2.dll not found: " + RoR2Dll); return; }
            var director = FindType(RoR2Dll, "RoR2.SceneDirector");
            foreach (var ev in new[] { "onPrePopulateSceneServer", "onPostPopulateSceneServer" })
                Check($"SceneDirector.{ev} is a static event of Action<SceneDirector>", director?.Events.Any(e =>
                    e.Name == ev && e.AddMethod.IsStatic && e.EventType.FullName == "System.Action`1<RoR2.SceneDirector>") == true);
            Check("SceneDirector.interactableCredit has a public getter", director?.Properties.Any(p => p.Name == "interactableCredit" && p.GetMethod?.IsPublic == true) == true);
            var start = director?.Methods.FirstOrDefault(m => m.Name == "Start" && m.HasBody)?.Body.Instructions.ToList();
            int setCredit = start?.FindLastIndex(i => CalledName(i) == "set_interactableCredit") ?? -1;
            int pre = start?.FindIndex(i => i.OpCode == Cil.OpCodes.Ldsfld && (i.Operand as Cecil.FieldReference)?.Name == "onPrePopulateSceneServer") ?? -1;
            int populate = start?.FindIndex(i => CalledName(i) == "PopulateScene") ?? -1;
            Check("Final review: SceneDirector.Start sets interactableCredit, then fires onPrePopulateSceneServer, then spends it in PopulateScene",
                setCredit >= 0 && pre > setCredit && populate > pre);
            var isc = FindType(RoR2Dll, "RoR2.InteractableSpawnCard");
            Check("InteractableSpawnCard has a public bool field skipSpawnWhenSacrificeArtifactEnabled", isc?.Fields.Any(f =>
                f.Name == "skipSpawnWhenSacrificeArtifactEnabled" && f.IsPublic && f.FieldType.FullName == "System.Boolean") == true);
            var iscSpawn = isc?.Methods.FirstOrDefault(m => m.Name == "Spawn" && m.HasBody)?.Body.Instructions;
            Check("#12: InteractableSpawnCard.Spawn refuses a card with that flag when Sacrifice is on", iscSpawn != null
                && iscSpawn.Any(i => i.OpCode == Cil.OpCodes.Ldfld && (i.Operand as Cecil.FieldReference)?.Name == "skipSpawnWhenSacrificeArtifactEnabled")
                && iscSpawn.Any(i => CalledName(i) == "get_sacrificeArtifactDef"
                    || (i.OpCode == Cil.OpCodes.Ldsfld && (i.Operand as Cecil.FieldReference)?.Name == "Sacrifice")));
            // sacrificeArtifactDef is a property over this field; the plugin reads the field.
            Check("RoR2Content.Artifacts.Sacrifice is a static ArtifactDef field", FindType(RoR2Dll, "RoR2.RoR2Content")?.NestedTypes
                .FirstOrDefault(t => t.Name == "Artifacts")?.Fields.Any(f => f.Name == "Sacrifice" && f.IsStatic && f.FieldType.FullName == "RoR2.ArtifactDef") == true);
            Check("DirectorSpawnRequest(SpawnCard, DirectorPlacementRule, Xoroshiro128Plus) exists", FindType(RoR2Dll, "RoR2.DirectorSpawnRequest")?.Methods.Any(m =>
                m.IsConstructor && m.IsPublic && m.Parameters.Select(p => p.ParameterType.FullName)
                    .SequenceEqual(new[] { "RoR2.SpawnCard", "RoR2.DirectorPlacementRule", "Xoroshiro128Plus" })) == true);
            Check("DirectorCore.TrySpawnObject(DirectorSpawnRequest) returns a GameObject", FindType(RoR2Dll, "RoR2.DirectorCore")?.Methods.Any(m =>
                m.Name == "TrySpawnObject" && m.IsPublic && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "RoR2.DirectorSpawnRequest"
                && m.ReturnType.FullName == "UnityEngine.GameObject") == true);
            var run = FindType(RoR2Dll, "RoR2.Run");
            Check("Run.stageRng is a public field", run?.Fields.Any(f => f.Name == "stageRng" && f.IsPublic && f.FieldType.FullName == "Xoroshiro128Plus") == true);
            Check("Run.GetDifficultyScaledCost(int) exists", run?.Methods.Any(m =>
                m.Name == "GetDifficultyScaledCost" && m.IsPublic && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "System.Int32") == true);
            Check("Run.participatingPlayerCount exists", run?.Properties.Any(p => p.Name == "participatingPlayerCount" && p.GetMethod.IsPublic) == true);
            var purchase = FindType(RoR2Dll, "RoR2.PurchaseInteraction");
            foreach (var field in new[] { "costType", "cost", "automaticallyScaleCostWithDifficulty" })
                Check("PurchaseInteraction has a public field " + field, purchase?.Fields.Any(f => f.Name == field && f.IsPublic) == true);
            Check("PurchaseInteraction has a Networkcost property with a setter", purchase?.Properties.Any(p => p.Name == "Networkcost" && p.SetMethod != null) == true);
            Check("SceneInfo.groundNodes is a property", FindType(RoR2Dll, "RoR2.SceneInfo")?.Properties.Any(p => p.Name == "groundNodes") == true);
            // Xoroshiro128Plus lives in another of the game's assemblies: resolve it through the field's type.
            var xoro = run?.Fields.FirstOrDefault(f => f.Name == "stageRng")?.FieldType.Resolve();
            Check("Xoroshiro128Plus has nextUlong and nextNormalizedFloat", xoro != null
                && xoro.Properties.Any(p => p.Name == "nextUlong") && xoro.Properties.Any(p => p.Name == "nextNormalizedFloat"));
        }
    }
}
