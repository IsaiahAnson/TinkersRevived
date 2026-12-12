// Mode "displays": item displays on newer survivors (#31). TinkersSatchel 6.0.1 gives its items display rules for the 13
// survivors it knew. The patch adds Seeker's rules to each item's R2API rule dictionary after the setup loop of
// TinkersSatchel's plugin start, before R2API reads them. Runs on the stand-ins in DisplayStandIns.cs, checks the Seeker table, then ties every
// member it relies on to the real TinkersSatchel.dll, R2API.Items.dll and RoR2.dll.
using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RoR2;
using ThinkInvisible.TinkersSatchel;
using TinkersSatchelUnofficialPatch;
using UnityEngine;
using Cecil = Mono.Cecil;
using Cil = Mono.Cecil.Cil;

namespace PatchTest
{
    public static partial class Program
    {
        static void Displays()
        {
            var me = typeof(Program).Assembly;
            DisplaysFill(me, typeof(string).Assembly);
            DisplaysSettings();
            DisplaysTable();
            DisplaysReal();
        }

        static void DisplaysFill(Assembly me, Assembly other)
        {
            var awake = typeof(TinkersSatchelPlugin).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance);
            var loop = typeof(ThinkInvisible.TinkersSatchel.Module).GetMethod("SetupAll_PluginAwake");
            var a = new ShownA { idrPrefab = "prefab A" };
            var b = new ShownB { idrPrefab = "prefab B" };
            var d = new HadD { idrPrefab = "prefab D" };
            var e = new NoPrefabE();
            var f = new GearF { idrPrefab = "prefab F" };
            ShownA.instance = a; ShownB.instance = b; OffC.instance = null; HadD.instance = d; NoPrefabE.instance = e; GearF.instance = f;
            a.Rules.Add("CommandoBody", new ItemDisplayRule { childName = "Chest", followerPrefab = "prefab A" });
            d.Rules.Add("SeekerBody", new ItemDisplayRule { childName = "TinkersSatchel's own" });

