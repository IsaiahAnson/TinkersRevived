// TinkersSatchel Unofficial Patch: a BepInEx 5 preloader patcher for Risk of Rain 2.
// TinkersSatchel 6.0.1 (ThinkInvis, deprecated) expects the game before 1.5.0. On game 1.5.x its startup stops at a hook
// that no longer matches the game. None of TinkersSatchel's code or files are included: its types and methods are named
// here as strings, and the changes are made in memory once its DLL loads. Nothing is written to disk apart from this
// patch's own settings file. Remove this DLL to undo everything.
// AI disclosure: written with Claude (Anthropic) under the author's direction. See README.md.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Mono.Cecil;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("patchtest")]

namespace TinkersSatchelUnofficialPatch
{
    public static class Preloader
    {
        // BepInEx patcher contract. No game DLL is changed at preload, so the target list is empty and Patch never runs.
        public static IEnumerable<string> TargetDLLs { get; } = new string[0];
        public static void Patch(AssemblyDefinition assembly) { }

        public const string HarmonyId = "mentalize.tinkerssatchel.unofficialpatch";
        public const string ModAssemblyName = "TinkersSatchel";
        internal static ManualLogSource Log = BepInEx.Logging.Logger.CreateLogSource("TinkersSatchel Unofficial Patch");
        internal static Settings Config = Settings.Defaults();
        static int seen;   // 1 once TinkersSatchel has loaded

        // Runs after the preloader and before any plugin loads. TinkersSatchel sets up its items in its own Awake, so the
        // changes have to be in place the moment its DLL loads, which a normal plugin can't guarantee.
        public static void Finish()
        {
            try { Config = Settings.Load(Path.Combine(Paths.ConfigPath, Settings.FileName)); }
            catch (Exception e) { Log.LogError("The settings file couldn't be read, so every change uses its default: " + e.Message); }
            Log.LogInfo(Config.Summary());
            AppDomain.CurrentDomain.AssemblyLoad += (_, e) => OnAssemblyLoad(e.LoadedAssembly);
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                OnAssemblyLoad(asm);
        }

        static void OnAssemblyLoad(Assembly asm)
        {
            if (NameOf(asm) != ModAssemblyName || Interlocked.Exchange(ref seen, 1) != 0) return;
            try
            {
                Apply(new Harmony(HarmonyId), asm, Plan.For(Config, CompatShieldState.Read()));
            }
            catch (Exception e)
            {
                Log.LogError("Not applied: " + e);
            }
        }

