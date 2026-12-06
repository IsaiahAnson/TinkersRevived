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
        public static readonly string[] Modes = { "meta", "settings", "art", "slots" };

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
        static string ShippedDll => Path.Combine(root, @"bin\Release\netstandard2.1\TinkersRevived.dll");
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
            foreach (var module in new[] { "Core", "ContentManagement", "Items", "Language" })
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
            Check("BepInPlugin is (com.Mentalize.TinkersRevived, Tinkers Revived, 0.1.0)",
                pa.SequenceEqual(new[] { "com.Mentalize.TinkersRevived", "Tinkers Revived", "0.1.0" }));

            var deps = plugin.CustomAttributes.Where(a => a.AttributeType.FullName == "BepInEx.BepInDependency")
                .Select(a => (guid: a.ConstructorArguments[0].Value as string,
                              hard: a.ConstructorArguments.Count < 2 || Convert.ToInt32(a.ConstructorArguments[1].Value) == 1))
                .ToList();
            Check("hard dependency on com.ThinkInvisible.TinkersSatchel", deps.Any(d => d.guid == "com.ThinkInvisible.TinkersSatchel" && d.hard));
            foreach (var module in new[] { "Core", "ContentManagement", "Items", "Language" })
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
            Check("manifest version_number is 0.1.0", Field("version_number") == "0.1.0");
            Check("manifest description is under 250 characters", Field("description").Length > 0 && Field("description").Length < 250);
            foreach (var dep in new[] { "ThinkInvis-TinkersSatchel-6.0.1", "RiskofThunder-R2API_Core-5.3.0", "RiskofThunder-R2API_ContentManagement-1.1.0",
                                        "RiskofThunder-R2API_Items-1.0.8", "RiskofThunder-R2API_Language-1.1.0" })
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

                var path2 = Path.Combine(dir, "out-of-range.cfg");
                File.WriteAllText(path2, "[Artifact of Reconfiguration]\nExtraSlots = 50\nExtraEquipmentSpawns = -4\nMultishopChance = 3\n");
                var s2 = Settings.Bind(new ConfigFile(path2, true));
                Check("ExtraSlots above 10 reads back as 10", s2.ExtraSlots == 10);
                Check("ExtraEquipmentSpawns below 0 reads back as 0", s2.ExtraEquipmentSpawns == 0);
                Check("MultishopChance above 1 reads back as 1", s2.MultishopChance == 1f);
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
            Check("the three Addressables keys match the key lines of tools\\asset-paths.txt",
                keys.Count == 3 && new HashSet<string> { AssetPaths.EquipmentBarrelCard, AssetPaths.EquipmentMultishopCard, AssetPaths.PlaceholderIcon }.SetEquals(keys));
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
    }
}
