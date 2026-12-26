// Offline checks for TinkersSatchel Unofficial Patch. One mode per process (Harmony patches last for the whole process):
//   patchtest.exe <mode>     modes: hooks isolation autoconfig language guards stepaside settings loadpath census lookup rebuild removed
// Each mode drives the patch on stand-ins (StandIns.cs), then reads the real TinkersSatchel.dll, RoR2.dll and
// MMHOOK_RoR2.dll with Cecil to check the shapes the patch relies on. A real DLL that is missing or disabled (.old) gives
// SKIP lines. Only a game launch confirms the patch in the game; these checks can't run Unity or RoR2 code.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Logging;
using HarmonyLib;
using MonoMod.RuntimeDetour.HookGen;
using RoR2;
using ThinkInvisible.TinkersSatchel;
using TinkersSatchelUnofficialPatch;
using Module = ThinkInvisible.TinkersSatchel.Module;
using Cecil = Mono.Cecil;
using Cil = Mono.Cecil.Cil;

namespace PatchTest
{
    public static partial class Program
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public static readonly string[] Modes = { "hooks", "isolation", "autoconfig", "language", "guards", "stepaside", "settings", "loadpath", "census", "lookup", "rebuild", "removed", "meleefit", "gaps", "gofaster", "visuals", "ideas", "intent", "displays" };

        static int failures, skips;
        static readonly List<string> logs = new List<string>();
        static string profile, managed;