        // Everything here runs while TinkersSatchel's DLL loads, which can be inside the engine's own assembly loading:
        // Harmony patches, reflection and event subscriptions only. Nothing on this path may create or call into Unity
        // objects (tests\patchtest mode "loadpath" checks the built DLL for that).
        public static void Apply(Harmony h, Assembly mod, Plan plan)
        {
            Log.LogInfo($"TinkersSatchel found (assembly {mod.GetName().Version})");
            foreach (var line in plan.StepAside)
                Log.LogInfo(line);
            if (plan.HandlerLookup) Guarded("Handler lookup", () => HandlerLookup.Apply(h, mod));
            if (plan.HookGuard)
                Guarded("Outdated hooks", () => OutdatedHookGuard.Apply(h, mod, plan.SkipOutdatedHooks,
                    plan.ItemTextRefresh ? () => ItemTextRefresh.OnLanguageHookRejected(h, mod) : (Action)null));
            if (plan.ItemSetupIsolation)
            {
                Guarded("Item setup isolation", () => ItemSetupIsolation.Apply(h, mod, "SetupAll_PluginAwake", "SetupConfig", "SetupAttributes", "SetupBehavior"));
                Guarded("Item setup isolation", () => ItemSetupIsolation.Apply(h, mod, "SetupAll_PluginStart", "SetupLate", "Install"));
            }
            if (plan.AutoConfigUpdate) Guarded("Config update", () => AutoConfigUpdate.Apply(h, mod));
            if (plan.TauntStaleTarget) Guarded("Taunt stale target", () => TauntStaleTarget.Apply(h, mod, GameAssembly()));
            if (plan.IcarusMissingMaster) Guarded("Icarus missing master", () => IcarusMissingMaster.Apply(h, mod, GameAssembly()));
            if (plan.HeadsetNoInventory) Guarded("Headset no inventory", () => HeadsetNoInventory.Apply(h, mod));
            RemovedHooks.WranglerBoost = plan.WranglerRechargeBoost;
            if (plan.RemovedHookReplacements) Guarded("Removed hooks", () => ApplyRemovedHooks(h, mod));
            if (plan.GoFasterRexLaunch) Guarded("Go-Faster REX launch", () => GoFasterRexLaunch.Apply(h, mod, GameAssembly()));
            if (plan.DefibHealSources) Guarded("Defib heal sources", () => DefibHealSources.Apply(h, mod, GameAssembly()));
            if (plan.ClawPurchaseEvent) Guarded("Claw purchase event", () => ClawPurchaseEvent.Apply(h, mod, GameAssembly()));
            if (plan.BrokenDroneEffects) Guarded("Broken drone effects", () => BrokenDroneEffects.Apply(h, mod, GameAssembly()));
            if (plan.NautilusExactSelfHit) Guarded("Nautilus exact self-hit", () => NautilusExactSelfHit.Apply(h, mod, GameAssembly()));
            if (plan.PinballPhaseRound) Guarded("Pinball Wizard on Phase Round", () => PinballPhaseRound.Apply(h, mod, GameAssembly()));
            GoFasterBoosts.Fracs = plan.GoFasterFracs;
            IceWallLaunchPad.Frac = plan.GoFasterFracs.TryGetValue("IceWallLaunchFrac", out var padFrac) ? padFrac : IceWallLaunchPad.Frac;
            if (plan.GoFasterHuntressBlink || plan.GoFasterSurvivorBoosts)
                Guarded("Go Faster", () => GoFasterBoosts.Apply(h, mod, GameAssembly(), plan.GoFasterHuntressBlink, plan.GoFasterSurvivorBoosts));
            if (plan.GoFasterIceWallLaunchPad) Guarded("Ice Wall launch pad", () => IceWallLaunchPad.Apply(h, mod, GameAssembly()));
            if (plan.TauntVisuals) Guarded("Taunt visuals", () => TauntVisuals.Apply(h, mod, GameAssembly()));
            if (plan.ChestplateMaterial) Guarded("Chestplate material", () => ChestplateMaterial.Apply(h, mod, GameAssembly()));
            if (plan.PackBoxClosedIcon) Guarded("Cardboard Box icon", () => PackBoxClosedIcon.Apply(h, mod, GameAssembly()));
            if (plan.NewSurvivorDisplays) Guarded("Item displays on newer survivors", () => ItemDisplays.Apply(h, mod, GameAssembly()));
            if (plan.RecombobulatorStagePrice) Guarded("Recombobulator stage price", () => RerollStagePrice.Apply(h, mod, GameAssembly()));
            if (plan.SpeedispenserTopUp) Guarded("Speedispenser top-up", () => SpeedispenserTopUp.Apply(h, mod, GameAssembly()));
            // The quotes' text goes in on every PC, so a client can show the quote its host picked.
            Guarded("Anti-Air death quotes text", () => AntiAirDeathQuotes.Text(GameAssembly()));
            if (plan.AntiAirDeathQuotes) Guarded("Anti-Air death quotes", () => AntiAirDeathQuotes.Apply(h, mod, GameAssembly()));
            if (plan.PackBoxGhost) Guarded("Cardboard Box preview", () => PackBoxGhost.Apply(h, mod, GameAssembly()));
            if (plan.PinballVelocityLead) Guarded("Pinball Wizard velocity lead", () => PinballVelocityLead.Apply(h, mod, GameAssembly()));
            if (plan.WranglerAimAssist) Guarded("RC Controller aim assist", () => WranglerAimAssist.Apply(h, mod, GameAssembly()));
            Guarded("Caller check", () =>
            {
                var bad = PatchedCallerReaders(mod);
                if (bad.Count > 0)
                    Log.LogError($"A patch sits on {string.Join(", ", bad)}, which finds TinkersSatchel's item classes by its caller: on this game TinkersSatchel's items can go missing. Turn this patch's newest settings off one at a time, or remove the other mod that patches it, and report this line");
            });
        }

        // Items whose install uses a removed hook get it rebuilt with a replacement (ItemRebuild + RemovedHooks); Unstable Bomb's
        // hook still exists with a different return type, so its replacement follows the hook guard's skip of it.
        static void ApplyRemovedHooks(Harmony h, Assembly mod)
        {
            var replacements = RemovedHooks.Create(h, mod);
            // The guard's events first, so a rebuild that fails to apply can't take Unstable Bomb's replacement with it.
            OutdatedHookGuard.HookSkipped += (target, hook) => SwitchReplacement(replacements, hook, true);
            OutdatedHookGuard.RemoveIgnored += (target, hook) => SwitchReplacement(replacements, hook, false);
            ItemRebuild.Apply(h, mod, replacements);
        }

