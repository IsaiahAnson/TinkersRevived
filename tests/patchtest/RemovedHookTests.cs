// Checks for the removed-hook work (0.2.0): HandlerLookup (MonoMod finds handlers by name), ItemRebuild (an item's
// Install and Uninstall rebuilt without the hook the game removed) and RemovedHooks (the replacement hooks). Each mode
// drives the patch on stand-ins (RemovedHookStandIns.cs), then reads the real DLLs with Cecil for the names it relies on.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using EntityStates;
using EntityStates.Mage.Weapon;
using EntityStates.Treebot.Weapon;
using HarmonyLib;
using MonoMod.RuntimeDetour;
using MonoMod.RuntimeDetour.HookGen;
using MonoMod.Utils;
using PatchTest.Hooks;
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
        // ---------- lookup: HandlerLookup against the real MonoMod ----------

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int LookupTarget(int x) => x + 1;

        /// <summary>A DLL shaped like a TinkersSatchel item class after the game update: methods that take a type that no
        /// longer exists (like a removed MMHOOK hook type), then the hook handler Times10. Mono's GetMethods fails on any such
        /// method; .NET Framework only when it reads one's parameters, so the broken overload of Times10 (same name, same
        /// parameter count, first in the class) is what makes MonoMod's own walk fail here.</summary>
        static Assembly BuildLookupStandIn()
        {
            const string name = "LookupStandIn";
            var ad = Cecil.AssemblyDefinition.CreateAssembly(new Cecil.AssemblyNameDefinition(name, new Version(1, 0, 0, 0)), name, Cecil.ModuleKind.Dll);
            var md = ad.MainModule;
            var t = new Cecil.TypeDefinition(name, "Handlers",
                Cecil.TypeAttributes.Public | Cecil.TypeAttributes.Abstract | Cecil.TypeAttributes.Sealed | Cecil.TypeAttributes.Class, md.TypeSystem.Object);
            md.Types.Add(t);
            var broken = new Cecil.MethodDefinition("Broken", Cecil.MethodAttributes.Public | Cecil.MethodAttributes.Static, md.TypeSystem.Void);
            broken.Parameters.Add(new Cecil.ParameterDefinition("x", Cecil.ParameterAttributes.None,
                new Cecil.TypeReference("System", "TypeThisGameRemoved", md, md.TypeSystem.CoreLibrary)));
            broken.Body.GetILProcessor().Emit(Cil.OpCodes.Ret);
            t.Methods.Add(broken);
            var overload = new Cecil.MethodDefinition("Times10", Cecil.MethodAttributes.Public | Cecil.MethodAttributes.Static, md.TypeSystem.Int32);
            overload.Parameters.Add(new Cecil.ParameterDefinition("orig", Cecil.ParameterAttributes.None,
                new Cecil.TypeReference("System", "TypeThisGameRemoved", md, md.TypeSystem.CoreLibrary)));
            overload.Parameters.Add(new Cecil.ParameterDefinition("x", Cecil.ParameterAttributes.None, md.TypeSystem.Int32));
            var oil = overload.Body.GetILProcessor();
            oil.Emit(Cil.OpCodes.Ldc_I4_0);
            oil.Emit(Cil.OpCodes.Ret);
            t.Methods.Add(overload);
            var times = new Cecil.MethodDefinition("Times10", Cecil.MethodAttributes.Public | Cecil.MethodAttributes.Static, md.TypeSystem.Int32);
            times.Parameters.Add(new Cecil.ParameterDefinition("orig", Cecil.ParameterAttributes.None, md.ImportReference(typeof(Func<int, int>))));
            times.Parameters.Add(new Cecil.ParameterDefinition("x", Cecil.ParameterAttributes.None, md.TypeSystem.Int32));
            var il = times.Body.GetILProcessor();
            il.Emit(Cil.OpCodes.Ldarg_0);
            il.Emit(Cil.OpCodes.Ldarg_1);
            il.Emit(Cil.OpCodes.Callvirt, md.ImportReference(typeof(Func<int, int>).GetMethod("Invoke")));
            il.Emit(Cil.OpCodes.Ldc_I4_S, (sbyte)10);
            il.Emit(Cil.OpCodes.Mul);
            il.Emit(Cil.OpCodes.Ret);
            t.Methods.Add(times);
            using (var ms = new MemoryStream())
            {
                ad.Write(ms);
                return Assembly.Load(ms.ToArray());
            }
        }

        static void Lookup()
        {
            Check("lookup: MonoMod's member lookup has the shape HandlerLookup patches (BepInEx's MonoMod.Utils)", HandlerLookup.Target() != null);
            var standIn = BuildLookupStandIn();
            bool TakesFunc(MethodInfo m)
            {
                try { return m.GetParameters()[0].ParameterType == typeof(Func<int, int>); }
                catch (TypeLoadException) { return false; }
            }
            var times10 = standIn.GetType("LookupStandIn.Handlers").GetMethods().Single(m => m.Name == "Times10" && TakesFunc(m));
            var target = typeof(Program).GetMethod(nameof(LookupTarget));
            var scratch = Cecil.ModuleDefinition.CreateModule("LookupScratch", Cecil.ModuleKind.Dll);

            var before = Catch(() => scratch.ImportReference(times10).ResolveReflection());
            if (before != null) Console.WriteLine("      without the patch: " + Preloader.Innermost(before).GetType().Name + ": " + Preloader.Innermost(before).Message);
            Check("lookup control: without the patch MonoMod can't find a handler next to a method that can't load",
                before != null && Preloader.Innermost(before) is TypeLoadException tle && tle.Message.Contains("TypeThisGameRemoved"));
            var hookBefore = Catch(() => new Hook(target, times10).Dispose());
            Check("lookup control: so an On.* hook on that handler can't be built either", hookBefore != null);
            Check("lookup control: the method is untouched after the failed hook", LookupTarget(1) == 2);

            var h = new Harmony("patchtest.lookup");
            HandlerLookup.Apply(h, standIn);
            Check("lookup: Apply logs its line", Logged("Handler lookup: MonoMod finds TinkersSatchel's hook handlers by name"));
            MemberInfo found = null;
            Check("lookup: with the patch the handler is found", NoThrow(() => found = scratch.ImportReference(times10).ResolveReflection()) && Equals(found, times10));
            Check("lookup: the method that can't load is reported once, by name",
                CountLogged("Handler lookup: skipped Handlers.Times10, which can't load on this game version (TypeLoadException)") == 1);
            Hook hook = null;
            Check("lookup: an On.* hook on that handler now builds and runs", NoThrow(() => hook = new Hook(target, times10)) && LookupTarget(1) == 20);
            hook?.Dispose();
            Check("lookup: with the hook removed the method runs as before", LookupTarget(1) == 2);
            int foundBefore = HandlerLookup.Found;
            var other = scratch.ImportReference(typeof(Program).GetMethod(nameof(Check), Any));
            Check("lookup: a method from any other assembly goes through MonoMod's own lookup",
                Equals(other.ResolveReflection(), typeof(Program).GetMethod(nameof(Check), Any)) && HandlerLookup.Found == foundBefore);
        }

        // ---------- rebuild: ItemRebuild on stand-in items ----------

        static void Rebuild()
        {
            var me = typeof(Program).Assembly;
            var findType = ItemRebuild.FindType;
            ItemRebuild.FindType = (asm, name) => name == typeof(GoneHooks).FullName ? null : findType(asm, name);   // GoneHooks plays a removed MMHOOK class
            ItemRebuild.ModPath = () => me.Location;

            // Only a missing subscription in a hook assembly (MMHOOK) counts as removed; the stand-ins live in this one.
            using (var own = Cecil.ModuleDefinition.ReadModule(me.Location))
            {
                var install = own.GetType("ThinkInvisible.TinkersSatchel.Rebuildable").Methods.First(x => x.Name == "Install");
                Check("rebuild: by default a missing subscription outside MMHOOK (a soft dependency) isn't counted as a removed hook",
                    ItemRebuild.CountRemoved(install) == 0);
                var defaultScope = ItemRebuild.IsHookScope;
                ItemRebuild.IsHookScope = s => s == me.GetName().Name || defaultScope(s);
                Check("rebuild: with the stand-in assembly counted as a hook assembly, GoneHooks is the one removed hook", ItemRebuild.CountRemoved(install) == 1);
            }
            Check("rebuild: a handler that fits its delegate is accepted",
                ItemRebuild.HandlerMatches(typeof(Rebuildable).GetMethod("LiveHooks_OnThing", BindingFlags.NonPublic | BindingFlags.Instance), typeof(Action<int>)));
            Check("rebuild: a handler with other parameters, or another return type, doesn't fit (it is skipped like the hook guard does)",
                !ItemRebuild.HandlerMatches(typeof(Rebuildable).GetMethod("LiveHooks_OnThing", BindingFlags.NonPublic | BindingFlags.Instance), typeof(Action<string>))
                && !ItemRebuild.HandlerMatches(typeof(Rebuildable).GetMethod("LiveHooks_OnThing", BindingFlags.NonPublic | BindingFlags.Instance), typeof(Func<int, int>))
                && !ItemRebuild.HandlerMatches(typeof(Rebuildable).GetMethod("LiveHooks_OnThing", BindingFlags.NonPublic | BindingFlags.Instance), typeof(Action<int, int>)));
            Check("rebuild: a handler taking a base type of the delegate's parameter fits (as delegates allow)",
                ItemRebuild.HandlerMatches(typeof(object).GetMethod("Equals", new[] { typeof(object) }), typeof(Func<string, bool>)));
            var switched = new List<string>();
            var replacements = new Dictionary<string, Action<object, bool>>
            {
                ["Rebuildable.GoneHooks_OnGone"] = (item, on) => switched.Add(item.GetType().Name + (on ? " on" : " off")),
                ["StaticRebuildable.StaticGone"] = (item, on) => switched.Add(item.GetType().Name + (on ? " on" : " off")),
                ["NotRebuildable.Handler"] = (item, on) => switched.Add("NotRebuildable"),
                ["RumLike.Gone"] = (item, on) => switched.Add(item.GetType().Name + (on ? " on" : " off")),
                ["RumLike.Melee_IL"] = (item, on) => switched.Add("RumLike.Melee_IL" + (on ? " on" : " off")),
                ["RefitOnly.Melee_IL"] = (item, on) => switched.Add("RefitOnly.Melee_IL" + (on ? " on" : " off")),
            };
            // RumLike's Melee IL hook plays Timelost Rum's melee hook: it still exists but no longer fits (a refit).
            var defaultRefit = ItemRebuild.IsRefit;
            ItemRebuild.IsRefit = (k, hook) => ((k == "RumLike.Melee_IL" || k == "RefitOnly.Melee_IL") && hook == typeof(ILHooks).FullName + ".Melee") || defaultRefit(k, hook);
            var h = new Harmony("patchtest.rebuild");
            ItemRebuild.Apply(h, me, replacements);
            Check("rebuild: Apply finds the Enabled setting's Install and Uninstall calls", ItemRebuild.ClosureCalls == 2 && !Logged("weren't found"));
            Check("rebuild: Apply logs its line", Logged("Removed hooks: items whose setup uses a hook this game version removed get that setup rebuilt"));

            Module.Calls.Clear();
            var item = new Rebuildable();
            Check("rebuild: an item with a removed hook runs its rebuilt Install", ItemRebuild.TryRun(item, "Install"));
            Console.WriteLine("      rebuilt: " + string.Join(", ", ItemRebuild.RebuiltNames));
            Check("rebuild: only methods with a removed hook are rebuilt, and the count is logged",
                ItemRebuild.RebuiltNames.OrderBy(x => x).SequenceEqual(new[] { "Rebuildable.Install", "Rebuildable.Uninstall", "RefitOnly.Install", "RefitOnly.Uninstall",
                    "RumLike.Install", "RumLike.Uninstall", "StaticRebuildable.Install" }.OrderBy(x => x))
                && Logged("Removed hooks: rebuilt 7 item setup steps"));
            Check("rebuild: the base call runs once, non-virtually, and the item's own override doesn't run (it would subscribe the removed hook)",
                Module.Calls.SequenceEqual(new[] { "Module.Install" }) && GoneHooks.Count == 0);
            LiveHooks.Raise(7);
            Check("rebuild: the hook that still exists is subscribed through the item's own handler", LiveHooks.Count == 1 && item.Seen.SequenceEqual(new[] { 7 }));
            Check("rebuild: the removed hook switches its replacement on for this item, and nothing subscribes it", switched.SequenceEqual(new[] { "Rebuildable on" }) && GoneHooks.Count == 0);
            Check("rebuild: Uninstall is rebuilt too: base call, live hook removed, replacement off",
                ItemRebuild.TryRun(item, "Uninstall") && Module.Calls.Last() == "Module.Uninstall" && LiveHooks.Count == 0 && switched.Last() == "Rebuildable off");
            Check("rebuild: static handlers (ldnull) work too", ItemRebuild.TryRun(new StaticRebuildable(), "Install") && LiveHooks.StaticCount == 1 && switched.Last() == "StaticRebuildable on");
            Check("rebuild: a method with other code next to the removed hook is left alone and logged",
                !ItemRebuild.TryRun(new NotRebuildable(), "Install") && Logged("NotRebuildable.Install uses a hook this game version removed and can't be rebuilt (unexpected"));
            Check("rebuild: a removed hook with no replacement is left alone and logged",
                !ItemRebuild.TryRun(new NoReplacement(), "Install") && Logged("NoReplacement.Install uses a hook this game version removed and can't be rebuilt (no replacement for NoReplacement.Other)"));
            Check("rebuild: an item whose hooks all still exist isn't rebuilt", !ItemRebuild.TryRun(new Untouched(), "Install"));
            Check("rebuild: steps other than Install and Uninstall aren't touched", !ItemRebuild.TryRun(item, "SetupLate"));
            Check("rebuild: nothing was switched by the items left alone", !switched.Contains("NotRebuildable"));

            // Timelost Rum on game 1.5.1: a refit IL hook, then one that fails as it applies, before the item's later hooks.
            switched.Clear();
            var rumLike = new RumLike();
            int liveBefore = LiveHooks.Count;
            bool ranRum = false;
            var rumThrew = Catch(() => ranRum = ItemRebuild.TryRun(rumLike, "Install"));
            Check("rebuild: an Install with an IL hook that fails as it applies still runs to the end", ranRum && rumThrew == null);
            Check("rebuild: a refit IL hook isn't subscribed; its replacement switches on for the item instead",
                ILHooks.MeleeCount == 0 && switched.Contains("RumLike.Melee_IL on"));
            Check("rebuild: the IL hook that failed is skipped and logged once, by name", ItemRebuild.ILHookSkips == 1
                && CountLogged("Removed hooks: skipped RumLike.Broken_IL, whose IL hook failed to apply on this game version (the rest of the item's setup still runs): ILHook failed to apply and was disabled.") == 1);
            LiveHooks.Raise(3);
            Check("rebuild: the hooks after the failed one still go in", rumLike.Seen.SequenceEqual(new[] { 3 }) && LiveHooks.Count == liveBefore + 1 && switched.Contains("RumLike on"));
            Check("rebuild: Uninstall switches the refit's replacement off too, though the item's own Uninstall leaves that hook in",
                ItemRebuild.TryRun(rumLike, "Uninstall") && switched.Last() == "RumLike.Melee_IL off" && LiveHooks.Count == liveBefore);
            Check("rebuild: the switches run in the item's own order (Install: removed hook, refit; Uninstall: removed hook, then the refit)",
                switched.SequenceEqual(new[] { "RumLike on", "RumLike.Melee_IL on", "RumLike off", "RumLike.Melee_IL off" }));
            switched.Clear();
            Check("rebuild: installing again runs the same way, and the failed IL hook's line isn't repeated",
                ItemRebuild.TryRun(rumLike, "Install") && ItemRebuild.ILHookSkips == 2 && CountLogged("skipped RumLike.Broken_IL") == 1
                && switched.SequenceEqual(new[] { "RumLike on", "RumLike.Melee_IL on" }) && ItemRebuild.TryRun(rumLike, "Uninstall") && LiveHooks.Count == liveBefore);

            // An item whose only problem is a refit: counted like a removed hook, so its own Install (whose IL hook would fail) doesn't run.
            switched.Clear();
            var refitOnly = new RefitOnly();
            liveBefore = LiveHooks.Count;
            Check("rebuild: an item whose only problem is a refit is rebuilt: the refit's replacement switches on and the IL hook isn't subscribed",
                ItemRebuild.TryRun(refitOnly, "Install") && ILHooks.MeleeCount == 0 && switched.SequenceEqual(new[] { "RefitOnly.Melee_IL on" }));
            LiveHooks.Raise(5);
            Check("rebuild: its other hooks still go in", refitOnly.Seen.SequenceEqual(new[] { 5 }) && LiveHooks.Count == liveBefore + 1);
            Check("rebuild: its Uninstall, with nothing removed, is rebuilt with it and switches the refit off",
                ItemRebuild.TryRun(refitOnly, "Uninstall") && switched.SequenceEqual(new[] { "RefitOnly.Melee_IL on", "RefitOnly.Melee_IL off" }) && LiveHooks.Count == liveBefore);

            // Caller 1: the startup loop, through ItemSetupIsolation.
            ItemSetupIsolation.Apply(h, me, "SetupAll_PluginStart", "SetupLate", "Install");
            Module.Calls.Clear();
            switched.Clear();
            var started = new Rebuildable();
            var plain = new Untouched();
            Module.SetupAll_PluginStart(new Module[] { started, plain });
            Check("rebuild: the startup loop runs the rebuilt Install for a rebuilt item and the item's own for the rest",
                GoneHooks.Count == 0 && plain.OwnInstalls == 1 && switched.SequenceEqual(new[] { "Rebuildable on" }) && Module.Calls.Contains("Module.Install"));

            // Caller 2: the "Enabled" setting's handler, a Module lambda the transpiler sends through Dispatch.
            switched.Clear();
            started.SetupConfig();
            started.EnabledChanged(false);
            started.EnabledChanged(true);
            plain.SetupConfig();
            plain.EnabledChanged(true);
            Check("rebuild: turning an item off and on mid-game uses the rebuilt steps", switched.SequenceEqual(new[] { "Rebuildable off", "Rebuildable on" }) && GoneHooks.Count == 0);
            Check("rebuild: an item that wasn't rebuilt still runs its own Install from the setting", plain.OwnInstalls == 2);

            RebuildReal();
        }

        /// <summary>Install or Uninstall in the only shape ItemRebuild accepts; returns why not, or null.</summary>
        static string RebuildShape(Cecil.MethodDefinition m, Func<Cecil.MethodReference, bool> removed, List<string> removedKeys, List<string> liveMismatch)
        {
            var ins = m.Body.Instructions;
            if (m.Body.HasExceptionHandlers) return "exception handlers";
            for (int i = 0; i < ins.Count;)
            {
                var a = ins[i];
                Cil.Instruction At(int k) => i + k < ins.Count ? ins[i + k] : null;
                if (a.OpCode.Code == Cil.Code.Nop) { i++; continue; }
                if (a.OpCode.Code == Cil.Code.Ret && i == ins.Count - 1) return null;
                bool ldarg0 = a.OpCode.Code == Cil.Code.Ldarg_0;
                if (ldarg0 && At(1)?.OpCode.Code == Cil.Code.Call && At(1).Operand is Cecil.MethodReference bm && bm.Name == m.Name && bm.Parameters.Count == 0)
                {
                    if (bm.Resolve() == null) return "base " + bm.FullName + " not found";
                    i += 2;
                    continue;
                }
                if ((ldarg0 || a.OpCode.Code == Cil.Code.Ldnull) && At(1)?.OpCode.Code == Cil.Code.Ldftn && At(2)?.OpCode.Code == Cil.Code.Newobj
                    && At(3)?.OpCode.Code == Cil.Code.Call && At(3).Operand is Cecil.MethodReference sub && !sub.HasThis && sub.Parameters.Count == 1)
                {
                    var handler = (Cecil.MethodReference)At(1).Operand;
                    var ctor = (Cecil.MethodReference)At(2).Operand;
                    if (removed(sub)) removedKeys.Add(handler.DeclaringType.Name + "." + handler.Name);
                    else if (sub.Parameters[0].ParameterType.FullName != ctor.DeclaringType.FullName) liveMismatch.Add(sub.FullName);
                    i += 4;
                    continue;
                }
                return $"unexpected {a.OpCode} at IL_{a.Offset:x4}";
            }
            return "no final ret";
        }

        static void RebuildReal()
        {
            Real2("rebuild real: TinkersSatchel.dll and MMHOOK_RoR2.dll", Plugin("TinkersSatchel.dll"), Plugin("MMHOOK_RoR2.dll"), (t, mm) =>
            {
                bool Removed(Cecil.MethodReference sub)
                {
                    if (sub.DeclaringType.Scope?.Name?.StartsWith("MMHOOK") != true) return false;
                    var type = mm.GetType(sub.DeclaringType.FullName);
                    var param = sub.Parameters[0].ParameterType;
                    var want = param.FullName;
                    // On.* hooks take a delegate type in MMHOOK; IL.* hooks take MonoMod's ILContext.Manipulator, which stays.
                    return type == null || (param.Scope?.Name?.StartsWith("MMHOOK") == true && mm.GetType(want) == null)
                        || !type.Methods.Any(x => x.Name == sub.Name && x.IsStatic && x.Parameters.Count == 1 && x.Parameters[0].ParameterType.FullName == want);
                }
                bool IsSub(Cil.Instruction i) => i.OpCode.Code == Cil.Code.Call && i.Operand is Cecil.MethodReference r && !r.HasThis && r.Parameters.Count == 1
                    && (r.Name.StartsWith("add_") || r.Name.StartsWith("remove_"));

                var withRemoved = AllTypes(t).Where(x => x.IsClass).SelectMany(x => x.Methods)
                    .Where(x => (x.Name == "Install" || x.Name == "Uninstall") && x.HasThis && x.Parameters.Count == 0 && x.HasBody
                        && x.Body.Instructions.Any(i => IsSub(i) && Removed((Cecil.MethodReference)i.Operand)))
                    .ToList();
                var names = withRemoved.Select(x => x.DeclaringType.Name + "." + x.Name).OrderBy(x => x).ToList();
                Console.WriteLine("      setup steps with a removed hook: " + string.Join(", ", names));
                var six = new[] { "GoFaster", "GoldenGear", "Mug", "PackBox", "TimelostRum", "Wrangler" };
                Check("rebuild real: exactly the six items' Install and Uninstall use a removed hook",
                    names.SequenceEqual(six.SelectMany(n => new[] { n + ".Install", n + ".Uninstall" }).OrderBy(x => x)));
                foreach (var m in withRemoved)
                {
                    var keys = new List<string>();
                    var mismatch = new List<string>();
                    var why = RebuildShape(m, Removed, keys, mismatch);
                    var label = m.DeclaringType.Name + "." + m.Name;
                    if (why != null) Console.WriteLine($"      {label}: {why}");
                    Check($"rebuild real: {label} is only base calls and hook subscriptions, so it can be rebuilt", why == null);
                    Check($"rebuild real: {label}'s removed hook has a replacement ({string.Join(", ", keys)})", keys.Count > 0 && keys.All(k => RemovedHooks.Keys.Contains(k)));
                    Check($"rebuild real: {label}'s other hooks take the delegate they're given", mismatch.Count == 0);
                }
                foreach (var key in RemovedHooks.Keys)
                {
                    var parts = key.Split('.');
                    Check("rebuild real: TinkersSatchel has the handler " + key, t.GetType("ThinkInvisible.TinkersSatchel." + parts[0])?.Methods.Any(x => x.Name == parts[1]) == true);
                }
                // Refits: hooks that still exist but whose handler no longer fits this game version.
                foreach (var refit in RemovedHooks.Refits)
                {
                    var parts = refit.Key.Split('.');
                    var type = t.GetType("ThinkInvisible.TinkersSatchel." + parts[0]);
                    var install = Body(Method(type, "Install")).ToList();
                    bool subscribes = false;
                    for (int i = 0; i + 2 < install.Count; i++)
                        if (install[i].OpCode.Code == Cil.Code.Ldftn && ((Cecil.MethodReference)install[i].Operand).Name == parts[1] && IsSub(install[i + 2])
                            && install[i + 2].Operand is Cecil.MethodReference hook && hook.Name.StartsWith("add_") && ItemRebuild.HookName(hook) == refit.Value && !Removed(hook))
                            subscribes = true;
                    Check($"rebuild real: {parts[0]}.Install subscribes {parts[1]} to {refit.Value}, which still exists (a refit)", subscribes);
                    var uninstall = Method(type, "Uninstall");
                    Check($"rebuild real: {parts[0]}.Uninstall leaves {parts[1]} in (so the rebuilt Uninstall switches its replacement off itself)",
                        uninstall != null && !Body(uninstall).Any(i => i.OpCode.Code == Cil.Code.Ldftn && ((Cecil.MethodReference)i.Operand).Name == parts[1]));
                }
                // The melee step RemovedHooks calls in PerformDamageServer, and the list Run.FixedUpdate deals the copies from.
                var rumType = t.GetType("ThinkInvisible.TinkersSatchel.TimelostRum");
                var meleeSteps = Body(Method(rumType, "OverlapAttack_PerformDamage"))
                    .Where(i => i.OpCode.Code == Cil.Code.Ldftn && i.Operand is Cecil.MethodReference r && r.HasThis && r.DeclaringType.FullName == rumType?.FullName
                        && r.ReturnType.FullName == "RoR2.DamageInfo" && Params(r) == "RoR2.HealthComponent,RoR2.DamageInfo")
                    .Select(i => (Cecil.MethodReference)i.Operand).ToList();
                Console.WriteLine("      Timelost Rum's melee step: " + string.Join(", ", meleeSteps.Select(r => r.Name)));
                Check("rebuild real: TimelostRum.OverlapAttack_PerformDamage has one melee step, an instance (HealthComponent, DamageInfo) -> DamageInfo of TimelostRum",
                    meleeSteps.Count == 1);
                bool UsesQueue(Cecil.MethodDefinition md) => Body(md).Any(i => i.Operand is Cecil.FieldReference f && f.Name == "delayedMeleeHits");
                Check("rebuild real: the melee step queues into delayedMeleeHits, which Timelost Rum's Run.FixedUpdate hook deals",
                    meleeSteps.Count == 1 && UsesQueue(meleeSteps[0].Resolve()) && UsesQueue(Method(rumType, "Run_FixedUpdate")));
                // Each live hook in a rebuilt step is bound by reflection, which needs the handler to fit the hook's delegate.
                int sigChecked = 0;
                var sigBad = new List<string>();
                foreach (var m in withRemoved)
                {
                    var ins = m.Body.Instructions;
                    for (int i = 0; i + 2 < ins.Count; i++)
                    {
                        if (ins[i].OpCode.Code != Cil.Code.Ldftn || ins[i + 1].OpCode.Code != Cil.Code.Newobj || !IsSub(ins[i + 2])) continue;
                        var sub = (Cecil.MethodReference)ins[i + 2].Operand;
                        if (Removed(sub) || sub.DeclaringType.Scope?.Name?.StartsWith("MMHOOK") != true) continue;
                        var handler = (Cecil.MethodReference)ins[i].Operand;
                        var param = sub.Parameters[0].ParameterType;
                        sigChecked++;
                        bool fits;
                        if (param.Scope?.Name?.StartsWith("MMHOOK") == true)
                        {
                            // On.* hook: the handler must take the hook delegate's parameters.
                            var invoke = mm.GetType(param.FullName)?.Methods.FirstOrDefault(x => x.Name == "Invoke");
                            fits = invoke != null && invoke.ReturnType.FullName == handler.ReturnType.FullName
                                && invoke.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(handler.Parameters.Select(p => p.ParameterType.FullName));
                        }
                        else
                        {
                            // IL.* hook: MonoMod's ILContext.Manipulator, void (ILContext).
                            fits = param.FullName == "MonoMod.Cil.ILContext/Manipulator" && handler.ReturnType.FullName == "System.Void"
                                && handler.Parameters.Count == 1 && handler.Parameters[0].ParameterType.FullName == "MonoMod.Cil.ILContext";
                        }
                        if (!fits) sigBad.Add($"{m.DeclaringType.Name}.{m.Name}: {handler.Name}");
                    }
                }
                foreach (var bad in sigBad) Console.WriteLine("      handler doesn't fit its MMHOOK delegate: " + bad);
                Check($"rebuild real: every live On. and IL. hook in the rebuilt steps has a handler that fits its delegate ({sigChecked} checked)", sigChecked >= 12 && sigBad.Count == 0);

                var bomb = t.GetType("ThinkInvisible.TinkersSatchel.UnstableBomb");
                Check("rebuild real: Unstable Bomb subscribes its zone handler to MapZone.TryZoneStart (switched by the hook guard, not rebuilt)",
                    Body(Method(bomb, "Install")).Any(i => IsSub(i) && ((Cecil.MethodReference)i.Operand).FullName.Contains("On.RoR2.MapZone::add_TryZoneStart")));
                var setupConfigLambdas = t.GetType(ItemRebuild.ModuleType)?.Methods.Where(x => x.Name.StartsWith("<SetupConfig>")).ToList() ?? new List<Cecil.MethodDefinition>();
                Check("rebuild real: Module's SetupConfig lambdas call Install and Uninstall (the Enabled setting)",
                    setupConfigLambdas.SelectMany(Calls).Count(c => (c.Name == "Install" || c.Name == "Uninstall") && c.DeclaringType.FullName == ItemRebuild.ModuleType && c.Parameters.Count == 0) >= 2);
            });
        }

        // ---------- removed: RemovedHooks on stand-ins ----------

        static Dictionary<Type, object> ComponentsOf(object o) =>
            o is CharacterBody b ? b.Components : o is FakeCollider c ? c.Components : throw new ArgumentException("no components on " + o);

        static int PatchCount(MethodBase m, Func<Patches, int> pick)
        {
            var info = Harmony.GetPatchInfo(m);
            return info == null ? 0 : pick(info);
        }

        static void Removed()
        {
            var me = typeof(Program).Assembly;
            RemovedHooks.FindGame = () => me;
            RemovedHooks.ComponentOf = (o, t) => ComponentsOf(o).TryGetValue(t, out var c) ? c : null;
            RemovedHooks.AddComponentTo = (o, t) => ComponentsOf(o)[t] = Activator.CreateInstance(t);
            var h = new Harmony("patchtest.removed");
            var set = RemovedHooks.Create(h, me);
            Check("removed: one switch per removed hook", set.Keys.OrderBy(k => k).SequenceEqual(RemovedHooks.Keys.OrderBy(k => k)));

            // Golden Gear
            var giveMoney = typeof(CharacterMaster).GetMethod("GiveMoney", new[] { typeof(uint), typeof(bool) });
            var gg = new GoldenGear { Count = 1 };
            var master = new CharacterMaster { Body = new CharacterBody() };
            master.GiveMoney(5);
            Check("removed: nothing is patched before an item installs", PatchCount(giveMoney, i => i.Postfixes.Count) == 0 && master.Body.Components.Count == 0);
            set[RemovedHooks.GoldenGearKey](gg, true);
            Check("removed: Golden Gear's switch patches GiveMoney(uint, bool) and logs it",
                Logged("Removed hooks: Golden Gear counts gold from CharacterMaster.GiveMoney(uint, bool)") && RemovedHooks.Active(RemovedHooks.GoldenGearKey) == gg);
            master.GiveMoney(5);
            master.GiveMoney(7, true);
            var comp = master.Body.Components.TryGetValue(typeof(GoldenGearComponent), out var cc) ? (GoldenGearComponent)cc : null;
            Check("removed: Golden Gear counts each gain once, through either overload, adding its component like the original", comp?.cachedMoney == 12 && master.money == 17);
            gg.Count = 0;
            master.GiveMoney(3);
            Check("removed: a player without Golden Gear isn't counted", comp?.cachedMoney == 12);
            gg.Count = 1;
            var noBody = new CharacterMaster();
            Check("removed: a master with no body is skipped", NoThrow(() => noBody.GiveMoney(4)) && noBody.money == 4);
            set[RemovedHooks.GoldenGearKey](new GoldenGear(), false);
            Check("removed: switching off another item instance leaves it on", RemovedHooks.Active(RemovedHooks.GoldenGearKey) == gg);
            set[RemovedHooks.GoldenGearKey](gg, false);
            master.GiveMoney(5);
            Check("removed: switched off, the patch does nothing", comp?.cachedMoney == 12 && RemovedHooks.Active(RemovedHooks.GoldenGearKey) == null);
            set[RemovedHooks.GoldenGearKey](gg, true);
            Check("removed: switching back on doesn't patch or log twice", PatchCount(giveMoney, i => i.Postfixes.Count) == 1 && CountLogged("Golden Gear counts gold") == 1);

            // Wrangler. WranglerRechargeBoost on (default): dt times 1 + base + stack x (n - 1). Off: TinkersSatchel's own base + stack x (n - 1).
            var w = new Wrangler();
            var skillBody = new CharacterBody();
            var skill = new GenericSkill { characterBody = skillBody };
            set[RemovedHooks.WranglerKey](w, true);
            skill.RunRecharge(1f);
            Check("removed: Wrangler leaves a skill whose body has no receiver alone", skill.LastDt == 1f);
            var receiver = new WranglerReceiverComponent { cachedWranglerCount = 1 };
            skillBody.Components[typeof(WranglerReceiverComponent)] = receiver;
            skill.RunRecharge(1f);
            Check("removed: Wrangler at one stack speeds recharge 1.4 times by default, like its attack speed bonus", Math.Abs(skill.LastDt - 1.4f) < 1e-5);
            receiver.cachedWranglerCount = 3;
            skill.RunRecharge(1f, false);
            Check("removed: each extra stack adds 0.4 (three stacks: x2.2), through either overload", Math.Abs(skill.LastDt - 2.2f) < 1e-5);
            RemovedHooks.WranglerBoost = false;
            receiver.cachedWranglerCount = 1;
            skill.RunRecharge(1f);
            var ownOne = skill.LastDt;
            receiver.cachedWranglerCount = 3;
            skill.RunRecharge(1f);
            Check("removed: WranglerRechargeBoost off keeps TinkersSatchel's own math (x0.4 at one stack, x1.2 at three)", Math.Abs(ownOne - 0.4f) < 1e-5 && Math.Abs(skill.LastDt - 1.2f) < 1e-5);
            RemovedHooks.WranglerBoost = true;
            receiver.cachedWranglerCount = 0;
            skill.RunRecharge(1f);
            Check("removed: a receiver with no Wrangler count changes nothing", skill.LastDt == 1f);
            var bodiless = new GenericSkill();
            Check("removed: a skill with no body is skipped", NoThrow(() => bodiless.RunRecharge(2f)) && bodiless.LastDt == 2f);
            set[RemovedHooks.WranglerKey](w, false);
            receiver.cachedWranglerCount = 1;
            skill.RunRecharge(1f);
            Check("removed: Wrangler switched off changes nothing", skill.LastDt == 1f);

            // Mug and Timelost Rum on Rex's flower
            var mug = new Mug();
            var rum = new TimelostRum();
            var fire = typeof(AimThrowableBase).GetMethod("FireProjectile", Any);
            set[RemovedHooks.MugKey](mug, true);
            set[RemovedHooks.RumKey](rum, true);
            Check("removed: Mug and Timelost Rum share one patch on AimThrowableBase.FireProjectile",
                Logged("Removed hooks: Mug handles Rex's flower") && Logged("Removed hooks: Timelost Rum handles Rex's flower")
                && PatchCount(fire, i => i.Prefixes.Count) == 1 && PatchCount(fire, i => i.Finalizers.Count) == 1);
            var flower = new AimFlower();
            flower.SetBody(new CharacterBody());
            flower.SetDamage(12f);
            var during = new List<string>();
            AimThrowableBase.During = s => during.Add($"mug={mug.ignoreStack} rum={rum.ignoreStack}");
            flower.Fire();
            Check("removed: during the flower shot both items ignore the projectiles it fires", during.SequenceEqual(new[] { "mug=1 rum=1" }));
            Check("removed: Mug fires its own projectiles once after the flower, with the state's damage", mug.Fires.SequenceEqual(new[] { "damage=12 ignoreStack=1" }));
            Check("removed: both counters are back to zero after the shot", mug.ignoreStack == 0 && rum.ignoreStack == 0);
            new AimSomethingElse().Fire();
            Check("removed: other aimed throws are left alone", mug.Fires.Count == 1 && during.Last() == "mug=0 rum=0");
            AimThrowableBase.ThrowNext = true;
            var thrown = Catch(() => flower.Fire());
            Check("removed: when the shot throws, the error still reaches the game and both counters are restored",
                thrown is InvalidOperationException && mug.ignoreStack == 0 && rum.ignoreStack == 0 && mug.Fires.Count == 1);
            set[RemovedHooks.MugKey](mug, false);
            flower.Fire();
            Check("removed: with Mug off only Timelost Rum's counter moves", during.Last() == "mug=0 rum=1" && mug.Fires.Count == 1 && rum.ignoreStack == 0);
            set[RemovedHooks.RumKey](rum, false);
            flower.Fire();
            Check("removed: with both off the shot is untouched", during.Last() == "mug=0 rum=0");
            AimThrowableBase.During = null;

            // Unstable Bomb
            var zoneStart = typeof(MapZone).GetMethod("TryZoneStart");
            var bombItem = new UnstableBomb();
            var zone = new MapZone { zoneType = MapZone.ZoneType.OutOfBounds };
            var kick = new MapZone { zoneType = MapZone.ZoneType.KickOutPlayers };
            var bomb = new FakeCollider();
            bomb.Components[typeof(ProjectileExplodeOnDeath)] = new ProjectileExplodeOnDeath();
            var player = new FakeCollider();
            Check("removed: before Unstable Bomb installs the zone takes the bomb", zone.TryZoneStart(bomb) && zone.Starts == 1);
            set[RemovedHooks.UnstableBombKey](bombItem, true);
            Check("removed: Unstable Bomb's switch patches TryZoneStart and logs it", Logged("Removed hooks: Unstable Bomb's out-of-bounds check runs on MapZone.TryZoneStart"));
            Check("removed: an out-of-bounds zone skips a bomb and reports that nothing happened", !zone.TryZoneStart(bomb) && zone.Starts == 1);
            Check("removed: anything else still goes through the out-of-bounds zone", zone.TryZoneStart(player) && zone.Starts == 2);
            Check("removed: other zone types still take the bomb", kick.TryZoneStart(bomb) && kick.Starts == 1);
            Check("removed: a missing collider goes through", zone.TryZoneStart(null) && zone.Starts == 3);
            set[RemovedHooks.UnstableBombKey](bombItem, false);
            Check("removed: switched off, the zone takes the bomb again", zone.TryZoneStart(bomb) && zone.Starts == 4);

            // A replacement whose game type isn't there (the HUD types have no stand-ins here).
            int warnings = CountLogged("isn't the expected shape");
            set[RemovedHooks.PackBoxKey](new object(), true);
            set[RemovedHooks.PackBoxKey](new object(), true);
            Check("removed: a replacement that can't find its game type warns once and stays off",
                CountLogged("Removed hooks: the replacement for PackBox.EquipmentIcon_Update isn't the expected shape") == 1 && warnings == 0
                && RemovedHooks.Active(RemovedHooks.PackBoxKey) == null);
            Check("removed: no replacement threw", RemovedHooks.Errors == 0 && !Logged("threw and was skipped"));

            // The hook guard switches Unstable Bomb with its skipped hook, through Preloader's wiring.
            var plan = new Plan { SkipOutdatedHooks = true, ItemSetupIsolation = true, HandlerLookup = true, RemovedHookReplacements = true };
            Preloader.Apply(new Harmony("patchtest.removed.preloader"), me, plan);
            var oldShape = new HookZoneOld(bombItem.MapZone_TryZoneStart);
            Check("removed: the guard skips Unstable Bomb's old-shape hook", NoThrow(() => HookEndpointManager.Add(zoneStart, oldShape))
                && Logged("Skipped a hook that doesn't match this game version: UnstableBomb.MapZone_TryZoneStart -> RoR2.MapZone.TryZoneStart"));
            Check("removed: and that turns the replacement on for the same item", RemovedHooks.Active(RemovedHooks.UnstableBombKey) == bombItem && !zone.TryZoneStart(bomb));
            Check("removed: removing the skipped hook turns it off again", NoThrow(() => HookEndpointManager.Remove(zoneStart, oldShape))
                && RemovedHooks.Active(RemovedHooks.UnstableBombKey) == null && zone.TryZoneStart(bomb));

            // A replacement that keeps throwing is switched off after SwitchOffAfter errors, and the game's own code still runs.
            var componentOf = RemovedHooks.ComponentOf;
            RemovedHooks.ComponentOf = (o, ty) => throw new InvalidOperationException("stand-in failure");
            set[RemovedHooks.WranglerKey](w, true);
            bool ranEachTime = true;
            for (int i = 0; i < RemovedHooks.SwitchOffAfter + 2; i++) { skill.RunRecharge(1f); ranEachTime &= skill.LastDt == 1f; }
            Check($"removed: a replacement that throws {RemovedHooks.SwitchOffAfter} times is switched off (first error and the switch-off logged once each)",
                ranEachTime && RemovedHooks.Errors == RemovedHooks.SwitchOffAfter && RemovedHooks.Active(RemovedHooks.WranglerKey) == null
                && CountLogged("the replacement for Wrangler.GenericSkill_RunRecharge threw and was skipped") == 1
                && CountLogged($"the replacement for Wrangler.GenericSkill_RunRecharge threw {RemovedHooks.SwitchOffAfter} times, so it is switched off until the game restarts") == 1);
            RemovedHooks.ComponentOf = componentOf;
            set[RemovedHooks.WranglerKey](w, true);
            Check("removed: once switched off, the item installing again doesn't turn it back on", RemovedHooks.Active(RemovedHooks.WranglerKey) == null);

            // Timelost Rum's melee copies: a refit on game 1.5.1's OverlapAttack (PerformDamage hands the hits to PerformDamageServer).
            ItemRebuild.ModPath = () => me.Location;   // the melee step is read from the stand-in TimelostRum with Cecil
            var server = typeof(OverlapAttack).GetMethod("PerformDamageServer", Any);
            var early = new HealthComponent();
            OverlapAttack.Hit(10f, early);
            Check("removed: before Timelost Rum installs, melee hits land as usual and PerformDamageServer isn't patched",
                early.Taken.Count == 1 && rum.Queued.Count == 0 && PatchCount(server, i => i.Transpilers.Count) == 0);
            set[RemovedHooks.RumMeleeKey](rum, true);
            Check("removed: Timelost Rum's melee switch patches PerformDamageServer and logs it",
                Logged("Removed hooks: Timelost Rum queues its melee copies in OverlapAttack.PerformDamageServer") && PatchCount(server, i => i.Transpilers.Count) == 1
                && RemovedHooks.Active(RemovedHooks.RumMeleeKey) == rum);
            // OverlapHitGuard (the author's zone-damage guard) transpiles PerformDamageServer after this, at the first run start, and
            // refuses unless TakeDamage's two argument loads follow a finished void call. Rum's step must leave that shape.
            Check("removed: the stand-in PerformDamageServer has the game's shape before TakeDamage (a void call, then two ldlocs)",
                GuardShape(PatchProcessor.GetOriginalInstructions(server)) == null);
            var later = new Harmony("patchtest.later");
            laterSaw = null;
            later.Patch(server, transpiler: new HarmonyMethod(typeof(Program).GetMethod(nameof(LaterTranspiler), BindingFlags.NonPublic | BindingFlags.Static)));
            later.Unpatch(server, HarmonyPatchType.Transpiler, later.Id);
            var sawCalls = laterSaw?.Where(i => i.operand is MethodInfo).Select(i => ((MethodInfo)i.operand).Name).ToList();
            Console.WriteLine("      a later transpiler sees: " + (laterSaw == null ? "nothing" : string.Join(", ", laterSaw.Select(i => i.opcode.Name))));
            Check("removed: a later transpiler (OverlapHitGuard's) still sees a finished void call, then two ldlocs, then TakeDamage; the void call is Rum's step",
                laterSaw != null && GuardShape(laterSaw) == null && sawCalls.IndexOf("RumMeleeHit") == sawCalls.IndexOf("TakeDamage") - 1
                && sawCalls.IndexOf("ModifyDamageInfo") == sawCalls.IndexOf("RumMeleeHit") - 1);
            Check("removed: with that patch gone again, Rum's patch is the only one left and no line said it stopped fitting",
                PatchCount(server, i => i.Transpilers.Count) == 1 && !Logged("melee step no longer fits"));
            var a = new HealthComponent();
            var b = new HealthComponent();
            int onHits = OverlapAttack.OnHits;
            OverlapAttack.Hit(10f, a, b);
            Check("removed: TinkersSatchel's own melee step runs once per hit, right before that hit's TakeDamage, with the same DamageInfo",
                rum.Queued.Count == 2 && rum.Queued[0].victim == a && rum.Queued[1].victim == b && rum.Queued.All(q => q.takenBefore == 0)
                && a.Taken.Count == 1 && b.Taken.Count == 1 && rum.Queued[0].damageInfo == a.Taken[0] && rum.Queued[1].damageInfo == b.Taken[0] && a.Taken[0].damage == 10f);
            Check("removed: the rest of each hit runs as before", OverlapAttack.OnHits == onHits + 2);
            rum.ignoreStack = 1;
            OverlapAttack.Hit(10f, a);
            Check("removed: the item's own checks still decide (ignoreStack up: no copy queued), and the hit lands", rum.Queued.Count == 2 && a.Taken.Count == 2);
            rum.ignoreStack = 0;
            set[RemovedHooks.RumMeleeKey](new TimelostRum(), false);
            OverlapAttack.Hit(10f, a);
            Check("removed: switching off another Timelost Rum leaves it on", rum.Queued.Count == 3 && RemovedHooks.Active(RemovedHooks.RumMeleeKey) == rum);
            TimelostRum.ThrowNext = true;
            int errorsBefore = RemovedHooks.Errors;
            OverlapAttack.Hit(10f, b);
            Check("removed: when the melee step throws, the hit still lands and the error is logged once",
                b.Taken.Count == 2 && rum.Queued.Count == 3 && RemovedHooks.Errors == errorsBefore + 1
                && CountLogged("the replacement for TimelostRum.OverlapAttack_PerformDamage threw and was skipped") == 1);
            OverlapAttack.Hit(10f, b);
            Check("removed: the next hit gets its copy again", rum.Queued.Count == 4 && b.Taken.Count == 3);
            set[RemovedHooks.RumMeleeKey](rum, false);
            OverlapAttack.Hit(10f, a);
            Check("removed: switched off, melee hits land with no copy", rum.Queued.Count == 4 && a.Taken.Count == 4 && RemovedHooks.Active(RemovedHooks.RumMeleeKey) == null);
            set[RemovedHooks.RumMeleeKey](rum, true);
            Check("removed: switching back on doesn't patch or log twice",
                PatchCount(server, i => i.Transpilers.Count) == 1 && CountLogged("Timelost Rum queues its melee copies") == 1 && RemovedHooks.Active(RemovedHooks.RumMeleeKey) == rum);

            RemovedReal();
        }

        // ---------- meleefit: Timelost Rum's melee step on a PerformDamageServer it doesn't fit ----------

        static void MeleeFit()
        {
            var me = typeof(Program).Assembly;
            RemovedHooks.FindGame = () => me;
            ItemRebuild.ModPath = () => me.Location;
            RemovedHooks.OverlapType = typeof(OverlapTwoHits).FullName;
            var set = RemovedHooks.Create(new Harmony("patchtest.meleefit"), me);
            var two = typeof(OverlapTwoHits).GetMethod("PerformDamageServer", Any);
            var rum = new TimelostRum();
            set[RemovedHooks.RumMeleeKey](rum, true);
            Check("meleefit: two TakeDamage calls don't fit: one plain line says melee hits don't get Rum copies",
                CountLogged("Removed hooks: Timelost Rum's melee step doesn't fit this game version, so melee hits don't get Rum copies (PerformDamageServer has 2 HealthComponent.TakeDamage calls, expected 1)") == 1
                && !Logged("isn't the expected shape"));
            Check("meleefit: the method is left with no patch on it, and the replacement stays off",
                PatchCount(two, i => i.Transpilers.Count) == 0 && RemovedHooks.Active(RemovedHooks.RumMeleeKey) == null);
            var hc = new HealthComponent();
            OverlapTwoHits.Hit(hc);
            Check("meleefit: its hits land as before, with no copy", hc.Taken.Count == 2 && rum.Queued.Count == 0);
            set[RemovedHooks.RumMeleeKey](rum, true);
            Check("meleefit: the item installing again doesn't retry or log twice",
                CountLogged("melee hits don't get Rum copies") == 1 && RemovedHooks.Active(RemovedHooks.RumMeleeKey) == null);
            set[RemovedHooks.RumKey](rum, true);
            Check("meleefit: only that hook is skipped: Timelost Rum's flower replacement still switches on", RemovedHooks.Active(RemovedHooks.RumKey) == rum);

            // The shape check on its own: one TakeDamage call whose two arguments are local variables.
            List<CodeInstruction> Server(Type t) => PatchProcessor.GetOriginalInstructions(t.GetMethod("PerformDamageServer", Any));
            Check("meleefit: game 1.5.1's shape fits: one TakeDamage call taking two locals",
                RemovedHooks.MeleeMisfit(Server(typeof(OverlapAttack)), out int take) == null && take > 2);
            Check("meleefit: a TakeDamage call that doesn't take two locals doesn't fit",
                RemovedHooks.MeleeMisfit(Server(typeof(OverlapArgs)), out _) == "PerformDamageServer's TakeDamage call doesn't take two local variables");

            // Whether the refit is needed is read from the game's own PerformDamage.
            string refitHook = RemovedHooks.Refits[RemovedHooks.RumMeleeKey];
            RemovedHooks.OverlapType = typeof(OverlapAttack).FullName;
            Check("meleefit: on game 1.5.1's shape (PerformDamage hands its hits on), Timelost Rum's melee hook is a refit",
                RemovedHooks.RefitNeeded(RemovedHooks.RumMeleeKey) && ItemRebuild.IsRefit(RemovedHooks.RumMeleeKey, refitHook));
            RemovedHooks.OverlapType = typeof(OverlapOld).FullName;
            Check("meleefit: where PerformDamage still calls TakeDamage, it isn't: TinkersSatchel's own IL hook runs",
                !RemovedHooks.RefitNeeded(RemovedHooks.RumMeleeKey) && !ItemRebuild.IsRefit(RemovedHooks.RumMeleeKey, refitHook));
            RemovedHooks.OverlapType = "RoR2.NoSuchOverlapAttack";
            Check("meleefit: when it can't tell, it counts as a refit (the replacement then checks its own fit as it switches on)",
                RemovedHooks.RefitNeeded(RemovedHooks.RumMeleeKey));
        }

        static List<CodeInstruction> laterSaw;

        /// <summary>A transpiler added after Timelost Rum's, as OverlapHitGuard is: it records what it was given.</summary>
        static IEnumerable<CodeInstruction> LaterTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            laterSaw = instructions.ToList();
            return laterSaw;
        }

        /// <summary>The part of OverlapHitGuard's shape check (the author's zone-damage guard) that sits before TakeDamage, with its
        /// words: one TakeDamage call, two ldlocs right before it, and before those (past nops) a void call, so the guard's try
        /// block opens on an empty stack. Null when it fits.</summary>
        static string GuardShape(List<CodeInstruction> code)
        {
            string Step(CodeInstruction ci)
            {
                var name = ci.opcode.Name;
                var m = ci.operand as MethodInfo;
                if (name == "nop") return "nop";
                if (name == "ldloc" || name.StartsWith("ldloc.")) return "local";
                if ((name == "call" || name == "callvirt") && m != null) return (m.ReturnType == typeof(void) ? "void:" : "value:") + m.Name;
                return "other";
            }
            var steps = code.Select(Step).ToList();
            int take = steps.IndexOf("void:TakeDamage");
            if (take < 0 || steps.Count(s => s == "void:TakeDamage") != 1) return "the damage calls aren't the expected shape";
            if (take < 3 || steps[take - 1] != "local" || steps[take - 2] != "local") return "the TakeDamage arguments aren't the expected shape";
            int before = take - 3;
            while (before >= 0 && steps[before] == "nop") before--;
            if (before < 0 || !steps[before].StartsWith("void:")) return "the code before TakeDamage isn't the expected shape";
            return null;
        }

        /// <summary>A field's or property's type in <paramref name="m"/>, looking through base types in the same DLL.</summary>
        static string MemberType(Cecil.ModuleDefinition m, string type, string name)
        {
            for (var t = m.GetType(type); t != null; t = t.BaseType?.Scope == m ? t.BaseType.Resolve() : null)
            {
                var f = t.Fields.FirstOrDefault(x => x.Name == name);
                if (f != null) return f.FieldType.FullName;
                var p = t.Properties.FirstOrDefault(x => x.Name == name);
                if (p != null) return p.PropertyType.FullName;
            }
            return null;
        }

        static Cecil.MethodDefinition MethodIn(Cecil.ModuleDefinition m, string type, string name, string args)
        {
            for (var t = m.GetType(type); t != null; t = t.BaseType?.Scope == m ? t.BaseType.Resolve() : null)
            {
                var md = t.Methods.FirstOrDefault(x => x.Name == name && (args == null || Params(x) == args));
                if (md != null) return md;
            }
            return null;
        }

        static object EnumValue(Cecil.ModuleDefinition m, string type, string name) => m.GetType(type)?.Fields.FirstOrDefault(f => f.Name == name && f.HasConstant)?.Constant;

        static void RemovedReal()
        {
            Real("removed real: RoR2.dll", GameDll("RoR2.dll"), g =>
            {
                void Has(string type, string name, string memberType) =>
                    Check($"removed real: {type}.{name} is a {memberType}", MemberType(g, type, name) == memberType);
                void HasMethod(string type, string name, string args) =>
                    Check($"removed real: {type}.{name}({args}) exists", MethodIn(g, type, name, args) != null);

                HasMethod("RoR2.CharacterMaster", "GiveMoney", "System.UInt32,System.Boolean");
                HasMethod("RoR2.CharacterMaster", "GetBody", "");
                Has("RoR2.CharacterMaster", "hasBody", "System.Boolean");
                HasMethod("RoR2.GenericSkill", "RunRecharge", "System.Single,System.Boolean");
                Has("RoR2.GenericSkill", "characterBody", "RoR2.CharacterBody");
                HasMethod("RoR2.UI.EquipmentIcon", "LateUpdate", "");
                Has("RoR2.UI.EquipmentIcon", "iconImage", "UnityEngine.UI.RawImage");
                Has("RoR2.UI.EquipmentIcon", "currentDisplayData", "RoR2.UI.EquipmentIcon/DisplayData");
                Has("RoR2.UI.EquipmentIcon/DisplayData", "equipmentDef", "RoR2.EquipmentDef");
                Has("RoR2.UI.EquipmentIcon", "targetEquipmentSlot", "RoR2.EquipmentSlot");
                Has("RoR2.EquipmentSlot", "characterBody", "RoR2.CharacterBody");
                Has("RoR2.EquipmentDef", "pickupIconSprite", "UnityEngine.Sprite");
                HasMethod("RoR2.UI.SkillIcon", "LateUpdate", "");
                Has("RoR2.UI.SkillIcon", "targetSkillSlot", "RoR2.SkillSlot");
                Has("RoR2.UI.SkillIcon", "playerCharacterMasterController", "RoR2.PlayerCharacterMasterController");
                Has("RoR2.PlayerCharacterMasterController", "body", "RoR2.CharacterBody");
                var utility = EnumValue(g, "RoR2.SkillSlot", "Utility");
                Console.WriteLine($"      SkillSlot.Utility = {utility} ({utility?.GetType().Name})");
                Check("removed real: SkillSlot.Utility is 2", utility != null && Convert.ToInt32(utility) == 2);
                var fire = MethodIn(g, "EntityStates.AimThrowableBase", "FireProjectile", "");
                Check("removed real: EntityStates.AimThrowableBase.FireProjectile() exists and is virtual", fire?.IsVirtual == true);
                var flower = g.GetType("EntityStates.Treebot.Weapon.AimFlower");
                bool fromThrowable = false;
                for (var t = flower; t != null && !fromThrowable; t = t.BaseType?.Scope == g ? t.BaseType.Resolve() : null) fromThrowable = t.FullName == "EntityStates.AimThrowableBase";
                Check("removed real: AimFlower comes from AimThrowableBase and has no FireProjectile of its own", fromThrowable && flower.Methods.All(x => x.Name != "FireProjectile"));
                Has("EntityStates.EntityState", "characterBody", "RoR2.CharacterBody");
                Has("EntityStates.BaseState", "damageStat", "System.Single");
                Check("removed real: RoR2.ProcChainMask is a struct", g.GetType("RoR2.ProcChainMask")?.IsValueType == true);
                var zone = g.GetType("RoR2.MapZone")?.Methods.Where(x => x.Name == "TryZoneStart").ToList() ?? new List<Cecil.MethodDefinition>();
                Check("removed real: MapZone has one TryZoneStart, (Collider) -> bool", zone.Count == 1 && zone[0].Parameters.Count == 1
                    && zone[0].Parameters[0].ParameterType.FullName == "UnityEngine.Collider" && zone[0].ReturnType.FullName == "System.Boolean");
                Has("RoR2.MapZone", "zoneType", "RoR2.MapZone/ZoneType");
                var outOfBounds = EnumValue(g, "RoR2.MapZone/ZoneType", "OutOfBounds");
                Check("removed real: ZoneType.OutOfBounds is 0", outOfBounds != null && Convert.ToInt32(outOfBounds) == 0);

                bool IsTakeDamage(Cil.Instruction i) => (i.OpCode.Code == Cil.Code.Callvirt || i.OpCode.Code == Cil.Code.Call) && i.Operand is Cecil.MethodReference r
                    && r.Name == "TakeDamage" && r.DeclaringType.FullName == "RoR2.HealthComponent" && Params(r) == "RoR2.DamageInfo" && r.ReturnType.FullName == "System.Void";
                var overlap = g.GetType("RoR2.OverlapAttack");
                var server = overlap?.Methods.Where(x => x.Name == "PerformDamageServer").ToList() ?? new List<Cecil.MethodDefinition>();
                Check("removed real: OverlapAttack has one PerformDamageServer", server.Count == 1);
                Check("removed real: PerformDamageServer calls HealthComponent.TakeDamage(DamageInfo) once, where Timelost Rum's melee step goes",
                    server.Count == 1 && Body(server[0]).Count(IsTakeDamage) == 1);
                // The step copies TakeDamage's two argument loads; OverlapHitGuard needs those right after a finished void call.
                var serverIl = server.Count == 1 ? Body(server[0]).Where(i => i.OpCode.Code != Cil.Code.Nop).ToList() : new List<Cil.Instruction>();
                int takeAt = serverIl.FindIndex(IsTakeDamage);
                bool IsLdloc(Cil.Instruction i) => i.OpCode.Name == "ldloc" || i.OpCode.Name.StartsWith("ldloc.");
                Check("removed real: TakeDamage's two arguments are local variables, loaded right after a void call (the shape the melee step and OverlapHitGuard both need)",
                    takeAt >= 3 && IsLdloc(serverIl[takeAt - 1]) && IsLdloc(serverIl[takeAt - 2])
                    && serverIl[takeAt - 3].Operand is Cecil.MethodReference prev && prev.ReturnType.FullName == "System.Void"
                    && (serverIl[takeAt - 3].OpCode.Code == Cil.Code.Call || serverIl[takeAt - 3].OpCode.Code == Cil.Code.Callvirt));
                var perform = overlap?.Methods.Where(x => x.Name == "PerformDamage").ToList() ?? new List<Cecil.MethodDefinition>();
                Check("removed real: OverlapAttack.PerformDamage no longer calls TakeDamage (so TinkersSatchel's IL hook fails) and hands its hits to PerformDamageServer",
                    perform.Count == 1 && !Body(perform[0]).Any(IsTakeDamage) && Calls(perform[0]).Any(c => c.Name == "PerformDamageServer"));
                var callers = AllTypes(g).SelectMany(x => x.Methods).Where(m => Calls(m).Any(c => c.Name == "PerformDamageServer" && c.DeclaringType.FullName == "RoR2.OverlapAttack"))
                    .Select(m => m.DeclaringType.Name + "." + m.Name).OrderBy(x => x).ToList();
                Console.WriteLine("      PerformDamageServer callers: " + string.Join(", ", callers));
                Check("removed real: the host's melee hits (ProcessHits, PerformDamage) and the hits a client reports (HandleOverlapAttackHits) all go through PerformDamageServer",
                    callers.Contains("OverlapAttack.ProcessHits") && callers.Contains("OverlapAttack.PerformDamage") && callers.Contains("OverlapAttack.HandleOverlapAttackHits"));
            });
            Real("removed real: TinkersSatchel.dll", Plugin("TinkersSatchel.dll"), t =>
            {
                const string ns = "ThinkInvisible.TinkersSatchel.";
                void Has(string type, string name, string memberType) =>
                    Check($"removed real: {type}.{name} is a {memberType ?? "member"}", memberType == null ? MemberType(t, ns + type, name) != null : MemberType(t, ns + type, name) == memberType);
                void HasMethod(string type, string name, string args) =>
                    Check($"removed real: {type}.{name}({args}) exists", MethodIn(t, ns + type, name, args) != null);

                HasMethod("GoldenGear", "GetCountEffective", "RoR2.CharacterMaster");
                Has("GoldenGearComponent", "cachedMoney", "System.UInt32");
                Has("WranglerReceiverComponent", "cachedWranglerCount", "System.Int32");
                Has("Wrangler", "baseExtraSpeed", "System.Single");
                Has("Wrangler", "stackExtraSpeed", "System.Single");
                Has("PackBox", "equipmentDef", "RoR2.EquipmentDef");
                Has("PackBox", "secondaryIconResource", "UnityEngine.Sprite");
                Has("PackBoxTracker", "packedObject", null);
                HasMethod("GoFaster", "GetCountEffective", "RoR2.CharacterBody");
                Has("GoFaster", "skillIconOverlay", "UnityEngine.Sprite");
                Has("Mug", "ignoreStack", "System.Int32");
                HasMethod("Mug", "FireCustomProjectiles", "RoR2.CharacterBody,System.Single,RoR2.ProcChainMask");
                Has("TimelostRum", "ignoreStack", "System.Int32");
                Check("removed real: ProjectileExplodeOnDeath is a TinkersSatchel class", t.GetType(ns + "ProjectileExplodeOnDeath") != null);
            });
            Real("removed real: UnityEngine.UI.dll", GameDll("UnityEngine.UI.dll"), ui =>
            {
                Check("removed real: RawImage.texture is a Texture", MemberType(ui, "UnityEngine.UI.RawImage", "texture") == "UnityEngine.Texture");
                foreach (var (name, type) in new[] { ("sprite", "UnityEngine.Sprite"), ("maskable", "System.Boolean"), ("raycastTarget", "System.Boolean"), ("color", "UnityEngine.Color") })
                    Check($"removed real: Image.{name} is a {type}", MemberType(ui, "UnityEngine.UI.Image", name) == type);
            });
            Real("removed real: UnityEngine.UIModule.dll", GameDll("UnityEngine.UIModule.dll"), m =>
                Check("removed real: UnityEngine.Canvas is in UnityEngine.UIModule", m.GetType("UnityEngine.Canvas") != null));
        }
    }
}