        static int Main(string[] args)
        {
            profile = Environment.GetEnvironmentVariable("PATCHTEST_PROFILE") ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Thunderstore Mod Manager\DataFolder\RiskOfRain2\profiles\Default\BepInEx");
            managed = Environment.GetEnvironmentVariable("PATCHTEST_MANAGED") ?? @"C:\Program Files (x86)\Steam\steamapps\common\Risk of Rain 2\Risk of Rain 2_Data\Managed";
            var core = Path.Combine(profile, "core");
            // Like BepInEx: BepInEx's own Mono.Cecil and MonoMod for any version asked for; Unity's DLLs only from the game.
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
            {
                var name = new AssemblyName(e.Name).Name;
                var fromCore = Path.Combine(core, name + ".dll");
                if (File.Exists(fromCore)) return Assembly.LoadFrom(fromCore);
                var fromGame = Path.Combine(managed, name + ".dll");
                if ((name.StartsWith("UnityEngine") || name == "netstandard") && File.Exists(fromGame)) return Assembly.LoadFrom(fromGame);
                return null;
            };
            BepInEx.Logging.Logger.Listeners.Add(new Listener(logs));

            var mode = args.Length > 0 ? args[0] : Environment.GetEnvironmentVariable("PATCHTEST_MODE");
            if (mode == "modes")
            {
                Console.WriteLine(string.Join(" ", Modes));   // tools\run_tests.ps1 reads this
                return 0;
            }
            Console.WriteLine($"== {mode}");
            try
            {
                switch (mode)
                {
                    case "hooks": Hooks(); break;
                    case "isolation": Isolation(); break;
                    case "autoconfig": AutoConfig(); break;
                    case "language": LanguageRefresh(); break;
                    case "guards": Guards(); break;
                    case "stepaside": StepAside(); break;
                    case "settings": SettingsFile(); break;
                    case "loadpath": LoadPath(); break;
                    case "census": Census(); break;
                    case "lookup": Lookup(); break;
                    case "rebuild": Rebuild(); break;
                    case "removed": Removed(); break;
                    case "meleefit": MeleeFit(); break;
                    case "gaps": Gaps(); break;
                    case "gofaster": GoFasterMode(); break;
                    case "visuals": Visuals(); break;
                    case "ideas": Ideas(); break;
                    case "intent": Intent(); break;
                    case "displays": Displays(); break;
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

        static bool Logged(string part) => logs.Any(l => l.Contains(part));
        static int CountLogged(string part) => logs.Count(l => l.Contains(part));

        static Exception Catch(Action a)
        {
            try { a(); return null; }
            catch (Exception e) { return e; }
        }

        static bool NoThrow(Action a)
        {
            var e = Catch(a);
            if (e != null) Console.WriteLine("      threw: " + e.GetType().Name + ": " + e.Message);
            return e == null;
        }

        static void CallLanguage(string name, bool force = false) =>
            typeof(Language).GetMethod("SetCurrentLanguage", Any).Invoke(null, new object[] { name, force });

        static string Plugin(string file)
        {
            var dir = Path.Combine(profile, "plugins");
            return Directory.Exists(dir) ? Directory.GetFiles(dir, file, SearchOption.AllDirectories).FirstOrDefault() : null;
        }

        static string GameDll(string file)
        {
            var p = Path.Combine(managed, file);
            return File.Exists(p) ? p : null;
        }

        // InMemory: never hold a lock on a file the game or the mod manager may want.
        static Cecil.ModuleDefinition ReadDll(string path) =>
            Cecil.ModuleDefinition.ReadModule(path, new Cecil.ReaderParameters { InMemory = true });

        /// <summary>Runs body over a real DLL, or prints SKIP when it isn't there (a disabled mod's file ends in .old).</summary>
        static void Real(string what, string path, Action<Cecil.ModuleDefinition> body)
        {
            if (path == null) { Skip(what + ": file not found"); return; }
            using (var m = ReadDll(path)) body(m);
        }

        static void Real2(string what, string a, string b, Action<Cecil.ModuleDefinition, Cecil.ModuleDefinition> body)
        {
            if (a == null || b == null) { Skip(what + ": file not found"); return; }
            using (var ma = ReadDll(a))
            using (var mb = ReadDll(b)) body(ma, mb);
        }

        static IEnumerable<Cil.Instruction> Body(Cecil.MethodDefinition md) =>
            md?.HasBody == true ? md.Body.Instructions : Enumerable.Empty<Cil.Instruction>();

        static IEnumerable<Cecil.MethodReference> Calls(Cecil.MethodDefinition md) =>
            Body(md).Where(i => i.OpCode.Code == Cil.Code.Call || i.OpCode.Code == Cil.Code.Callvirt).Select(i => i.Operand).OfType<Cecil.MethodReference>();

        static string Params(Cecil.MethodReference r) => string.Join(",", r.Parameters.Select(p => p.ParameterType.FullName));

        static Cecil.MethodDefinition Method(Cecil.TypeDefinition t, string name) => t?.Methods.FirstOrDefault(m => m.Name == name);

        static IEnumerable<Cecil.TypeDefinition> AllTypes(Cecil.ModuleDefinition m)
        {
            var stack = new Stack<Cecil.TypeDefinition>(m.Types);
            while (stack.Count > 0)
            {
                var t = stack.Pop();
                yield return t;
                foreach (var n in t.NestedTypes) stack.Push(n);
            }
        }

        /// <summary>Checks a "Type kind name(parameters)" spec against a real DLL, looking through base types in that DLL.</summary>
        static bool SpecExists(Cecil.ModuleDefinition game, string spec)
        {
            var parts = spec.Split(new[] { ' ' }, 3);
            for (var t = game.GetType(parts[0]); t != null; t = t.BaseType?.Scope == game ? t.BaseType.Resolve() : null)
            {
                switch (parts[1])
                {
                    case "property": if (t.Properties.Any(p => p.Name == parts[2] && p.GetMethod != null)) return true; break;
                    case "field": if (t.Fields.Any(f => f.Name == parts[2])) return true; break;
                    case "method":
                        var name = parts[2].Substring(0, parts[2].IndexOf('('));
                        var args = parts[2].Substring(name.Length + 1).TrimEnd(')');
                        if (t.Methods.Any(m => m.Name == name && Params(m) == args)) return true;
                        break;
                }
            }
            return false;
        }

        sealed class Listener : ILogListener
        {
            readonly List<string> sink;
            public Listener(List<string> s) { sink = s; }
            public void LogEvent(object sender, LogEventArgs e)
            {
                var line = $"[{e.Level}:{e.Source.SourceName}] {e.Data}";
                sink.Add(line);
                Console.WriteLine("      log " + line);
            }
            public void Dispose() { }
        }

        // ---------- hooks: OutdatedHookGuard against the real MonoMod ----------

        public delegate void OrigLangOld(string name);
        public delegate void HookLangOld(OrigLangOld orig, string name);   // the shape before game 1.5
        public delegate void OrigLang(string name, bool force);
        public delegate void HookLang(OrigLang orig, string name, bool force);
        public delegate void OrigZoneOld(MapZone self, object other);
        public delegate void HookZoneOld(OrigZoneOld orig, MapZone self, object other);   // void: the shape before game 1.5
        public delegate void OrigRel(object providers);
        public delegate void HookRel(OrigRel orig, object providers);

        static int hookRuns;
        static void OldLangHook(OrigLangOld orig, string name) { }
        static void LangHook(OrigLang orig, string name, bool force) { hookRuns++; orig(name, force); }
        static void OldZoneHook(OrigZoneOld orig, MapZone self, object other) { }
        static void RelHook(OrigRel orig, object providers) { hookRuns++; orig(providers); }

        static string onAddThrows;   // "typeload", "other" or null
        static Exception thrownByOnAdd;
        static bool OnAddHandler(MethodBase method, Delegate hook)
        {
            if (onAddThrows == null || method.Name != "SetItemRelationships") return true;
            thrownByOnAdd = onAddThrows == "typeload"
                // the text the game logged for Timelost Rum's hook on 1.5.1
                ? new TypeLoadException("Could not resolve type with token 01000156 from typeref (expected class 'orig_FireProjectile' in assembly '')")
                : (Exception)new InvalidOperationException("an unrelated error from an OnAdd handler");
            throw thrownByOnAdd;
        }

        static void Hooks()
        {
            var h = new Harmony("patchtest.hooks");
            var me = typeof(Program).Assembly;
            int refreshStarts = 0;
            OutdatedHookGuard.Apply(h, me, true, () => refreshStarts++);
            Check("hooks: the start line is logged", Logged("Outdated hooks: a TinkersSatchel hook that doesn't match this game version is skipped and logged"));
            Check("hooks: Add, Modify, Remove and Unmodify each get one prefix", new[] { "Add", "Modify", "Remove", "Unmodify" }
                .All(n => Harmony.GetPatchInfo(OutdatedHookGuard.Target(n))?.Prefixes.Count(p => p.owner == h.Id) == 1));

            var lang = typeof(Language).GetMethod("SetCurrentLanguage", Any);
            var zone = typeof(MapZone).GetMethod("TryZoneStart");
            var rel = typeof(ItemCatalog).GetMethod("SetItemRelationships");

            // TinkersSatchel's language hook: (orig, string) against the game's (string, bool)
            var direct = Catch(() => new MonoMod.RuntimeDetour.Hook(lang, new HookLangOld(OldLangHook)));
            Check("hooks: MonoMod itself refuses the old language hook shape (what the guard is for)", direct is InvalidOperationException && OutdatedHookGuard.IsOutdated(direct));
            Check("hooks: an outdated hook from the owner is skipped, not thrown", NoThrow(() => HookEndpointManager.Add(lang, new HookLangOld(OldLangHook))));
            Check("hooks: ...counted and logged with hook and target", OutdatedHookGuard.SkippedAdds == 1
                && Logged("Skipped a hook that doesn't match this game version: Program.OldLangHook -> RoR2.Language.SetCurrentLanguage"));
            Check("hooks: the language hook that can't fit starts the item text refresh", refreshStarts == 1);
            Check("hooks: the generic Add<T> that MMHOOK calls goes through the guard too",
                NoThrow(() => HookEndpointManager.Add<HookLangOld>(lang, new HookLangOld(OldLangHook))) && OutdatedHookGuard.SkippedAdds == 2);
            Check("hooks: the same skip is logged once", CountLogged("Program.OldLangHook -> RoR2.Language.SetCurrentLanguage") == 1);
            Check("hooks: the item text refresh starts only once", refreshStarts == 1);
            Check("hooks: the nesting counter is back to zero", (int)typeof(OutdatedHookGuard).GetField("depth", Any).GetValue(null) == 0);

            // a hook that fits still attaches, runs and comes off
            hookRuns = 0;
            Check("hooks: a matching hook from the owner attaches", NoThrow(() => HookEndpointManager.Add(lang, new HookLang(LangHook))));
            CallLanguage("fr");
            Check("hooks: ...and runs", hookRuns == 1 && Language.currentLanguageName == "fr");
            Check("hooks: a matching language hook doesn't start the text refresh", refreshStarts == 1);
            Check("hooks: removing it works", NoThrow(() => HookEndpointManager.Remove(lang, new HookLang(LangHook))));
            CallLanguage("de");
            Check("hooks: ...and it no longer runs", hookRuns == 1 && Language.currentLanguageName == "de");

            // Unstable Bomb's zone hook: void against the game's bool
            Check("hooks: a hook whose return type changed is skipped", NoThrow(() => HookEndpointManager.Add(zone, new HookZoneOld(OldZoneHook)))
                && Logged("Program.OldZoneHook -> RoR2.MapZone.TryZoneStart"));
            Check("hooks: removing that skipped hook later is ignored, not an error", NoThrow(() => HookEndpointManager.Remove(zone, new HookZoneOld(OldZoneHook)))
                && OutdatedHookGuard.IgnoredRemoves == 1 && Logged("Ignored removing a hook that was skipped: Program.OldZoneHook -> RoR2.MapZone.TryZoneStart"));
            Check("hooks: the zone method still runs unhooked", new MapZone().TryZoneStart(null));

            // Timelost Rum: the error comes from an OnAdd handler, wrapped in TargetInvocationException
            HookEndpointManager.OnAdd += OnAddHandler;
            onAddThrows = "typeload";
            Check("hooks: a missing hook type reported by an OnAdd handler is skipped", NoThrow(() => HookEndpointManager.Add(rel, new HookRel(RelHook)))
                && Logged("Program.RelHook -> RoR2.ItemCatalog.SetItemRelationships (Could not resolve type"));
            onAddThrows = "other";
            var unrelated = Catch(() => HookEndpointManager.Add(rel, new HookRel(RelHook)));
            Check("hooks: any other error still reaches the caller", unrelated != null && Preloader.Innermost(unrelated) == thrownByOnAdd);
            Check("hooks: ...with the stack trace from where it was thrown", thrownByOnAdd.StackTrace?.Contains(nameof(OnAddHandler)) == true);
            onAddThrows = null;
            HookEndpointManager.OnAdd -= OnAddHandler;
            Check("hooks: after the error the nesting counter is back to zero", (int)typeof(OutdatedHookGuard).GetField("depth", Any).GetValue(null) == 0);

            // IL hooks pass through
            int ilRuns = 0;
            MonoMod.Cil.ILContext.Manipulator manip = il => ilRuns++;
            Check("hooks: a working IL hook from the owner is added and removed normally",
                NoThrow(() => HookEndpointManager.Modify(rel, manip)) && ilRuns == 1 && NoThrow(() => HookEndpointManager.Unmodify(rel, manip)));

            // hooks from any other mod are never touched
            OutdatedHookGuard.ResetForTest(typeof(OutdatedHookGuard).Assembly, true, () => refreshStarts++);
            var other = Catch(() => HookEndpointManager.Add(zone, new HookZoneOld(OldZoneHook)));
            Check("hooks: another mod's outdated hook still throws as before", other is InvalidOperationException && other.Message.Contains("doesn't match"));
            var otherRemove = Catch(() => HookEndpointManager.Remove(zone, new HookZoneOld(OldZoneHook)));
            Check("hooks: another mod's 'Stack empty' still throws as before", otherRemove is InvalidOperationException && otherRemove.Message.StartsWith("Stack empty"));
            var otherLang = Catch(() => HookEndpointManager.Add(lang, new HookLangOld(OldLangHook)));
            Check("hooks: another mod's old language hook doesn't start the text refresh", otherLang != null && refreshStarts == 1);

            // SkipOutdatedHooks off (or left to CompatShield): the error is left alone but the text refresh still starts
            OutdatedHookGuard.ResetForTest(me, false, () => refreshStarts++);
            var notSkipped = Catch(() => HookEndpointManager.Add(lang, new HookLangOld(OldLangHook)));
            Check("hooks: with skipping off the error goes to the caller", notSkipped is InvalidOperationException);
            Check("hooks: ...and the text refresh still starts", refreshStarts == 2);

            Real("hooks real: MonoMod's generic hook methods call the guarded ones", Path.Combine(profile, "core", "MonoMod.RuntimeDetour.dll"), m =>
            {
                var hem = m.GetType("MonoMod.RuntimeDetour.HookGen.HookEndpointManager");
                foreach (var n in new[] { "Add", "Remove", "Modify", "Unmodify" })
                {
                    var generic = hem?.Methods.FirstOrDefault(x => x.Name == n && x.HasGenericParameters && x.Parameters.Count == 2);
                    Check($"hooks real: HookEndpointManager.{n}<T> forwards to {n}(MethodBase, Delegate)", Calls(generic)
                        .Any(c => c.Name == n && !c.HasGenericParameters && !(c is Cecil.GenericInstanceMethod) && Params(c) == "System.Reflection.MethodBase,System.Delegate"));
                }
            });
        }

        // ---------- isolation: ItemSetupIsolation ----------

        static void Isolation()
        {
            var items = new Module[] { new Alpha(), new Broken(), new Gamma() };
            TestItem.ThrowIn = "SetupAttributes";
            var before = Catch(() => Module.SetupAll_PluginAwake(items));
            Check("isolation: unpatched, one item's throw stops the loop for the items after it (the problem)",
                before != null && !Module.Calls.Contains("Gamma.SetupAttributes") && !Module.Calls.Contains("Alpha.SetupBehavior"));

            var h = new Harmony("patchtest.isolation");
            var me = typeof(Program).Assembly;
            ItemSetupIsolation.Apply(h, me, "SetupAll_PluginAwake", "SetupConfig", "SetupAttributes", "SetupBehavior");
            ItemSetupIsolation.Apply(h, me, "SetupAll_PluginStart", "SetupLate", "Install");
            Check("isolation: the Awake loop has its 3 step calls guarded", Logged("each item runs SetupAll_PluginAwake's steps on its own (3 calls guarded)"));
            Check("isolation: the Start loop has its 2 step calls guarded", Logged("each item runs SetupAll_PluginStart's steps on its own (2 calls guarded)"));

            Module.Calls.Clear();
            Check("isolation: patched, the Awake loop finishes", NoThrow(() => Module.SetupAll_PluginAwake(items)));
            var expected = new[] { "Alpha.SetupConfig", "Broken.SetupConfig", "Gamma.SetupConfig", "Alpha.SetupAttributes", "Broken.SetupAttributes",
                "Gamma.SetupAttributes", "Alpha.SetupBehavior", "Broken.SetupBehavior", "Gamma.SetupBehavior" };
            Check("isolation: every item runs every step, in the original order", Module.Calls.SequenceEqual(expected));
            Check("isolation: each item's own override runs (virtual dispatch kept)", !Module.Calls.Any(c => c.StartsWith("Module.")));
            Check("isolation: the skip is counted and logged with item and step", ItemSetupIsolation.Skipped == 1
                && Logged("Item setup isolation: Broken.SetupAttributes threw and was skipped; the next items still load (InvalidOperationException: stand-in failure in SetupAttributes)"));

            TestItem.ThrowIn = "Install";
            items[2].enabled = false;
            Module.Calls.Clear();
            Check("isolation: patched, the Start loop finishes", NoThrow(() => Module.SetupAll_PluginStart(items)));
            Check("isolation: the Start loop keeps its own enabled check", Module.Calls.SequenceEqual(new[]
                { "Alpha.SetupLate", "Broken.SetupLate", "Gamma.SetupLate", "Alpha.Install", "Broken.Install" }) && ItemSetupIsolation.Skipped == 2);

            Real("isolation real: TinkersSatchel's setup loops", Plugin("TinkersSatchel.dll"), m =>
            {
                var module = m.GetType(ItemSetupIsolation.ModuleType);
                int CallsTo(string loop, string step) => Calls(Method(module, loop)).Count(c => c.Name == step && c.DeclaringType.FullName == ItemSetupIsolation.ModuleType && c.Parameters.Count == 0);
                Check("isolation real: SetupAll_PluginAwake calls SetupConfig, SetupAttributes and SetupBehavior once each",
                    new[] { "SetupConfig", "SetupAttributes", "SetupBehavior" }.All(s => CallsTo("SetupAll_PluginAwake", s) == 1));
                Check("isolation real: SetupAll_PluginStart calls SetupLate and Install once each",
                    new[] { "SetupLate", "Install" }.All(s => CallsTo("SetupAll_PluginStart", s) == 1));
                Check("isolation real: the five steps are virtual, parameterless and return nothing",
                    new[] { "SetupConfig", "SetupAttributes", "SetupBehavior", "SetupLate", "Install" }.All(s =>
                    {
                        var md = Method(module, s);
                        return md != null && md.IsVirtual && !md.IsStatic && md.Parameters.Count == 0 && md.ReturnType.FullName == "System.Void";
                    }));
            });
        }

        // ---------- autoconfig: AutoConfigUpdate ----------

        static void AutoConfig()
        {
            var me = typeof(Program).Assembly;
            AutoConfigUpdate.FindGame = () => me;
            AutoConfigUpdate.RunActive = run => run != null;
            var h = new Harmony("patchtest.autoconfig");
            AutoConfigUpdate.Apply(h, me);
            Check("autoconfig: the start line is logged", Logged("Config update: TinkersSatchel's per-frame config update now uses the game's two-argument language call"));
            var plugin = new TinkersSatchelPlugin();

            RoR2Application.loadFinished = false;
            AutoConfigModule.globalStatsDirty = AutoConfigModule.globalDropsDirty = AutoConfigModule.globalLanguageDirty = true;
            plugin.Tick();
            Check("autoconfig: the original Update never runs (it can't compile on game 1.5)", TinkersSatchelPlugin.OriginalRan == 0);
            Check("autoconfig: before loading finishes nothing happens and the flags wait", Language.Calls == 0
                && AutoConfigModule.globalStatsDirty && AutoConfigModule.globalDropsDirty && AutoConfigModule.globalLanguageDirty);

            RoR2Application.loadFinished = true;
            Run.instance = null;
            Language.currentLanguageName = "es";
            plugin.Tick();
            Check("autoconfig: outside a run the stats and drops flags are cleared", !AutoConfigModule.globalStatsDirty && !AutoConfigModule.globalDropsDirty);
            Check("autoconfig: the language is set again through the two-argument call, unloading first",
                Language.Calls == 1 && Language.currentLanguageName == "es" && Language.LastForce && !AutoConfigModule.globalLanguageDirty);

            var run = new Run();
            Run.instance = run;
            var alive = new CharacterMaster { Body = new CharacterBody() };
            var dead = new CharacterMaster { Body = new CharacterBody { healthComponent = new HealthComponent { alive = false } } };
            var noHealth = new CharacterMaster { Body = new CharacterBody { healthComponent = null } };
            var noBody = new CharacterMaster();
            CharacterMaster.All.AddRange(new[] { alive, dead, noHealth, noBody });
            AutoConfigModule.globalStatsDirty = AutoConfigModule.globalDropsDirty = true;
            plugin.Tick();
            Check("autoconfig: in a run, only living bodies recalculate their stats", alive.Body.Recalcs == 1 && dead.Body.Recalcs == 0 && noHealth.Body.Recalcs == 0);
            Check("autoconfig: in a run, the rule book is reapplied and the drop table rebuilt",
                run.RuleBookUpdates == 1 && run.LastRuleBook == run.networkRuleBookComponent && run.DropTables == 1);
            Check("autoconfig: the flags are cleared and the language is left alone", !AutoConfigModule.globalStatsDirty && !AutoConfigModule.globalDropsDirty && Language.Calls == 1);
            plugin.Tick();
            Check("autoconfig: with no flag set nothing runs again", alive.Body.Recalcs == 1 && run.DropTables == 1 && Language.Calls == 1);

            AutoConfigUpdate.ResetForTest();
            AutoConfigUpdate.FindGame = () => typeof(object).Assembly;   // an assembly without the game's members
            AutoConfigModule.globalLanguageDirty = true;
            plugin.Tick();
            plugin.Tick();
            Check("autoconfig: a failure is logged once and never reaches the game", CountLogged("Config update: the replacement failed (logged once)") == 1 && TinkersSatchelPlugin.OriginalRan == 0);

            Real("autoconfig real: TinkersSatchel's update", Plugin("TinkersSatchel.dll"), m =>
            {
                var pluginUpdate = Method(m.GetType(AutoConfigUpdate.PluginType), "Update");
                Check("autoconfig real: the plugin's Update only checks loadFinished and calls AutoConfigModule.Update, so replacing it loses nothing",
                    Calls(pluginUpdate).Select(c => c.DeclaringType.FullName + "::" + c.Name).OrderBy(s => s)
                        .SequenceEqual(new[] { "RoR2.RoR2Application::get_loadFinished", AutoConfigUpdate.ConfigType + "::Update" }));
                var cfgUpdate = Method(m.GetType(AutoConfigUpdate.ConfigType), "Update");
                Check("autoconfig real: AutoConfigModule.Update calls the one-argument SetCurrentLanguage",
                    Calls(cfgUpdate).Any(c => c.DeclaringType.FullName == "RoR2.Language" && c.Name == "SetCurrentLanguage" && Params(c) == "System.String"));
                var cfg = m.GetType(AutoConfigUpdate.ConfigType);
                Check("autoconfig real: the three dirty flags are static bools",
                    new[] { "globalStatsDirty", "globalDropsDirty", "globalLanguageDirty" }.All(n => cfg.Fields.Any(f => f.Name == n && f.IsStatic && f.FieldType.FullName == "System.Boolean")));
            });
            Real("autoconfig real: the game's members", GameDll("RoR2.dll"), g =>
            {
                var language = g.GetType("RoR2.Language");
                Check("autoconfig real: the game has no one-argument SetCurrentLanguage any more (the problem)",
                    !language.Methods.Any(x => x.Name == "SetCurrentLanguage" && Params(x) == "System.String"));
                foreach (var spec in AutoConfigUpdate.GameMembers)
                    Check("autoconfig real: the game has " + spec, SpecExists(g, spec));
            });
        }

        // ---------- language: ItemTextRefresh ----------

        static void LanguageRefresh()
        {
            var me = typeof(Program).Assembly;
            ItemTextRefresh.OnLanguageHookRejected(new Harmony("patchtest.language.nogame"), me);
            Check("language: without the game loaded it logs 'not applied' instead of throwing", Logged("Item text: the members it needs weren't found"));
            Check("language: finds every member it needs on the stand-ins", ItemTextRefresh.Init(me));

            var alpha = new Alpha { languageInstalled = true };
            var broken = new Broken();
            var gamma = new Gamma();
            var off = new Delta { enabled = false };
            Module.allModules.AddRange(new Module[] { alpha, broken, gamma, off });
            TestItem.ThrowIn = "InstallLanguage";
            AutoConfigModule.globalLanguageDirty = true;
            ItemTextRefresh.PatchTarget(new Harmony("patchtest.language"), typeof(Language).GetMethod("SetCurrentLanguage", Any));

            CallLanguage("fr");
            Check("language: the game's own language change still happens", Language.currentLanguageName == "fr" && Language.Calls == 1);
            Check("language: items reinstall their text after the change, uninstalling first when installed", Module.Calls.SequenceEqual(new[]
            {
                "Alpha.RefreshPermanentLanguage", "Alpha.UninstallLanguage", "Alpha.InstallLanguage",
                "Broken.RefreshPermanentLanguage", "Broken.InstallLanguage",
                "Gamma.RefreshPermanentLanguage", "Gamma.InstallLanguage",
                "Delta.RefreshPermanentLanguage",
            }));
            Check("language: an item whose refresh throws is logged and the others continue", Logged("Item text: Broken's text refresh threw and was skipped (InvalidOperationException"));
            Check("language: the language flag is cleared", !AutoConfigModule.globalLanguageDirty);

            Module.allModules.Add(new Epsilon());
            TestItem.During = step => { if (step == "Epsilon.InstallLanguage") CallLanguage("en"); };
            Module.Calls.Clear();
            Check("language: an item that changes the language during the refresh doesn't loop", NoThrow(() => CallLanguage("de"))
                && Module.Calls.Count(c => c == "Epsilon.InstallLanguage") == 1 && ItemTextRefresh.Refreshes == 2);
            TestItem.During = null;
            Check("language: the failing item is logged once only", CountLogged("Broken's text refresh threw") == 1);

            Real("language real: TinkersSatchel's language hook and module members", Plugin("TinkersSatchel.dll"), m =>
            {
                var module = m.GetType(ItemSetupIsolation.ModuleType);
                var hook = Method(module, "Language_SetCurrentLanguage");
                Check("language real: the hook takes (orig, string), the shape from before game 1.5", hook != null && hook.Parameters.Count == 2 && hook.Parameters[1].ParameterType.FullName == "System.String");
                Check("language real: the hook refreshes, uninstalls and installs each module's text, as the postfix does",
                    new[] { "RefreshPermanentLanguage", "get_enabled", "get_languageInstalled", "UninstallLanguage", "InstallLanguage" }.All(n => Calls(hook).Any(c => c.Name == n)));
                Check("language real: the hook clears globalLanguageDirty, as the postfix does",
                    Body(hook).Any(i => i.OpCode.Code == Cil.Code.Stsfld && ((Cecil.FieldReference)i.Operand).Name == "globalLanguageDirty"));
                Check("language real: allModules is a static field", module.Fields.Any(f => f.Name == "allModules" && f.IsStatic));
                Check("language real: the module members exist", new[] { "RefreshPermanentLanguage", "UninstallLanguage", "InstallLanguage" }.All(n => Method(module, n)?.Parameters.Count == 0)
                    && new[] { "enabled", "languageInstalled" }.All(n => module.Properties.Any(p => p.Name == n && p.GetMethod != null)));
            });
            Real("language real: the game's SetCurrentLanguage", GameDll("RoR2.dll"), g =>
                Check("language real: the game has SetCurrentLanguage(string, bool) to patch",
                    g.GetType("RoR2.Language").Methods.Any(x => x.Name == "SetCurrentLanguage" && Params(x) == "System.String,System.Boolean")));
        }

        // ---------- guards: taunt, Icarus, Headset ----------

        static void Guards()
        {
            var me = typeof(Program).Assembly;

            // taunt
            TauntStaleTarget.FindBody = (go, type) => ((FakeGameObject)go).Body;
            var ai = new RoR2.CharacterAI.BaseAI();
            var controller = new TauntDebuffController(ai) { Taunted = true };
            ai.currentEnemy.gameObject = new FakeGameObject();
            Check("taunt: unpatched, a taunted enemy whose target has no body throws every tick (the problem)", Catch(controller.Tick) is ArgumentNullException);

            var h = new Harmony("patchtest.guards");
            TauntStaleTarget.Apply(h, me, me);
            var tick = typeof(TauntDebuffController).GetMethod("FixedUpdate", Any);
            Check("taunt: nothing is patched before the first run starts", Harmony.GetPatchInfo(tick) == null);
            Run.RaiseRunStart(new Run());
            Run.RaiseRunStart(new Run());
            Check("taunt: the first run start patches the tick once", Harmony.GetPatchInfo(tick)?.Prefixes.Count == 1
                && CountLogged("Taunt stale target: a taunted enemy whose target has no body gets that target cleared") == 1);

            int ticks = controller.Ticks;
            Check("taunt: patched, the tick runs without throwing", NoThrow(controller.Tick) && controller.Ticks == ticks + 1);
            Check("taunt: ...the bodyless target was cleared and logged once", ai.currentEnemy.gameObject == null && TauntStaleTarget.Cleared == 1
                && Logged("Taunt stale target: cleared a taunted enemy's target that had no body (logged once)"));

            var withBody = new FakeGameObject { Body = new CharacterBody() };
            ai.currentEnemy.gameObject = withBody;
            controller.Tick();
            Check("taunt: a target that has a body is left alone (the tick itself resets it, as before)", TauntStaleTarget.Cleared == 1);

            var calmAi = new RoR2.CharacterAI.BaseAI();
            var calmTarget = new FakeGameObject();
            calmAi.currentEnemy.gameObject = calmTarget;
            new TauntDebuffController(calmAi) { Taunted = false }.Tick();
            Check("taunt: an enemy that isn't taunted keeps its target", calmAi.currentEnemy.gameObject == calmTarget && TauntStaleTarget.Cleared == 1);
            Check("taunt: a controller with no AI doesn't throw", NoThrow(new TauntDebuffController(null) { Taunted = true }.Tick));

            // Icarus
            var tracker = new IcarusTracker();
            Check("icarus: unpatched, a hit with no attacker master throws (the problem)", Catch(() => tracker.Hit(new DamageReport())) is NullReferenceException);
            IcarusMissingMaster.Apply(h, me, me);
            Check("icarus: the start line counts the reads changed", Logged("Icarus missing master: Icarus's ignite roll reads a missing attacker master's luck as zero (1 read(s) changed)"));
            Check("icarus: patched, a hit with no master reads zero luck", NoThrow(() => tracker.Hit(new DamageReport())) && tracker.LastLuck == 0f);
            tracker.Hit(new DamageReport { attackerMaster = new CharacterMaster { luck = 2.5f } });
            Check("icarus: a hit with a master reads its real luck", tracker.LastLuck == 2.5f);

            // Headset
            var headset = new Headset();
            int origRuns = 0;
            orig_FixedUpdate orig = b => origRuns++;
            HeadsetNoInventory.Apply(h, me);
            Check("headset: the start line is logged", Logged("Headset no inventory: bodies with no inventory skip Headset's per-tick item work"));
            headset.Tick(orig, new CharacterBody { inventory = new Inventory() });
            Check("headset: a body with an inventory runs Headset's work as before", origRuns == 1 && headset.ItemWork == 1);
            headset.Tick(orig, new CharacterBody());
            Check("headset: a body with no inventory runs only the game's update", origRuns == 2 && headset.ItemWork == 1 && HeadsetNoInventory.Skipped == 1);

            Real("guards real: TinkersSatchel's taunt, Icarus and Headset", Plugin("TinkersSatchel.dll"), m =>
            {
                var taunt = m.GetType(TauntStaleTarget.ControllerType);
                var tauntTick = Method(taunt, "FixedUpdate");
                Check("taunt real: the controller has the ai field, isTaunted and FixedUpdate", taunt?.Fields.Any(f => f.Name == "ai" && f.FieldType.FullName == "RoR2.CharacterAI.BaseAI") == true
                    && taunt.Properties.Any(p => p.Name == "isTaunted" && p.PropertyType.FullName == "System.Boolean") && tauntTick != null);
                Check("taunt real: the tick looks the target's body up and checks it against a dictionary (the throw site)",
                    Calls(tauntTick).Any(c => c.Name == "GetComponent") && Calls(tauntTick).Any(c => c.Name == "ContainsKey") && Calls(tauntTick).Any(c => c.Name == "Reset"));
                var icarus = Method(m.GetType(IcarusMissingMaster.TrackerType), IcarusMissingMaster.Handler);
                Check("icarus real: the damage handler reads CharacterMaster.luck", Calls(icarus).Any(c => c.Name == "get_luck" && c.DeclaringType.FullName == "RoR2.CharacterMaster"));
                var headsetHook = Method(m.GetType(HeadsetNoInventory.HeadsetType), "CharacterBody_FixedUpdate");
                Check("headset real: the hook is (orig, CharacterBody)", headsetHook?.Parameters.Count == 2 && headsetHook.Parameters[1].ParameterType.FullName == "RoR2.CharacterBody");
            });
            Real("guards real: the game's members", GameDll("RoR2.dll"), g =>
            {
                var baseAi = g.GetType("RoR2.CharacterAI.BaseAI");
                var enemy = baseAi?.Properties.FirstOrDefault(p => p.Name == "currentEnemy");
                var target = enemy?.PropertyType.Resolve();
                Check("taunt real: BaseAI.currentEnemy's type has Reset() and gameObject", target != null && target.Methods.Any(x => x.Name == "Reset" && x.Parameters.Count == 0)
                    && target.Properties.Any(p => p.Name == "gameObject"));
                Check("taunt real: Run has onRunStartGlobal", g.GetType("RoR2.Run")?.Events.Any(e => e.Name == "onRunStartGlobal") == true);
                Check("icarus real: CharacterMaster.luck is a property", g.GetType("RoR2.CharacterMaster")?.Properties.Any(p => p.Name == "luck" && p.PropertyType.FullName == "System.Single") == true);
                Check("headset real: CharacterBody.inventory is a property", g.GetType("RoR2.CharacterBody")?.Properties.Any(p => p.Name == "inventory") == true);
            });
        }

        // ---------- stepaside: CompatShieldState and Plan ----------

        static int fakeCount;
        static Assembly FakeCompatShield(bool tinkersType, bool tauntType, bool headsetType, bool? tinkersFlag, bool? loopFlag, bool? headsetFlag)
        {
            var asm = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(CompatShieldState.AssemblyName), AssemblyBuilderAccess.Run);
            var mod = asm.DefineDynamicModule("CompatShield" + ++fakeCount);
            var patcher = mod.DefineType("CompatShield.CompatShieldPatcher", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed);
            if (tinkersFlag != null) patcher.DefineField("tinkersIsolationEnabled", typeof(bool), FieldAttributes.Static | FieldAttributes.Assembly);
            if (loopFlag != null) patcher.DefineField("errorLoopGuards", typeof(bool), FieldAttributes.Static | FieldAttributes.Assembly);
            if (headsetFlag != null) patcher.DefineField("headsetCostFix", typeof(bool), FieldAttributes.Static | FieldAttributes.Assembly);
            var t = patcher.CreateType();
            if (tinkersType) mod.DefineType("CompatShield.TinkersAutoConfigFix", TypeAttributes.Public).CreateType();
            if (tauntType) mod.DefineType("CompatShield.TauntDebuffGuard", TypeAttributes.Public).CreateType();
            if (headsetType) mod.DefineType("CompatShield.HeadsetCostFix", TypeAttributes.Public).CreateType();
            if (tinkersFlag != null) t.GetField("tinkersIsolationEnabled", Any).SetValue(null, tinkersFlag.Value);
            if (loopFlag != null) t.GetField("errorLoopGuards", Any).SetValue(null, loopFlag.Value);
            if (headsetFlag != null) t.GetField("headsetCostFix", Any).SetValue(null, headsetFlag.Value);
            return asm;
        }

        static void DummyFinalizer() { }

        static void StepAside()
        {
            var defaults = Settings.Defaults();
            var none = Plan.For(defaults, CompatShieldState.From(null, false));
            Check("stepaside: without CompatShield every default change runs and Headset stays off",
                none.SkipOutdatedHooks && none.ItemSetupIsolation && none.AutoConfigUpdate && none.ItemTextRefresh && none.TauntStaleTarget
                && none.IcarusMissingMaster && !none.HeadsetNoInventory && none.HandlerLookup && none.RemovedHookReplacements && none.StepAside.Count == 0);

            var all = new Settings { HeadsetNoInventory = true };
            var csOn = CompatShieldState.From(FakeCompatShield(true, true, true, true, true, true), true);
            Check("stepaside: CompatShield 1.4.57's settings are read", csOn.Present && csOn.TinkersSatchelFixes && csOn.ErrorLoopGuards && csOn.HeadsetCostFix && csOn.HookShield);
            var p = Plan.For(all, csOn);
            Check("stepaside: with all of CompatShield's matching settings on, every change it has is left to it",
                !p.SkipOutdatedHooks && !p.ItemSetupIsolation && !p.AutoConfigUpdate && !p.ItemTextRefresh && !p.TauntStaleTarget && !p.IcarusMissingMaster && !p.HeadsetNoInventory
                && !p.HookGuard && p.StepAside.Count(l => l.StartsWith("CompatShield makes the same change with ")) == 7);
            Check("stepaside: each step-aside is one plain line", p.StepAside.Contains("CompatShield makes the same change with TinkersSatchelFixes on, so ItemSetupIsolation is left to it"));
            Check("stepaside: CompatShield has no handler lookup, so this patch keeps it", p.HandlerLookup);
            Check("stepaside: the removed-hook replacements turn off, with one line, when isolation is left to CompatShield",
                !p.RemovedHookReplacements && p.StepAside.Count == 9 && p.StepAside.Any(l => l.StartsWith("RemovedHookReplacements needs this patch's ItemSetupIsolation and HandlerLookup")));
            Check("stepaside: the Cardboard Box drawing turns off with them, with one line",
                !p.PackBoxClosedIcon && p.StepAside.Contains("PackBoxClosedIcon is shown through this patch's Cardboard Box replacement, which is off this launch, so it is off too")
                && none.PackBoxClosedIcon);
            var noReplace = Plan.For(new Settings { RemovedHookReplacements = false }, CompatShieldState.From(null, false));
            Check("stepaside: with the replacements turned off by hand, the drawing is off too and the other visuals stay on",
                !noReplace.PackBoxClosedIcon && noReplace.TauntVisuals && noReplace.ChestplateMaterial && noReplace.StepAside.Count == 1);
            Check("stepaside: the optional ideas are off by default and CompatShield has none of them", !none.RecombobulatorStagePrice && !none.SpeedispenserTopUp
                && !none.AntiAirDeathQuotes && !none.PackBoxGhost && !p.PackBoxGhost && p.StepAside.Count(l => l.StartsWith("PackBoxGhost")) == 0);
            var ideas = new Settings { RecombobulatorStagePrice = true, SpeedispenserTopUp = true, AntiAirDeathQuotes = true, PackBoxGhost = true };
            var allIdeas = Plan.For(ideas, csOn);
            Check("stepaside: turned on, the ideas run alongside CompatShield, except the box preview, which turns off with the Cardboard Box replacement, with one line",
                allIdeas.RecombobulatorStagePrice && allIdeas.SpeedispenserTopUp && allIdeas.AntiAirDeathQuotes && !allIdeas.PackBoxGhost
                && allIdeas.StepAside.Contains("PackBoxGhost needs this patch's Cardboard Box replacement, which loads the box and is off this launch, so it is off too"));
            Check("stepaside: with the replacement on, the box preview runs", Plan.For(ideas, CompatShieldState.From(null, false)).PackBoxGhost);
            var noGuard = Plan.For(new Settings { SkipOutdatedHooks = false }, CompatShieldState.From(null, false));
            Check("stepaside: without this patch's SkipOutdatedHooks the replacements still run, with one line saying Unstable Bomb's can't",
                noGuard.RemovedHookReplacements && noGuard.StepAside.Count == 1
                && noGuard.StepAside[0].StartsWith("Unstable Bomb's replacement needs this patch's SkipOutdatedHooks"));
            var noLookup = Plan.For(new Settings { HandlerLookup = false }, CompatShieldState.From(null, false));
            Check("stepaside: the removed-hook replacements also turn off without the handler lookup", !noLookup.RemovedHookReplacements && noLookup.ItemSetupIsolation && noLookup.StepAside.Count == 2);
            var ownWrangler = Plan.For(new Settings { WranglerRechargeBoost = false }, csOn);
            Check("stepaside: WranglerRechargeBoost is on by default and carried to the plan as set, with or without CompatShield",
                none.WranglerRechargeBoost && !ownWrangler.WranglerRechargeBoost && p.WranglerRechargeBoost);

            var csOff = CompatShieldState.From(FakeCompatShield(true, true, true, false, false, false), false);
            var q = Plan.For(all, csOff);
            Check("stepaside: with CompatShield's settings off, this patch does everything",
                q.SkipOutdatedHooks && q.ItemSetupIsolation && q.AutoConfigUpdate && q.ItemTextRefresh && q.TauntStaleTarget && q.IcarusMissingMaster && q.HeadsetNoInventory && q.StepAside.Count == 0);

            var csNoHookShield = CompatShieldState.From(FakeCompatShield(true, true, true, true, false, false), false);
            var r = Plan.For(defaults, csNoHookShield);
            Check("stepaside: CompatShield's text refresh needs its hook guard, so with that off this patch keeps the text refresh",
                r.ItemTextRefresh && r.SkipOutdatedHooks && !r.ItemSetupIsolation && !r.AutoConfigUpdate && r.HookGuard);

            var split = CompatShieldState.From(FakeCompatShield(false, false, false, true, true, true), true);
            Check("stepaside: a CompatShield build without the TinkersSatchel code counts as off for it", split.Present && !split.TinkersSatchelFixes && !split.ErrorLoopGuards && !split.HeadsetCostFix);

            var noFlags = CompatShieldState.From(FakeCompatShield(true, true, true, null, null, null), false);
            Check("stepaside: missing setting fields fall back to CompatShield's defaults (on, on, off)", noFlags.TinkersSatchelFixes && noFlags.ErrorLoopGuards && !noFlags.HeadsetCostFix);

            Check("stepaside: CompatShield's hook guard isn't seen before it patches", !CompatShieldState.HookShieldPatched());
            var cs = new Harmony(CompatShieldState.HarmonyId);
            cs.Patch(OutdatedHookGuard.Target("Add"), finalizer: new HarmonyMethod(typeof(Program).GetMethod(nameof(DummyFinalizer), Any)));
            Check("stepaside: CompatShield's hook guard is seen from its finalizer on HookEndpointManager.Add", CompatShieldState.HookShieldPatched());
            Check("stepaside: Read() finds a loaded CompatShield", CompatShieldState.Read().Present);
            cs.UnpatchSelf();

            var h = new Harmony("patchtest.stepaside");
            Preloader.Apply(h, typeof(Program).Assembly, p);
            Check("stepaside: Apply logs the mod and each step-aside line", Logged("TinkersSatchel found") && CountLogged("CompatShield makes the same change with ") >= 7);
            var ours = Harmony.GetAllPatchedMethods().Where(m => Harmony.GetPatchInfo(m).Owners.Contains(h.Id)).ToList();
            Check("stepaside: Apply patches only MonoMod's handler lookup when everything else is left to CompatShield",
                ours.Count == 1 && ours[0] == HandlerLookup.Target());

            // Only names are read here, so a disabled copy (.old) is fine. The newest build wins: an installed copy, a disabled
            // one, or the CompatShield project's own build next to this repo (Default's disabled copy can be weeks older).
            var patchers = Path.Combine(profile, "patchers");
            // The CompatShield project next to this repo, under either folder name it is cloned as.
            var siblings = new[] { "ror2-compat-shield", "CompatShield" }.Select(d => Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                @"..\..\..\..\..\..", d, @"bin\Release\netstandard2.1\CompatShield.dll"))).Where(File.Exists).ToArray();
            var csDll = Environment.GetEnvironmentVariable("PATCHTEST_COMPATSHIELD")
                ?? (Directory.Exists(patchers) ? new[] { "CompatShield.dll", "CompatShield.dll.old" }
                        .SelectMany(f => Directory.GetFiles(patchers, f, SearchOption.AllDirectories)) : Enumerable.Empty<string>())
                    .Concat(siblings)
                    .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (csDll != null) Console.WriteLine("      CompatShield build read: " + Path.GetFileName(Path.GetDirectoryName(csDll)) + "/" + Path.GetFileName(csDll));
            Real("stepaside real: CompatShield's names", csDll, m =>
            {
                var patcher = m.GetType("CompatShield.CompatShieldPatcher");
                Check("stepaside real: CompatShield's three setting fields are static bools",
                    new[] { "tinkersIsolationEnabled", "errorLoopGuards", "headsetCostFix" }.All(n => patcher?.Fields.Any(f => f.Name == n && f.IsStatic && f.FieldType.FullName == "System.Boolean") == true));
                Check("stepaside real: CompatShield's matching classes exist", new[] { "TinkersAutoConfigFix", "TauntDebuffGuard", "HeadsetCostFix" }.All(n => m.GetType("CompatShield." + n) != null));
                Check("stepaside real: CompatShield patches under the Harmony id this patch looks for",
                    AllTypes(m).SelectMany(t => t.Methods).SelectMany(Body).Any(i => i.OpCode.Code == Cil.Code.Ldstr && (string)i.Operand == CompatShieldState.HarmonyId));
            });
        }

