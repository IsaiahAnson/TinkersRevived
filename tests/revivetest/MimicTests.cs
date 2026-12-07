// Mostly-Tame Mimic: the pure rules (MimicRules), then the game facts they rely on, read from the real RoR2.dll.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TinkersRevived;
using Cecil = Mono.Cecil;
using Cil = Mono.Cecil.Cil;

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
            // Final review: the record of copies is updated as each change happens, so it matches the inventory even if a
            // later inventory-change handler (another mod's) throws.
            var record = new Dictionary<int, int> { [1] = 2 };
            MimicRules.Record(record, 1, -2);
            MimicRules.Record(record, 3, 1);
            Check("Record: a full removal drops the entry, a give adds one", !record.ContainsKey(1) && record[3] == 1 && record.Count == 1);
            MimicRules.Record(record, 3, -5);
            Check("Record: never keeps a zero or negative count", record.Count == 0);
            var recorded = new Dictionary<int, int>(given);
            foreach (var change in MimicRules.Diff(given, new[] { 1, 3, 3 })) MimicRules.Record(recorded, change.Key, change.Value);
            Check("Record over every Diff change turns the record into the pick counts", recorded.Count == 2 && recorded[1] == 1 && recorded[3] == 2);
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

            // ---------- the item: step aside, TinkersSatchel's naming, the built plugin ----------
            Check("StepAside.OriginalMimicName is TKSATMimic", StepAside.OriginalMimicName == "TKSATMimic");
            var tks = TinkersDll();
            if (tks == null) Skip("TinkersSatchel not installed in " + Plugins);
            else
            {
                var methods = Read(tks).MainModule.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody).ToList();
                Check("TinkersSatchel stores \"TKSAT\" into shortIdentifier", methods.Any(m =>
                {
                    var code = m.Body.Instructions;
                    for (int i = 0; i < code.Count; i++)
                        if (code[i].OpCode == Cil.OpCodes.Ldstr && code[i].Operand as string == "TKSAT"
                            && code.Skip(i + 1).Take(2).Any(n => Stores(n, "shortIdentifier"))) return true;
                    return false;
                }));
                var item = FindType(tks, "ThinkInvisible.TinkersSatchel.Item");
                Check("Item names its ItemDef shortIdentifier + class name (reads shortIdentifier, String.Concat, then Object.set_name)", item?.Methods.Any(m =>
                {
                    if (!m.HasBody) return false;
                    var code = m.Body.Instructions.ToList();
                    int read = code.FindIndex(i => (i.OpCode == Cil.OpCodes.Ldfld || i.OpCode == Cil.OpCodes.Ldsfld)
                        && (i.Operand as Cecil.FieldReference)?.Name == "shortIdentifier");
                    int concat = read < 0 ? -1 : code.FindIndex(read, i => CalledName(i) == "Concat"
                        && (i.Operand as Cecil.MethodReference)?.DeclaringType.FullName == "System.String");
                    int setName = concat < 0 ? -1 : code.FindIndex(concat, i => CalledName(i) == "set_name"
                        && (i.Operand as Cecil.MethodReference)?.DeclaringType.FullName == "UnityEngine.Object");
                    return setName > concat && concat > read && read >= 0;
                }) == true);
            }
            var mimicItem = File.Exists(ShippedDll) ? Read(ShippedDll).MainModule.GetType("TinkersRevived.MimicItem") : null;
            Check("built plugin has TinkersRevived.MimicItem", mimicItem != null);
            foreach (var name in new[] { "OnCatalogReady", "OnRuleBook", "OnAnyInventoryChanged" })
                Check($"MimicItem.{name} catches its own errors", mimicItem?.Methods.FirstOrDefault(m => m.Name == name)?.Body.HasExceptionHandlers == true);
            Check("MimicItem.OnRuleBook calls ItemMask.Remove", mimicItem?.Methods.FirstOrDefault(m => m.Name == "OnRuleBook")?.Body.Instructions
                .Any(i => CalledName(i) == "Remove" && (i.Operand as Cecil.MethodReference)?.DeclaringType.FullName == "RoR2.ItemMask") == true);

            // ---------- the copier (built plugin) ----------
            var copier = File.Exists(ShippedDll) ? Read(ShippedDll).MainModule.GetType("TinkersRevived.MimicCopier") : null;
            Check("built plugin has TinkersRevived.MimicCopier", copier != null);
            Check("MimicCopier.Reshuffle applies its changes through Inventory.InventoryChangedHandler (one change event)",
                CodeOf(copier, "Reshuffle").Any(i => CalledName(i) == "InventoryChangedHandler"));
            Check("Final review: MimicCopier.Apply records each change as it makes it (MimicRules.Record)",
                CodeOf(copier, "Apply").Any(i => CalledName(i) == "Record" && (i.Operand as Cecil.MethodReference)?.DeclaringType.Name == "MimicRules"));
            Check("Final review: MimicCopier.Reshuffle doesn't rebuild the record after the change event (no Clear)", copier != null
                && CodeOf(copier, "Reshuffle").Any() && !CodeOf(copier, "Reshuffle").Any(i => CalledName(i) == "Clear"));
            var permanent = new[] { "GiveItemPermanent", "RemoveItemPermanent", "GiveItem" };
            Check("MimicCopier and MimicItem never touch permanent items", copier != null && mimicItem != null
                && !AllMethods(copier).Concat(AllMethods(mimicItem)).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
                    .Any(i => permanent.Contains(CalledName(i)) && (i.Operand as Cecil.MethodReference)?.DeclaringType.FullName == "RoR2.Inventory"));
            Check("Review Focus 1: MimicCopier.OnChanged never gives or removes items (it only sets a flag)", copier != null
                && CodeOf(copier, "OnChanged").Any() && !CodeOf(copier, "OnChanged").Any(i => CalledName(i) == "GiveItemChanneled" || CalledName(i) == "RemoveItemChanneled"));
            Check("Review Focus 3: MimicCopier.FixedUpdate calls TearDown", CodeOf(copier, "FixedUpdate").Any(i => CalledName(i) == "TearDown"));
            Check("Review Focus 5: MimicCopier.FixedUpdate checks NetworkServer.active", CodeOf(copier, "FixedUpdate").Any(IsServerCheck));
            Check("Review Focus 5: MimicItem.OnAnyInventoryChanged checks NetworkServer.active", CodeOf(mimicItem, "OnAnyInventoryChanged").Any(IsServerCheck));
            Check("MimicItem.OnAnyInventoryChanged adds a MimicCopier", CodeOf(mimicItem, "OnAnyInventoryChanged").Any(i =>
                CalledName(i) == "AddComponent" && (i.Operand as Cecil.GenericInstanceMethod)?.GenericArguments.Any(a => a.Name == "MimicCopier") == true));
            foreach (var name in new[] { "FixedUpdate", "OnChanged", "Reshuffle" })
                Check($"MimicCopier.{name} catches its own errors", copier?.Methods.FirstOrDefault(m => m.Name == name)?.Body.HasExceptionHandlers == true);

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

            // Keeping Mimic out of drops when it's off (host only): Run.availableItems, trimmed in onServerRunSetRuleBookGlobal,
            // before the drop tables are built from it.
            var run = FindType(RoR2Dll, "RoR2.Run");
            Check("Run.onServerRunSetRuleBookGlobal is a static event of Action<Run, RuleBook>", run?.Events.Any(e => e.Name == "onServerRunSetRuleBookGlobal"
                && e.AddMethod.IsStatic && e.EventType.FullName == "System.Action`2<RoR2.Run,RoR2.RuleBook>") == true);
            Check("Run.availableItems is a public ItemMask field", run?.Fields.Any(f => f.Name == "availableItems" && f.IsPublic
                && f.FieldType.FullName == "RoR2.ItemMask") == true);
            var updated = run?.Methods.FirstOrDefault(m => m.Name == "OnRuleBookUpdated" && m.HasBody)?.Body.Instructions.ToList();
            int mask = updated?.FindIndex(i => CalledName(i) == "GenerateItemMask") ?? -1;
            int fire = updated?.FindIndex(i => i.OpCode == Cil.OpCodes.Ldsfld && (i.Operand as Cecil.FieldReference)?.Name == "onServerRunSetRuleBookGlobal") ?? -1;
            int active = updated?.FindIndex(i => CalledName(i) == "get_active" && (i.Operand as Cecil.MethodReference)?.DeclaringType.Name == "NetworkServer") ?? -1;
            Check("Review Focus 5: Run.OnRuleBookUpdated builds availableItems, then fires onServerRunSetRuleBookGlobal only after NetworkServer.active",
                mask >= 0 && fire > mask && active >= 0 && active < fire);
            var runStart = run?.Methods.FirstOrDefault(m => m.Name == "Start" && m.HasBody)?.Body.Instructions.ToList();
            int ruleBook = runStart?.FindIndex(i => CalledName(i) == "OnRuleBookUpdated") ?? -1;
            int dropTable = runStart?.FindIndex(i => CalledName(i) == "BuildDropTable") ?? -1;
            Check("Run.Start calls OnRuleBookUpdated before BuildDropTable", ruleBook >= 0 && dropTable > ruleBook);
            Check("Run.BuildDropTable reads availableItems", run?.Methods.FirstOrDefault(m => m.Name == "BuildDropTable" && m.HasBody)?.Body.Instructions
                .Any(i => i.OpCode == Cil.OpCodes.Ldfld && (i.Operand as Cecil.FieldReference)?.Name == "availableItems") == true);
            Check("ItemMask.Remove(ItemIndex) is a public instance method", FindType(RoR2Dll, "RoR2.ItemMask")?.Methods.Any(m => m.Name == "Remove"
                && m.IsPublic && !m.IsStatic && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "RoR2.ItemIndex") == true);
            var catalog = FindType(RoR2Dll, "RoR2.ItemCatalog");
            Check("ItemCatalog.FindItemIndex(string) is public static", catalog?.Methods.Any(m => m.Name == "FindItemIndex" && m.IsPublic && m.IsStatic
                && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "System.String") == true);
            Check("ItemCatalog.availability is a public static field", catalog?.Fields.Any(f => f.Name == "availability" && f.IsPublic && f.IsStatic) == true);
            foreach (var (field, type) in new[] { ("pickupModelPrefab", "UnityEngine.GameObject"), ("pickupIconSprite", "UnityEngine.Sprite") })
                Check($"ItemDef.{field} is a public {type} field", itemDef?.Fields.Any(f => f.Name == field && f.IsPublic && f.FieldType.FullName == type) == true);

            // The Inventory API the copier uses.
            var inventory = FindType(RoR2Dll, "RoR2.Inventory");
            foreach (var (name, args) in new[] {
                ("GiveItemChanneled", new[] { "RoR2.ItemIndex", "System.Int32" }), ("RemoveItemChanneled", new[] { "RoR2.ItemIndex", "System.Int32" }),
                ("GetItemCountPermanent", new[] { "RoR2.ItemIndex" }), ("GetItemCountChanneled", new[] { "RoR2.ItemIndex" }),
                ("GetItemCountEffective", new[] { "RoR2.ItemDef" }), ("InventoryChangedHandler", new[] { "System.Action`1<RoR2.Inventory>" }) })
                Check($"Inventory.{name}({string.Join(", ", args)}) is public", inventory?.Methods.Any(m => m.Name == name && m.IsPublic && !m.IsStatic
                    && m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(args)) == true);
            Check("Inventory.onInventoryChanged is an instance event of Action", inventory?.Events.Any(e => e.Name == "onInventoryChanged"
                && !e.AddMethod.IsStatic && e.AddMethod.IsPublic && e.EventType.FullName == "System.Action") == true);
            Check("Inventory.onInventoryChangedGlobal is a static event of Action<Inventory>", inventory?.Events.Any(e => e.Name == "onInventoryChangedGlobal"
                && e.AddMethod.IsStatic && e.AddMethod.IsPublic && e.EventType.FullName == "System.Action`1<RoR2.Inventory>") == true);
            Check("Inventory.itemAcquisitionOrder is a public readonly List<ItemIndex>", inventory?.Fields.Any(f => f.Name == "itemAcquisitionOrder"
                && f.IsPublic && f.IsInitOnly && f.FieldType.FullName == "System.Collections.Generic.List`1<RoR2.ItemIndex>") == true);
            var handler = inventory?.Methods.FirstOrDefault(m => m.Name == "InventoryChangedHandler" && m.HasBody);
            Check("Inventory.InventoryChangedHandler wraps the change in an InventoryChangeScope (one change event per call)", handler != null
                && (handler.Body.Variables.Any(v => v.VariableType.Name.Contains("InventoryChangeScope"))
                    || handler.Body.Instructions.Any(i => (i.Operand as Cecil.MemberReference)?.DeclaringType?.Name.Contains("InventoryChangeScope") == true)));
            var handle = inventory?.Methods.FirstOrDefault(m => m.Name == "HandleInventoryChanged" && m.HasBody)?.Body.Instructions;
            Check("Inventory.HandleInventoryChanged fires onInventoryChanged and onInventoryChangedGlobal", handle != null
                && handle.Any(i => i.OpCode == Cil.OpCodes.Ldfld && (i.Operand as Cecil.FieldReference)?.Name == "onInventoryChanged")
                && handle.Any(i => i.OpCode == Cil.OpCodes.Ldsfld && (i.Operand as Cecil.FieldReference)?.Name == "onInventoryChangedGlobal"));
            var xoro = run?.Fields.FirstOrDefault(f => f.Name == "stageRng")?.FieldType.Resolve();
            Check("Xoroshiro128Plus has RangeInt(int, int) and nextNormalizedFloat", xoro != null
                && xoro.Methods.Any(m => m.Name == "RangeInt" && m.Parameters.Count == 2 && m.Parameters.All(p => p.ParameterType.FullName == "System.Int32"))
                && xoro.Properties.Any(p => p.Name == "nextNormalizedFloat"));
        }

        // A type's methods with those of its compiler-generated nested types (lambdas, local functions).
        static IEnumerable<Cecil.MethodDefinition> AllMethods(Cecil.TypeDefinition type) =>
            type == null ? Enumerable.Empty<Cecil.MethodDefinition>() : type.Methods.Concat(type.NestedTypes.SelectMany(AllMethods));

        // The code of one method plus the lambdas and local functions written inside it (named "<Method>...").
        static IEnumerable<Cil.Instruction> CodeOf(Cecil.TypeDefinition type, string method) =>
            AllMethods(type).Where(m => m.HasBody && (m.Name == method || m.Name.StartsWith("<" + method + ">"))).SelectMany(m => m.Body.Instructions);

        static bool IsServerCheck(Cil.Instruction i) =>
            CalledName(i) == "get_active" && (i.Operand as Cecil.MethodReference)?.DeclaringType.Name == "NetworkServer";
    }
}