            var saved = ItemDisplays.Bodies;
            ItemDisplays.Bodies = new[] { ("SeekerBody", "Seeker", new[] {
                new ItemDisplays.Rule("ShownA", "Pelvis", 0.1f, -0.2f, 0.3f, 10f, 20f, 30f, 0.25f),
                new ItemDisplays.Rule("ShownB", "Head", 1f, 2f, 3f, 0f, 90f, 180f, 2f),
                new ItemDisplays.Rule("OffC", "Head", 0f, 0f, 0f, 0f, 0f, 0f, 1f),
                new ItemDisplays.Rule("HadD", "Head", 0f, 0f, 0f, 0f, 0f, 0f, 1f),
                new ItemDisplays.Rule("NoPrefabE", "Head", 0f, 0f, 0f, 0f, 0f, 0f, 1f),
                new ItemDisplays.Rule("Gone", "Head", 0f, 0f, 0f, 0f, 0f, 0f, 1f),
                new ItemDisplays.Rule("GearF", "Pack", 0.5f, 0.5f, 0.5f, 0f, 0f, 0f, 0.15f) }) };
            ItemDisplays.PrefabOf = (t, inst) => t.GetProperty(ItemDisplays.PrefabProperty).GetValue(inst, null);
            ItemDisplays.Reset();
            var h = new Harmony("patchtest.displays");
            try
            {
                ItemDisplays.Apply(h, other, me);
                Check("displays: a TinkersSatchel without its setup loop gets one 'not applied' line and nothing is patched",
                    CountLogged("Item displays on newer survivors: TinkersSatchel's setup loop isn't there (TinkersSatchel changed?), not applied") == 1 && !HasPatch(awake) && !HasPatch(loop));
                Check("displays: a TinkersSatchel whose item base has no rule dictionary is refused",
                    ItemDisplays.Resolve(other, me) == "TinkersSatchel's item display rules aren't the expected shape (TinkersSatchel changed?)");
                Check("displays: a game without the item display rule is refused",
                    ItemDisplays.Resolve(me, other) == "the game's item display rule isn't the expected shape (the game changed?)");
                Check("displays: the shapes are found (the item base's displayRules, its Add and TryGetRules, the rule's fields and ParentedPrefab)",
                    ItemDisplays.Resolve(me, me) == null && ItemDisplays.RulesFieldOf(typeof(GearF))?.DeclaringType == typeof(ThinkInvisible.TinkersSatchel.Equipment));

                TinkersSatchelPlugin.Rest = () => new ThinkInvisible.TinkersSatchel.Module[] { ShownA.instance, ShownB.instance, OffC.instance, HadD.instance, NoPrefabE.instance, GearF.instance }.Where(m => m != null).ToArray();
                var plugin = new TinkersSatchelPlugin();
                plugin.Load();
                Check("displays: unpatched, TinkersSatchel's start gives Seeker nothing (the problem)",
                    !a.Rules.Rules.ContainsKey("SeekerBody") && !b.Rules.Rules.ContainsKey("SeekerBody") && !f.Rules.Rules.ContainsKey("SeekerBody"));

                ItemDisplays.Apply(h, me, me);
                Check("displays: patched as a postfix on the setup loop TinkersSatchel's start runs (Module.SetupAll_PluginAwake), never on Awake itself, and nothing is added before it runs",
                    HasPatch(loop) && !HasPatch(awake) && !a.Rules.Rules.ContainsKey("SeekerBody") && !Logged("Seeker gets"));
                int awoke = TinkersSatchelPlugin.Awoke;
                plugin.Load();
                var ra = a.Rules.Rules.TryGetValue("SeekerBody", out var x) ? x : new ItemDisplayRule[0];
                Check("displays: TinkersSatchel's own start still runs first",
                    TinkersSatchelPlugin.Awoke == awoke + 1);
                Check("displays: an item gets one Seeker rule in TinkersSatchel's shape: a parented copy of its own display prefab, no address",
                    ra.Length == 1 && ra[0].ruleType == ItemDisplayRuleType.ParentedPrefab && Equals(ra[0].followerPrefab, "prefab A") && ra[0].followerPrefabAddress == null);
                Check("displays: ...on the table's bone, at its position and angles, with its scale on all three axes",
                    ra.Length == 1 && ra[0].childName == "Pelvis" && ra[0].localPos.Equals(new Vector3(0.1f, -0.2f, 0.3f))
                    && ra[0].localAngles.Equals(new Vector3(10f, 20f, 30f)) && ra[0].localScale.Equals(new Vector3(0.25f, 0.25f, 0.25f)));
                var rb = b.Rules.Rules.TryGetValue("SeekerBody", out x) ? x : new ItemDisplayRule[0];
                Check("displays: each item gets its own row",
                    rb.Length == 1 && rb[0].childName == "Head" && Equals(rb[0].followerPrefab, "prefab B") && rb[0].localAngles.Equals(new Vector3(0f, 90f, 180f)));
                var rf = f.Rules.Rules.TryGetValue("SeekerBody", out x) ? x : new ItemDisplayRule[0];
                Check("displays: an equipment gets one too (TinkersSatchel's equipment keeps its own rule dictionary)",
                    rf.Length == 1 && rf[0].childName == "Pack" && Equals(rf[0].followerPrefab, "prefab F"));
                Check("displays: the item's other bodies are left as they were",
                    a.Rules.Rules.Count == 2 && a.Rules.Rules["CommandoBody"].Single().childName == "Chest");
                Check("displays: an item turned off in TinkersSatchel's config (no instance) is skipped", ItemDisplays.Off == 1);
                Check("displays: a body the item already has rules for is left as TinkersSatchel has it",
                    ItemDisplays.Kept == 1 && d.Rules.Rules["SeekerBody"].Single().childName == "TinkersSatchel's own");
                Check("displays: an item with no display prefab, and a class TinkersSatchel doesn't have, count as not found and get nothing",
                    ItemDisplays.Missing == 2 && !e.Rules.Rules.ContainsKey("SeekerBody"));
                Check("displays: one line says what Seeker got, as a warning when something wasn't found",
                    CountLogged("Item displays on newer survivors: Seeker gets 3 of TinkersSatchel's item displays, 1 skipped (turned off in TinkersSatchel's config), 1 left as TinkersSatchel has them, 2 not found (TinkersSatchel changed?)") == 1);

                int addedOnce = ItemDisplays.Added, saidOnce = CountLogged("Item displays on newer survivors: Seeker gets");
                plugin.Load();
                Check("displays: the rules go in once: a later run of the setup loop adds nothing and says nothing more",
                    saidOnce == 1 && ItemDisplays.Added == addedOnce && CountLogged("Item displays on newer survivors: Seeker gets") == 1);
                Check("displays: a list of modules with no displays (the early call's three) doesn't count as the items' call",
                    !ItemDisplays.HoldsDisplays(new ThinkInvisible.TinkersSatchel.Module[] { new EarlyModule(), new EarlyModule(), new EarlyModule() })
                    && ItemDisplays.HoldsDisplays(new ThinkInvisible.TinkersSatchel.Module[] { new EarlyModule(), a }.Where(m => m != null)));
                Check("displays: no patch sits on a TinkersSatchel method that finds its classes by its caller",
                    Preloader.PatchedCallerReaders(me).Count == 0);
                var other2 = new Harmony("patchtest.displays.other");
                other2.Patch(awake, postfix: new HarmonyMethod(typeof(Program).GetMethod(nameof(NothingAfter), BindingFlags.NonPublic | BindingFlags.Static)));
                Check("displays: ...and a patch on Awake is found and named, so the log can say why the items would go missing",
                    Preloader.PatchedCallerReaders(me).SequenceEqual(new[] { "TinkersSatchelPlugin.Awake" }));
                other2.UnpatchSelf();

                ItemDisplays.Reset();
                ItemDisplays.Bodies = new[] { ("SeekerBody", "Seeker", new[] { new ItemDisplays.Rule("ShownA", "Pelvis", 0f, 0f, 0f, 0f, 0f, 0f, 1f) }) };
                var a2 = new ShownA { idrPrefab = "prefab A2" };
                ShownA.instance = a2;
                plugin.Load();
                Check("displays: with everything found, the line is info and names only what Seeker got",
                    CountLogged("Item displays on newer survivors: Seeker gets 1 of TinkersSatchel's item displays") == 1 && ItemDisplays.Added == 1 && ItemDisplays.Missing == 0);

                ItemDisplays.Reset();
                var a3 = new ShownA { idrPrefab = "prefab A3" };
                a3.Rules.Throw = true;
                ShownA.instance = a3;
                awoke = TinkersSatchelPlugin.Awoke;
                Check("displays: when adding a rule throws, one 'stopped' line (said once), and TinkersSatchel's start still finishes",
                    NoThrow(plugin.Load) && TinkersSatchelPlugin.Awoke == awoke + 1
                    && CountLogged("Item displays on newer survivors: stopped: rule dictionary broke (said once); TinkersSatchel's own displays are as before") == 1);
                a3.Rules.Throw = false;
                plugin.Load();
                Check("displays: once stopped, it adds nothing more", !a3.Rules.Rules.ContainsKey("SeekerBody") && CountLogged("stopped: rule dictionary broke") == 1);
            }
            finally
            {
                h.UnpatchSelf();
                TinkersSatchelPlugin.Rest = null;
                ItemDisplays.Bodies = saved;
                ItemDisplays.PrefabOf = null;
                ItemDisplays.Reset();
            }
        }