        // ---------- settings ----------

        static void SettingsFile()
        {
            var dir = Path.Combine(Path.GetTempPath(), "tsup-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                typeof(BepInEx.Paths).GetProperty("BepInExConfigPath").SetValue(null, Path.Combine(dir, "BepInEx.cfg"));   // ConfigFile's static constructor opens it
                var path = Path.Combine(dir, Settings.FileName);
                var s = Settings.Load(path);
                Check("settings: a new file gets the defaults", s.Values().SequenceEqual(Settings.Defaults().Values()));
                var text = File.ReadAllText(path);
                Check("settings: the file has the eight numbered sections", text.Contains("[1. Loading]") && text.Contains("[2. Item text and config]") && text.Contains("[3. Missing targets]")
                    && text.Contains("[4. Removed hooks]") && text.Contains("[5. Unfinished item parts]") && text.Contains("[6. Go Faster]") && text.Contains("[7. Missing visuals]")
                    && text.Contains("[8. Optional ideas]"));
                Check("settings: the optional ideas are in their own section, off by default",
                    Settings.All.Where(e => e.section == Settings.Ideas).Select(e => e.key + "=" + e.value).SequenceEqual(new[] { "RecombobulatorStagePrice=False", "SpeedispenserTopUp=False", "AntiAirDeathQuotes=False", "PackBoxGhost=False", "PinballVelocityLead=False", "WranglerAimAssist=False" }));
                Check("settings: the four visuals are in their own section, on by default",
                    Settings.All.Where(e => e.section == Settings.Visuals).Select(e => e.key + "=" + e.value).SequenceEqual(new[] { "TauntVisuals=True", "ChestplateMaterial=True", "PackBoxClosedIcon=True", "NewSurvivorDisplays=True" }));
                Check("settings: every setting is written with its default", Settings.All.All(e => text.Contains(e.key + " = " + (e.value ? "true" : "false"))));
                Check("settings: the summary lists the same settings as the file", Settings.All.Select(e => e.key).SequenceEqual(s.Values().Select(v => v.key)));
                Check("settings: each description says who needs it", Settings.All.All(e => e.description.Contains("Every PC") || e.description.IndexOf("host", StringComparison.OrdinalIgnoreCase) >= 0));
                Check("settings: only HeadsetNoInventory, the Ice Wall launch pad and the optional ideas are off by default",
                    Settings.All.Where(e => !e.value).Select(e => e.key).SequenceEqual(new[] { "HeadsetNoInventory", "GoFasterIceWallLaunchPad",
                        "RecombobulatorStagePrice", "SpeedispenserTopUp", "AntiAirDeathQuotes", "PackBoxGhost", "PinballVelocityLead", "WranglerAimAssist" }));
                string Num(float v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
                Check("settings: every Go Faster number is written with its default, in the Go Faster section, after the switches",
                    Settings.Numbers.All(n => n.section == Settings.GoFaster && text.Contains(n.key + " = " + Num(n.value)))
                    && text.IndexOf("RailgunnerConcussionFrac = ") > text.IndexOf("GoFasterIceWallLaunchPad = "));
                Check("settings: the numbers are the ones asked for: 0.5, Seeker's two 0.35, Meridian's Will 0.25",
                    Settings.Numbers.Where(n => n.value != 0.5f).Select(n => n.key + "=" + Num(n.value)).SequenceEqual(new[] { "SeekerSojournFrac=0.35", "SeekerReprieveFrac=0.35", "FalseSonMeridiansWillFrac=0.25" }));
                Check("settings: each number says where it matters", Settings.Numbers.All(n => n.description.Contains("Every PC") || n.description.Contains("Host")));
                Check("settings: there's a number for each survivor boost and the launch pad",
                    SurvivorBoosts.Table.Select(b => b.Frac).Concat(new[] { "IceWallLaunchFrac" }).OrderBy(x => x).SequenceEqual(Settings.Numbers.Select(n => n.key).OrderBy(x => x)));
                File.WriteAllText(path, text.Replace("SkipOutdatedHooks = true", "SkipOutdatedHooks = false").Replace("HeadsetNoInventory = false", "HeadsetNoInventory = true").Replace("ChestplateMaterial = true", "ChestplateMaterial = false").Replace("SpeedispenserTopUp = false", "SpeedispenserTopUp = true")
                    .Replace("SeekerSojournFrac = 0.35", "SeekerSojournFrac = 0.2").Replace("IceWallLaunchFrac = 0.5", "IceWallLaunchFrac = -1"));
                var edited = Settings.Load(path);
                Check("settings: edited values are read back", !edited.SkipOutdatedHooks && edited.HeadsetNoInventory && edited.ItemSetupIsolation && edited.Fracs["SeekerSojournFrac"] == 0.2f);
                Check("settings: a number below 0 reads as 0", edited.Fracs["IceWallLaunchFrac"] == 0f);
                Check("settings: the summary line shows them", edited.Summary().StartsWith("Settings: SkipOutdatedHooks=False,") && edited.Summary().Contains("HeadsetNoInventory=True")
                    && edited.Summary().Contains("; Go Faster numbers: RailgunnerConcussionFrac=0.5,") && edited.Summary().Contains("SeekerSojournFrac=0.2,"));
                var plan = Plan.For(edited, CompatShieldState.From(null, false));
                Check("settings: the plan carries the switches and numbers as set",
                    plan.GoFasterHuntressBlink && plan.GoFasterSurvivorBoosts && !plan.GoFasterIceWallLaunchPad && plan.GoFasterFracs["SeekerSojournFrac"] == 0.2f
                    && plan.TauntVisuals && !plan.ChestplateMaterial && plan.PackBoxClosedIcon && plan.SpeedispenserTopUp && !plan.RecombobulatorStagePrice && !plan.PackBoxGhost);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        // ---------- loadpath: nothing reachable while DLLs load may call into Unity ----------

        static bool IsUnity(Cecil.TypeReference t)
        {
            var scope = t?.Scope;
            var name = scope is Cecil.AssemblyNameReference an ? an.Name : scope?.Name;
            return name != null && name.StartsWith("UnityEngine");
        }

        /// <summary>Walks every method of this DLL reachable from the roots (calls, delegates made, static constructors of
        /// types used) and lists each instruction that calls or reads a Unity member. With <paramref name="deferred"/> set, a
        /// delegate made in a method that hands it to FirstRunStart.Then isn't walked (it runs at the first run start, not
        /// while DLLs load); it goes into that set instead.</summary>
        static List<string> UnityReach(Cecil.ModuleDefinition m, IEnumerable<Cecil.MethodDefinition> roots, HashSet<Cecil.MethodDefinition> reached,
            HashSet<Cecil.MethodDefinition> deferred = null)
        {
            var hits = new List<string>();
            var queue = new Queue<Cecil.MethodDefinition>(roots);
            var typesSeen = new HashSet<Cecil.TypeDefinition>();
            void TypeUsed(Cecil.TypeReference tr)
            {
                var td = tr as Cecil.TypeDefinition ?? (tr?.Scope == m ? tr.Resolve() : null);
                if (td == null || !typesSeen.Add(td)) return;
                foreach (var c in td.Methods.Where(x => x.IsConstructor && x.IsStatic)) queue.Enqueue(c);
            }
            var codes = new HashSet<Cil.Code> { Cil.Code.Call, Cil.Code.Callvirt, Cil.Code.Newobj, Cil.Code.Ldftn, Cil.Code.Ldvirtftn,
                Cil.Code.Ldfld, Cil.Code.Ldsfld, Cil.Code.Stfld, Cil.Code.Stsfld, Cil.Code.Ldflda, Cil.Code.Ldsflda };
            while (queue.Count > 0)
            {
                var md = queue.Dequeue();
                if (md == null || !reached.Add(md)) continue;
                TypeUsed(md.DeclaringType);
                bool defers = deferred != null && Calls(md).Any(c => c.Name == "Then" && c.DeclaringType.Name == "FirstRunStart");
                foreach (var ins in Body(md))
                {
                    if (!codes.Contains(ins.OpCode.Code) || !(ins.Operand is Cecil.MemberReference mr)) continue;
                    if (IsUnity(mr.DeclaringType)) hits.Add($"{md.DeclaringType.Name}.{md.Name}: {ins.OpCode} {mr.FullName}");
                    var def = ins.Operand as Cecil.MethodDefinition ?? (ins.Operand as Cecil.GenericInstanceMethod)?.ElementMethod as Cecil.MethodDefinition;
                    if (def != null && defers && ins.OpCode.Code == Cil.Code.Ldftn) deferred.Add(def);
                    else if (def != null) queue.Enqueue(def);
                    if (ins.Operand is Cecil.FieldReference fr) TypeUsed(fr.DeclaringType);
                }
            }
            return hits;
        }

        static void LoadPath()
        {
            var shipped = Environment.GetEnvironmentVariable("PATCHTEST_SHIPPED") ?? Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                @"..\..\..\..\..\patcher\bin\Release\netstandard2.1\TinkersSatchelUnofficialPatch.dll"));
            Real("loadpath: the shipped netstandard2.1 build", File.Exists(shipped) ? shipped : null, m =>
            {
                var pre = m.GetType("TinkersSatchelUnofficialPatch.Preloader");
                var reached = new HashSet<Cecil.MethodDefinition>();
                var deferred = new HashSet<Cecil.MethodDefinition>();
                var hits = UnityReach(m, pre.Methods.Where(x => x.Name == "Finish" || x.Name == "OnAssemblyLoad" || x.Name == "Apply"), reached, deferred);
                string Owner(Cecil.MethodDefinition d) { var t = d.DeclaringType; while (t.DeclaringType != null) t = t.DeclaringType; return t.Name; }
                Check("loadpath: the run-start changes each hand one step to FirstRunStart.Then (the Anti-Air quotes two: their text and their patch), and nothing else does",
                    deferred.Select(Owner).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(new[] { "AntiAirDeathQuotes", "AntiAirDeathQuotes", "BrokenDroneEffects", "ChestplateMaterial",
                        "ClawPurchaseEvent", "DefibHealSources", "GoFasterBoosts", "GoFasterRexLaunch", "IceWallLaunchPad", "NautilusExactSelfHit", "PackBoxClosedIcon", "PackBoxGhost", "PinballPhaseRound", "PinballVelocityLead", "RerollStagePrice", "SpeedispenserTopUp", "TauntVisuals", "WranglerAimAssist" }));
                var later = UnityReach(m, deferred, new HashSet<Cecil.MethodDefinition>());
                Check("loadpath: the broken drone effects' Unity work is in that run-start step (so the deferral is what keeps it off the load path)",
                    later.Any(x => x.StartsWith("BrokenDroneEffects.Build:") && x.Contains("AddComponent")));
                // The prefab is an asset from TinkersSatchel's bundle, and Unity makes an object instantiated under an asset
                // with no parent ("Cannot instantiate objects with a parent which is persistent"): a stray copy in the scene.
                var bde = m.GetType("TinkersSatchelUnofficialPatch.BrokenDroneEffects");
                var adder = bde?.NestedTypes.FirstOrDefault(t => t.Name == "AddEffects");
                Check("loadpath: broken drones: the run-start step only adds a component to the prefab asset and copies nothing under it",
                    bde != null && bde.Methods.All(x => !Calls(x).Any(c => c.Name == "Instantiate"))
                    && Calls(Method(bde, "Build")).Any(c => c is Cecil.GenericInstanceMethod gi && gi.Name == "AddComponent" && adder != null && gi.GenericArguments[0].FullName == adder.FullName));
                var awake = Method(adder, "Awake");
                Check("loadpath: broken drones: each spawned drone copies the effects in its own Awake (a MonoBehaviour), after skipping the prefab asset (scene check)",
                    adder?.BaseType?.FullName == "UnityEngine.MonoBehaviour"
                    && Calls(awake).Any(c => c.Name == "Instantiate") && Calls(awake).Any(c => c.Name == "get_scene") && Calls(awake).Any(c => c.Name == "IsValid"));
                Check("loadpath: the walk reaches every change's Apply", new[] { "OutdatedHookGuard", "ItemSetupIsolation", "AutoConfigUpdate", "TauntStaleTarget",
                    "IcarusMissingMaster", "HeadsetNoInventory", "HandlerLookup", "ItemRebuild", "CompatShieldState", "GoFasterRexLaunch", "DefibHealSources", "ClawPurchaseEvent", "BrokenDroneEffects", "NautilusExactSelfHit", "PinballPhaseRound", "ItemDisplays", "GoFasterBoosts", "IceWallLaunchPad", "TauntVisuals", "ChestplateMaterial", "PackBoxClosedIcon",
                    "RerollStagePrice", "SpeedispenserTopUp", "AntiAirDeathQuotes", "PackBoxGhost", "PinballVelocityLead", "WranglerAimAssist" }.All(n => reached.Any(r => r.DeclaringType.Name == n && r.Name == (n == "CompatShieldState" ? "Read" : "Apply")))
                    && reached.Any(r => r.DeclaringType.Name == "AntiAirDeathQuotes" && r.Name == "Text"));
                foreach (var hit in hits) Console.WriteLine("      unity on the load path: " + hit);
                Check("loadpath: nothing reachable from loading touches a Unity member", hits.Count == 0);
                Check("loadpath: the deferred taunt and config code isn't on the load path",
                    !reached.Any(r => r.Name == "ClearIfStale" || r.Name == "Tick" || r.Name == "DefaultRunActive" || r.Name == "DefaultFindBody"));
                Check("loadpath: the three run-start changes' patch steps (prefixes, transpilers, the event raise) aren't on the load path",
                    !reached.Any(r => (r.DeclaringType.Name == "GoFasterRexLaunch" || r.DeclaringType.Name == "DefibHealSources" || r.DeclaringType.Name == "ClawPurchaseEvent")
                        && (r.Name == "Transpiler" || r.Name.EndsWith("Prefix") || r.Name == "Popped" || r.Name == "UnityBody" || r.Name == "Raise" || r.Name == "SodaBegin")));
                Check("loadpath: the Go Faster changes' patch steps, the survivor boosts, the item lookup and the launch pad aren't on the load path",
                    !reached.Any(r => r.DeclaringType.Name == "SurvivorBoosts" || r.DeclaringType.Name == "GoFasterItem" || r.DeclaringType.Name == "Pad"
                        || (r.DeclaringType.Name == "GoFasterBoosts" || r.DeclaringType.Name == "IceWallLaunchPad") && r.Name != "Apply" && r.Name != ".cctor"));
                Check("loadpath: the launch pad's Unity work (the pillar, the pad) is in its run-start step",
                    later.Any(x => x.StartsWith("IceWallLaunchPad.Patch:") && x.Contains("AddComponent")));
                Check("loadpath: the visuals' Unity work (the recolour, the material copy, the icon drawing) is in their run-start steps",
                    later.Any(x => x.StartsWith("TauntVisuals.Recolour:") && x.Contains("SetColor")) && later.Any(x => x.StartsWith("ChestplateMaterial.Matte:") && x.Contains("DisableKeyword"))
                    && later.Any(x => x.StartsWith("PackBoxClosedIcon.Copy:") && x.Contains("Blit")));
                Check("loadpath: the visuals' steps, the marker hook and the asset loader aren't on the load path",
                    !reached.Any(r => r.DeclaringType.Name == "AddressableAsset" || (r.DeclaringType.Name == "TauntVisuals" || r.DeclaringType.Name == "ChestplateMaterial"
                        || r.DeclaringType.Name == "PackBoxClosedIcon") && r.Name != "Apply" && r.Name != ".cctor"));
                Check("loadpath: the optional ideas' patch steps, hooks, game text and the preview's Unity work aren't on the load path",
                    !reached.Any(r => r.DeclaringType.Name == "GameText" || (r.DeclaringType.Name == "RerollStagePrice" || r.DeclaringType.Name == "SpeedispenserTopUp"
                        || r.DeclaringType.Name == "AntiAirDeathQuotes" || r.DeclaringType.Name == "PackBoxGhost" || r.DeclaringType.Name == "Preview"
                        || r.DeclaringType.Name == "PinballVelocityLead" || r.DeclaringType.Name == "WranglerAimAssist")
                        && r.Name != "Apply" && r.Name != "Text" && r.Name != ".cctor"));
                Check("loadpath: the preview's asset step (the blueprint's blob light) is in its run-start step; its per-frame copy runs from its hook",
                    later.Any(x => x.StartsWith("PackBoxGhost.BlobLight:") && x.Contains("get_transform")));
                Check("loadpath: the two author-intent changes' patch steps, hooks and Unity answers aren't on the load path",
                    !reached.Any(r => (r.DeclaringType.Name == "NautilusExactSelfHit" || r.DeclaringType.Name == "PinballPhaseRound" || r.DeclaringType.Name == "FirstHit")
                        && r.Name != "Apply" && r.Name != ".cctor"));
                Check("loadpath: the walk sees Phase Round's hit listener as Unity work (control for the check above)",
                    UnityReach(m, new[] { Method(m.GetType("TinkersSatchelUnofficialPatch.PinballPhaseRound"), "UnityListen") },
                        new HashSet<Cecil.MethodDefinition>()).Any(x => x.Contains("AddListener")));
                Check("loadpath: the item displays' filling, rule building and prefab lookup aren't on the load path (they run at the end of TinkersSatchel's plugin start)",
                    !reached.Any(r => r.DeclaringType.Name == "ItemDisplays" && r.Name != "Apply" && r.Name != "Resolve" && !r.Name.StartsWith("<Resolve>") && r.Name != "RulesFieldOf" && r.Name != ".cctor")
                    && !reached.Any(r => r.DeclaringType.Name == "SeekerDisplays" && r.Name != ".cctor"));
                Check("loadpath: the walk sees the displays' rule building as Unity work (control for the check above)",
                    UnityReach(m, new[] { Method(m.GetType("TinkersSatchelUnofficialPatch.ItemDisplays"), "Make") },
                        new HashSet<Cecil.MethodDefinition>()).Any(x => x.Contains("UnityEngine.Vector3")));
                Check("loadpath: the broken drone effects' build steps (prefab lookup, copy, sparks, asset load) aren't on the load path",
                    !reached.Any(r => r.DeclaringType.Name == "BrokenDroneEffects" && r.Name != "Apply"));
                var control = UnityReach(m, new[] { Method(m.GetType("TinkersSatchelUnofficialPatch.TauntStaleTarget"), "ClearIfStale") }, new HashSet<Cecil.MethodDefinition>());
                Check("loadpath: the walk does catch a Unity call (control: the taunt body lookup)", control.Any(x => x.Contains("GetComponent")));
                Check("loadpath: the build carries the AI disclosure", m.Assembly.CustomAttributes.Any(a => a.AttributeType.Name == "AssemblyMetadataAttribute"
                    && (string)a.ConstructorArguments[0].Value == "AI_Assisted_Creation"));
            });
        }

        // ---------- census: TinkersSatchel's hooks against the current MMHOOK ----------

        static void Census()
        {
            Real2("census: TinkersSatchel.dll and MMHOOK_RoR2.dll", Plugin("TinkersSatchel.dll"), Plugin("MMHOOK_RoR2.dll"), (t, mm) =>
            {
                var mismatches = new List<string>();
                var missing = new SortedDictionary<string, SortedSet<string>>();
                void Missing(string type, Cecil.MethodDefinition where)
                {
                    if (!missing.TryGetValue(type, out var users)) missing[type] = users = new SortedSet<string>();
                    users.Add(where.DeclaringType.FullName.Replace("ThinkInvisible.TinkersSatchel.", "") + "." + where.Name);
                }
                int hooks = 0;
                foreach (var md in AllTypes(t).SelectMany(x => x.Methods))
                {
                    foreach (var ins in Body(md))
                    {
                        if (ins.Operand is Cecil.TypeReference tr0 && tr0.Scope?.Name?.StartsWith("MMHOOK") == true && mm.GetType(tr0.FullName) == null) Missing(tr0.FullName, md);
                        if (!(ins.Operand is Cecil.MemberReference mr) || mr.DeclaringType?.Scope?.Name?.StartsWith("MMHOOK") != true) continue;
                        if (mm.GetType(mr.DeclaringType.FullName) == null) Missing(mr.DeclaringType.FullName, md);
                        if (ins.OpCode.Code != Cil.Code.Newobj || !mr.DeclaringType.Name.StartsWith("hook_")) continue;
                        hooks++;
                        var handler = ins.Previous?.Operand as Cecil.MethodReference;
                        var now = mm.GetType(mr.DeclaringType.FullName)?.Methods.FirstOrDefault(x => x.Name == "Invoke");
                        if (handler == null || now == null) continue;
                        // compare everything after orig: self and the method's parameters, then the return type
                        var hp = handler.Parameters.Skip(1).Select(x => x.ParameterType.FullName);
                        var np = now.Parameters.Skip(1).Select(x => x.ParameterType.FullName);
                        if (!hp.SequenceEqual(np) || handler.ReturnType.FullName != now.ReturnType.FullName)
                            mismatches.Add($"{md.DeclaringType.Name}.{md.Name}: {handler.Name} ({string.Join(", ", hp)}) -> {handler.ReturnType.Name}, but {mr.DeclaringType.FullName} is now ({string.Join(", ", np)}) -> {now.ReturnType.Name}");
                    }
                }
                Console.WriteLine($"      {hooks} On.* hooks made in TinkersSatchel.dll");
                foreach (var x in mismatches) Console.WriteLine("      shape changed: " + x);
                foreach (var x in missing) Console.WriteLine($"      no longer in MMHOOK: {x.Key}, used in {string.Join(", ", x.Value)}");
                Check("census: the language hook no longer fits the game", mismatches.Any(x => x.Contains("Language_SetCurrentLanguage")));
                Check("census: Unstable Bomb's zone hook no longer fits the game", mismatches.Any(x => x.Contains("TryZoneStart")));
                Check("census: Timelost Rum's orig_FireProjectile no longer exists in MMHOOK", missing.Keys.Any(x => x.EndsWith("orig_FireProjectile")));
            });
        }
    }
}