        static void SwitchReplacement(Dictionary<string, Action<object, bool>> replacements, Delegate hook, bool on)
        {
            var key = RemovedHooks.KeyOf(hook);
            if (key != null && hook.Target != null && replacements.TryGetValue(key, out var set)) set(hook.Target, on);
        }

        /// <summary>Module's methods that find TinkersSatchel's classes through Assembly.GetCallingAssembly.</summary>
        internal static readonly string[] CallerReaders = { "InitAll", "InitDirect", "InitModules" };

        /// <summary>The caller-reading methods a Harmony patch sits on, by name: TinkersSatchelPlugin.Awake (it calls InitAll,
        /// so a patch there changes the caller InitAll sees) and Module's Init methods. Empty when all is well. On the game's
        /// Mono such a patch means no module class is found and every TinkersSatchel item goes missing.</summary>
        internal static List<string> PatchedCallerReaders(Assembly mod)
        {
            const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            var found = new List<string>();
            void Look(Type type, Func<MethodInfo, bool> which)
            {
                if (type == null) return;
                foreach (var m in type.GetMethods(any).Where(which))
                {
                    HarmonyLib.Patches info;
                    try { info = Harmony.GetPatchInfo(m); }
                    catch (Exception) { continue; }
                    if (info != null && info.Prefixes.Count + info.Postfixes.Count + info.Transpilers.Count + info.Finalizers.Count > 0)
                        found.Add(type.Name + "." + m.Name);
                }
            }
            Look(mod?.GetType(ItemDisplays.PluginType), m => m.Name == "Awake");
            Look(mod?.GetType(ItemDisplays.LoopType), m => CallerReaders.Contains(m.Name));
            return found.Distinct().ToList();
        }

        static void Guarded(string what, Action apply)
        {
            try { apply(); }
            catch (Exception e) { Log.LogError($"{what}: not applied: {e}"); }
        }

        internal static Assembly GameAssembly() =>
            AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => NameOf(a) == "RoR2");

        internal static string NameOf(Assembly asm)
        {
            try { return asm.GetName().Name; }
            catch { return null; }
        }