        static void DisplaysSettings()
        {
            var visuals = Settings.All.Where(e => e.section == Settings.Visuals).Select(e => e.key + "=" + e.value).ToList();
            Check("displays: the switch is in section 7 (Missing visuals), on by default, after the Cardboard Box icon",
                visuals.SkipWhile(k => k != "PackBoxClosedIcon=True").Skip(1).FirstOrDefault() == "NewSurvivorDisplays=True");
            Check("displays: it says visuals only, every PC",
                Settings.All.Single(e => e.key == "NewSurvivorDisplays").description is string s && s.Contains("Visuals only") && s.Contains("Every PC"));
            var dflt = Settings.Defaults();
            var csOn = CompatShieldState.From(FakeCompatShield(true, true, true, true, true, true), true);
            Check("displays: CompatShield has none, so the plan keeps it with all of CompatShield on", dflt.NewSurvivorDisplays && Plan.For(dflt, csOn).NewSurvivorDisplays);
            Check("displays: turned off, it stays off", !Plan.For(new Settings { NewSurvivorDisplays = false }, csOn).NewSurvivorDisplays);
            Check("displays: the summary line lists it", dflt.Summary().Contains("NewSurvivorDisplays=True"));
        }

        static void DisplaysTable()
        {
            var rules = SeekerDisplays.Rules;
            var bones = new[] { "Chest", "HandL", "HandR", "Head", "Pack", "Pelvis", "UpperArmL" };
            Check("displays table: one survivor so far, Seeker, keyed by its body prefab name SeekerBody",
                ItemDisplays.Bodies.Length == 1 && ItemDisplays.Bodies[0].Body == "SeekerBody" && ItemDisplays.Bodies[0].Name == "Seeker" && ItemDisplays.Bodies[0].Rules == rules);
            Check("displays table: 31 rules, one per TinkersSatchel class",
                rules.Length == 31 && rules.Select(r => r.Class).Distinct().Count() == 31);
            Check("displays table: each on one of the bones the in-game tuning used (Chest, HandL, HandR, Head, Pack, Pelvis, UpperArmL)",
                rules.All(r => bones.Contains(r.Child)) && bones.All(bn => rules.Any(r => r.Child == bn)));
            Check("displays table: positions within 0.4 m of the bone, angles in 0 to 360, scales from 0.05 to 0.8",
                rules.All(r => new[] { r.X, r.Y, r.Z }.All(v => Math.Abs(v) <= 0.4f) && new[] { r.Pitch, r.Yaw, r.Roll }.All(v => v >= 0f && v < 360f)
                    && r.Scale >= 0.05f && r.Scale <= 0.8f));
            Check("displays table: RC Controller (Wrangler) is rounded to 0.2 on all three axes",
                rules.Single(r => r.Class == "Wrangler").Scale == 0.2f);
        }