        internal static Exception Innermost(Exception e)
        {
            while (e is TargetInvocationException tie && tie.InnerException != null)
                e = tie.InnerException;
            return e;
        }
    }

    /// <summary>Which changes run this launch: the settings, minus anything CompatShield already does.</summary>
    public sealed class Plan
    {
        public bool SkipOutdatedHooks, ItemTextRefresh, ItemSetupIsolation, AutoConfigUpdate, TauntStaleTarget, IcarusMissingMaster, HeadsetNoInventory,
            HandlerLookup, RemovedHookReplacements, WranglerRechargeBoost = true, GoFasterRexLaunch, DefibHealSources, ClawPurchaseEvent, BrokenDroneEffects, NautilusExactSelfHit, PinballPhaseRound,
            GoFasterHuntressBlink, GoFasterSurvivorBoosts, GoFasterIceWallLaunchPad, TauntVisuals, ChestplateMaterial, PackBoxClosedIcon, NewSurvivorDisplays,
            RecombobulatorStagePrice, SpeedispenserTopUp, AntiAirDeathQuotes, PackBoxGhost, PinballVelocityLead, WranglerAimAssist;
        public Dictionary<string, float> GoFasterFracs = Settings.Numbers.ToDictionary(n => n.key, n => n.value);
        public readonly List<string> StepAside = new List<string>();

        // The hook guard also spots the language hook, so it is needed for either change.
        public bool HookGuard => SkipOutdatedHooks || ItemTextRefresh;

        public static Plan For(Settings s, CompatShieldState cs)
        {
            var p = new Plan();
            p.SkipOutdatedHooks = Take(p, s.SkipOutdatedHooks, cs.HookShield, "SkipOutdatedHooks", "OutdatedHookGuard");
            p.ItemSetupIsolation = Take(p, s.ItemSetupIsolation, cs.TinkersSatchelFixes, "ItemSetupIsolation", "TinkersSatchelFixes");
            p.AutoConfigUpdate = Take(p, s.AutoConfigUpdate, cs.TinkersSatchelFixes, "AutoConfigUpdate", "TinkersSatchelFixes");
            // CompatShield starts its own text refresh only from its outdated-hook guard, so it needs both of its settings.
            p.ItemTextRefresh = Take(p, s.ItemTextRefresh, cs.TinkersSatchelFixes && cs.HookShield, "ItemTextRefresh", "TinkersSatchelFixes and OutdatedHookGuard");
            p.TauntStaleTarget = Take(p, s.TauntStaleTarget, cs.ErrorLoopGuards, "TauntStaleTarget", "ErrorLoopGuards");
            p.IcarusMissingMaster = Take(p, s.IcarusMissingMaster, cs.ErrorLoopGuards, "IcarusMissingMaster", "ErrorLoopGuards");
            p.HeadsetNoInventory = Take(p, s.HeadsetNoInventory, cs.HeadsetCostFix, "HeadsetNoInventory", "HeadsetCostFix");
            // CompatShield has neither of these. The replacements need this patch's own isolation (the startup install goes
            // through it) and the handler lookup (the rebuilt install subscribes hooks from the same classes).
            p.HandlerLookup = s.HandlerLookup;
            p.RemovedHookReplacements = s.RemovedHookReplacements;
            p.WranglerRechargeBoost = s.WranglerRechargeBoost;
            // CompatShield has none of these either: they finish parts of items their author left undone.
            p.GoFasterRexLaunch = s.GoFasterRexLaunch;
            p.DefibHealSources = s.DefibHealSources;
            p.ClawPurchaseEvent = s.ClawPurchaseEvent;
            p.BrokenDroneEffects = s.BrokenDroneEffects;
            p.NautilusExactSelfHit = s.NautilusExactSelfHit;
            p.PinballPhaseRound = s.PinballPhaseRound;
            p.GoFasterHuntressBlink = s.GoFasterHuntressBlink;
            p.GoFasterSurvivorBoosts = s.GoFasterSurvivorBoosts;
            p.GoFasterIceWallLaunchPad = s.GoFasterIceWallLaunchPad;
            p.GoFasterFracs = new Dictionary<string, float>(s.Fracs);
            p.TauntVisuals = s.TauntVisuals;
            p.ChestplateMaterial = s.ChestplateMaterial;
            p.PackBoxClosedIcon = s.PackBoxClosedIcon;
            p.NewSurvivorDisplays = s.NewSurvivorDisplays;
            // Optional ideas, off by default: CompatShield has none of them.
            p.RecombobulatorStagePrice = s.RecombobulatorStagePrice;
            p.SpeedispenserTopUp = s.SpeedispenserTopUp;
            p.AntiAirDeathQuotes = s.AntiAirDeathQuotes;
            p.PackBoxGhost = s.PackBoxGhost;
            p.PinballVelocityLead = s.PinballVelocityLead;
            p.WranglerAimAssist = s.WranglerAimAssist;
            if (p.RemovedHookReplacements && !(p.ItemSetupIsolation && p.HandlerLookup))
            {
                p.RemovedHookReplacements = false;
                p.StepAside.Add("RemovedHookReplacements needs this patch's ItemSetupIsolation and HandlerLookup, and one of them is off or left to CompatShield, so it is off this launch");
            }
            // Unstable Bomb's replacement switches on when this patch's hook guard skips the bomb's old hook.
            if (p.RemovedHookReplacements && !p.SkipOutdatedHooks)
                p.StepAside.Add("Unstable Bomb's replacement needs this patch's SkipOutdatedHooks, which is off or left to CompatShield, so Unstable Bomb keeps its old zone behaviour this launch");
            // The closed-box drawing is shown by the Cardboard Box replacement; without it the box can't load on game 1.5.x.
            if (p.PackBoxClosedIcon && !p.RemovedHookReplacements)
            {
                p.PackBoxClosedIcon = false;
                p.StepAside.Add("PackBoxClosedIcon is shown through this patch's Cardboard Box replacement, which is off this launch, so it is off too");
            }
            if (p.PackBoxGhost && !p.RemovedHookReplacements)
            {
                p.PackBoxGhost = false;
                p.StepAside.Add("PackBoxGhost needs this patch's Cardboard Box replacement, which loads the box and is off this launch, so it is off too");
            }
            return p;
        }

        static bool Take(Plan p, bool wanted, bool compatShieldDoesIt, string ours, string theirs)
        {
            if (!wanted) return false;
            if (!compatShieldDoesIt) return true;
            p.StepAside.Add($"CompatShield makes the same change with {theirs} on, so {ours} is left to it");
            return false;
        }
    }
}