        static void NothingAfter() { }

        static void DisplaysReal()
        {
            Real("displays real: TinkersSatchel", Plugin("TinkersSatchel.dll"), m =>
            {
                var plugin = m.GetType(ItemDisplays.PluginType);
                var awake = Method(plugin, "Awake");
                var module = m.GetType(ItemDisplays.LoopType);
                var hooked = Method(module, ItemDisplays.Hook);
                Check("displays real: the hooked method is Module.SetupAll_PluginAwake, static, with the modules to set up as its one parameter",
                    hooked != null && hooked.Name == "SetupAll_PluginAwake" && hooked.IsStatic && hooked.Parameters.Count == 1);
                Check("displays real: Awake finds TinkersSatchel's module classes through Module.InitAll, which reads Assembly.GetCallingAssembly, so Awake itself is never patched (on the game's Mono a patched Awake has another caller and no item is created)",
                    awake != null && Calls(awake).Any(c => c.Name == "InitAll")
                    && module != null && module.Methods.Any(x => x.Name == "InitAll" && x.HasBody && Calls(x).Any(c => c.Name == "GetCallingAssembly")));
                Check("displays real: ...and the hooked method doesn't read its caller",
                    hooked != null && hooked.HasBody && !Calls(hooked).Any(c => c.Name == "GetCallingAssembly" || c.Name == "InitAll"));
                // What a patch on the hooked method changes: its own GetExecutingAssembly, and GetCallingAssembly in what it calls.
                bool Reads(Cecil.MethodDefinition x) => Calls(x).Any(c => c.Name == "GetCallingAssembly" || c.Name == "GetExecutingAssembly");
                var readers = AllTypes(m).SelectMany(t => t.Methods).Where(x => x.HasBody && Reads(x)).ToList();
                var callees = hooked == null ? new string[0] : Calls(hooked).Where(c => c.DeclaringType.Scope == m).Select(c => c.Name).Distinct().ToArray();
                Check("displays real: ...nor does anything it calls, in any class's override (Setup steps), and the only methods that do are Module's Init ones",
                    hooked != null && !Reads(hooked) && callees.Length >= 3 && !readers.Any(x => callees.Contains(x.Name))
                    && readers.Count > 0 && readers.Where(x => Calls(x).Any(c => c.Name == "GetCallingAssembly"))
                        .All(x => x.DeclaringType.FullName == ItemDisplays.LoopType && Preloader.CallerReaders.Contains(x.Name)));
                if (hooked != null) Console.WriteLine("      reads its caller or itself: " + string.Join(", ", readers.Select(x => x.DeclaringType.Name + "." + x.Name).Distinct()) + "; the loop calls: " + string.Join(", ", callees));
                Check("displays real: TinkersSatchelPlugin.Awake is a private instance method that sets up every module (SetupAll_PluginAwake, twice) before it returns",
                    awake != null && awake.IsPrivate && !awake.IsStatic && awake.Parameters.Count == 0
                    && Calls(awake).Count(c => c.Name == "SetupAll_PluginAwake") == 2);
                var item = m.GetType(ItemDisplays.ItemBase);
                var equip = m.GetType(ItemDisplays.Namespace + "Equipment");
                bool Dict(Cecil.TypeDefinition t) => t?.Fields.FirstOrDefault(fl => fl.Name == ItemDisplays.RulesField) is Cecil.FieldDefinition fd
                    && !fd.IsStatic && fd.IsFamily && fd.FieldType.FullName == "R2API.ItemDisplayRuleDict";
                Check("displays real: Item and Equipment each declare a protected displayRules field of type R2API.ItemDisplayRuleDict", Dict(item) && Dict(equip));
                bool Hands(Cecil.TypeDefinition t, string custom, string def)
                {
                    var code = Body(Method(t, "SetupAttributes")).ToList();
                    int load = code.FindIndex(i => i.OpCode.Code == Cil.Code.Ldfld && ((Cecil.FieldReference)i.Operand).Name == ItemDisplays.RulesField);
                    int make = code.FindIndex(i => i.OpCode.Code == Cil.Code.Newobj && i.Operand is Cecil.MethodReference r && r.DeclaringType.FullName == custom
                        && Params(r) == def + ",R2API.ItemDisplayRuleDict");
                    return load >= 0 && make == load + 1;
                }
                Check("displays real: each hands that dictionary itself to R2API in SetupAttributes (new CustomItem(ItemDef, dict), new CustomEquipment(EquipmentDef, dict))",
                    Hands(item, "R2API.CustomItem", "RoR2.ItemDef") && Hands(equip, "R2API.CustomEquipment", "RoR2.EquipmentDef"));

                bool Under(Cecil.TypeDefinition t, Cecil.TypeDefinition root)
                {
                    for (var b = t; b != null; b = b.BaseType?.Resolve()) if (b == root || b.FullName == root?.FullName) return true;
                    return false;
                }
                var classes = SeekerDisplays.Rules.Select(r => m.GetType(ItemDisplays.Namespace + r.Class)).ToList();
                Check("displays real: all 31 table classes are TinkersSatchel 6.0.1 items or equipment",
                    classes.All(t => t != null && (Under(t, item) || Under(t, equip))));
                Check("displays real: ...each with a public GameObject idrPrefab property (the display prefab its own rules use)",
                    classes.All(t => t?.Properties.FirstOrDefault(p => p.Name == ItemDisplays.PrefabProperty) is Cecil.PropertyDefinition p
                        && p.PropertyType.FullName == "UnityEngine.GameObject" && p.GetMethod?.IsPublic == true));
                Check("displays real: ...and its own CommandoBody rules on that prefab",
                    classes.All(t => t != null && t.Methods.Any(md => Body(md).Any(i => i.OpCode.Code == Cil.Code.Ldstr && (string)i.Operand == "CommandoBody")
                        && Body(md).Any(i => i.Operand is Cecil.MethodReference r && r.Name == "get_" + ItemDisplays.PrefabProperty))));
                var strings = AllTypes(m).SelectMany(t => t.Methods).SelectMany(Body).Where(i => i.OpCode.Code == Cil.Code.Ldstr).Select(i => (string)i.Operand).ToList();
                Check("displays real: TinkersSatchel has no Seeker rules of its own (no SeekerBody or mdlSeeker anywhere)",
                    !strings.Contains("SeekerBody") && !strings.Contains("mdlSeeker"));
            });

            Real("displays real: R2API.Items", Plugin("R2API.Items.dll"), m =>
            {
                var dict = m.GetType("R2API.ItemDisplayRuleDict");
                var add = dict?.Methods.FirstOrDefault(x => x.Name == "Add" && x.IsPublic && !x.IsStatic && Params(x) == "System.String,RoR2.ItemDisplayRule[]");
                var get = dict?.Methods.FirstOrDefault(x => x.Name == "TryGetRules" && x.IsPublic && !x.IsStatic && Params(x) == "System.String,RoR2.ItemDisplayRule[]&");
                Check("displays real: ItemDisplayRuleDict has public Add(string, ItemDisplayRule[]) and bool TryGetRules(string, out ItemDisplayRule[])",
                    add != null && get != null && get.ReturnType.FullName == "System.Boolean");
                Check("displays real: ...and TryGetRules is true only for a body it has (a key lookup)",
                    Calls(get).Any(c => c.Name == "ContainsKey"));
                bool Keeps(string type, string def)
                {
                    var ctor = m.GetType(type)?.Methods.FirstOrDefault(x => x.IsConstructor && !x.IsStatic && Params(x) == def + ",R2API.ItemDisplayRuleDict");
                    var code = Body(ctor).ToList();
                    int st = code.FindIndex(i => i.OpCode.Code == Cil.Code.Stfld && ((Cecil.FieldReference)i.Operand).Name == "ItemDisplayRules");
                    return st >= 1 && code[st - 1].OpCode.Code == Cil.Code.Ldarg_2;
                }
                Check("displays real: CustomItem and CustomEquipment keep the dictionary they're given, not a copy",
                    Keeps("R2API.CustomItem", "RoR2.ItemDef") && Keeps("R2API.CustomEquipment", "RoR2.EquipmentDef"));
                var api = m.GetType("R2API.ItemAPI");
                Check("displays real: ItemAPI hooks ItemDisplayRuleSet.Init (when the game builds its rule sets) to apply the dictionaries",
                    Calls(Method(api, "SetHooks")).Any(c => c.Name == "add_Init" && c.DeclaringType.FullName == "On.RoR2.ItemDisplayRuleSet"));
                var apply = api?.NestedTypes.FirstOrDefault(t => t.Name.Contains("AddingItemDisplayRulesToCharacterModels"));
                var next = Method(apply, "MoveNext");
                Check("displays real: ...where it reads each item's dictionary by the model's name or the body's name and sets that rule group",
                    Calls(next).Count(c => c.Name == "TryGetRules") >= 4 && Calls(next).Any(c => c.Name == "SetDisplayRuleGroup")
                    && Calls(next).Any(c => c.Name == "get_allBodyPrefabs"));
            });

            Real("displays real: the game", GameDll("RoR2.dll"), m =>
            {
                var rule = m.GetType(ItemDisplays.RuleType);
                Check("displays real: ItemDisplayRule is a struct with ruleType, a GameObject followerPrefab, a string childName and Vector3 localPos, localAngles and localScale",
                    rule?.IsValueType == true && FieldType(rule, "ruleType") == "RoR2.ItemDisplayRuleType" && FieldType(rule, "followerPrefab") == "UnityEngine.GameObject"
                    && FieldType(rule, "childName") == "System.String" && new[] { "localPos", "localAngles", "localScale" }.All(n => FieldType(rule, n) == "UnityEngine.Vector3"));
                var kind = m.GetType("RoR2.ItemDisplayRuleType");
                Check("displays real: ItemDisplayRuleType.ParentedPrefab is 0",
                    kind?.Fields.FirstOrDefault(fl => fl.Name == ItemDisplays.Parented)?.Constant is object c && Convert.ToInt32(c) == 0);
                var model = m.GetType("RoR2.CharacterModel");
                Check("displays real: CharacterModel uses followerPrefab when the rule's address isn't set (so leaving the address out is fine)",
                    model?.Methods.Any(md => Body(md).Any(i => i.Operand is Cecil.FieldReference fr && fr.Name == "followerPrefabAddress")
                        && Body(md).Any(i => i.Operand is Cecil.FieldReference fr && fr.Name == "followerPrefab")
                        && Calls(md).Any(cl => cl.Name == "RuntimeKeyIsValid")) == true);
                var init = Method(m.GetType("RoR2.ItemDisplayRuleSet"), "Init");
                Check("displays real: ItemDisplayRuleSet.Init is a static system initializer (it runs as the game loads its content, after the plugins start)",
                    init != null && init.IsStatic && init.CustomAttributes.Any(at => at.AttributeType.Name == "SystemInitializerAttribute"));
            });
        }
    }
}
