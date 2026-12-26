// Mode "gaps": the three changes that finish parts TinkersSatchel's author left undone (Go-Faster Stripes on REX,
// Defibrillator's heal sources, Lemurian's Claw's purchase event). Each is driven on the stand-ins in GapStandIns.cs, then
// tied to the real TinkersSatchel.dll and RoR2.dll with Cecil.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using EntityStates.Drone.Command;
using EntityStates.Treebot.Weapon;
using HarmonyLib;
using RoR2;
using RoR2.Orbs;
using ThinkInvisible.TinkersSatchel;
using TinkersSatchelUnofficialPatch;
using Cecil = Mono.Cecil;
using Cil = Mono.Cecil.Cil;

namespace PatchTest
{
    public static partial class Program
    {
        static void Gaps()
        {
            var me = typeof(Program).Assembly;
            var h = new Harmony("patchtest.gaps");

            // ---------- before anything is patched: the three problems ----------
            var g = new GoFaster { Stacks = 1 };
            // The game's CalculateInitialYSpeedForHeight: speed = sqrt(2 x gravity x height). Gravity cancels out in a ratio.
            double Speed(float height) => Math.Sqrt(2 * 30 * height);
            var unpatched = new FireSonicBoom();
            g.Enter(unpatched);
            Check("gofaster: unpatched, one stack doubles the air distance (8 -> 16), so REX's launch speed is only 1.41 times (the problem)",
                unpatched.airKnockbackDistance == 16f && Math.Abs(Speed(16f) / Speed(8f) - Math.Sqrt(2)) < 1e-6);

            var defib = new Defib();
            Defib.instance = defib;
            var stack = defib.healingSourceStack;
            CharacterBody victim = new CharacterBody(), drone = new CharacterBody(), minion = new CharacterBody(), bar = new CharacterBody(),
                buyer = new CharacterBody(), ally = new CharacterBody();
            var nova = new CommandHealNovaPulse();
            nova.SetBody(drone);
            var minionHeal = new MinionHealOwnerOnDamageDealt(minion);
            var nameless = new NamelessHealthBarController(bar);
            var machine = new VendingMachineBehavior();
            machine.Nearby.Add(ally);
            DefibHealSources.BodyOf = a => ((Interactor)a).Body;
            List<CharacterBody> Sources() => HealSpy.Heals.Select(x => x.source).ToList();
            stack.Push(victim);   // inside a hit on victim, Defib's own TakeDamage hook has the victim on top
            nova.FixedUpdate();
            minionHeal.HealMasterServer(0.01f);
            nameless.Death();
            stack.Pop();
            machine.Vend(new Interactor { Body = buyer });
            OrbManager.ArriveAll();
            Check("defib: unpatched, the nova, minion and Nameless heals roll with the body that was hit, and both sodas with no body (the problem)",
                Sources().SequenceEqual(new[] { victim, victim, victim, null, null }));
            HealSpy.Heals.Clear();

            var heard = new List<(object context, object results)>();
            Action<CostTypeDef.PayCostContext, CostTypeDef.PayCostResults> listen = (c, r) => { heard.Add((c, r)); PurchaseLog.Calls.Add("global"); };
            PurchaseInteraction.onPurchaseGlobalServer += listen;
            var chest = new PurchaseInteraction();
            var paw = new MonkeysPaw();
            var slot = new EquipmentSlot { Activator = new Interactor(), Target = chest };
            chest.OnInteractionBegin(slot.Activator);
            Check("claw: a normal purchase runs the chest's two events, then the global one (the game's order)",
                PurchaseLog.Calls.SequenceEqual(new[] { "purchase", "chest", "global" }) && heard.Count == 1);
            PurchaseLog.Calls.Clear();
            heard.Clear();
            paw.PerformEquipmentAction(slot);
            Check("claw: unpatched, the Claw's purchase runs the chest's two events but not the global one (the problem)",
                PurchaseLog.Calls.SequenceEqual(new[] { "purchase", "chest", "opened" }) && heard.Count == 0);
            PurchaseLog.Calls.Clear();

            // A game without CharacterBody: Defib's change logs one line and patches nothing.
            DefibHealSources.Patch(new Harmony("patchtest.gaps.nogame"), me, typeof(object).Assembly);
            Check("defib: a game without the expected types gets one 'not applied' line and no patch",
                Logged("Defib heal sources: Defibrillator's healing-source stack or the game's CharacterBody isn't the expected shape") && DefibHealSources.Covered.Count == 0);

            // Broken drone effects: the Unity part (copying the effects) can't run here; only the lookups before it can.
            const string brokenMissing = "Broken drone effects: TinkersSatchel's broken Bulwark Drone isn't there or isn't the expected shape";
            BrokenDroneEffects.Patch(typeof(object).Assembly);
            Check("broken drones: a TinkersSatchel without the Bulwark Drone module gets one 'not applied' line", CountLogged(brokenMissing) == 1);
            BulwarkDrone.instance = null;
            BrokenDroneEffects.Patch(me);
            Check("broken drones: a Bulwark Drone module with no instance gets the same line", CountLogged(brokenMissing) == 2);
            BulwarkDrone.instance = new BulwarkDrone();
            Check("broken drones: the module's instance is found through its generic base (Module<T>.instance)",
                BrokenDroneEffects.StaticInstance(typeof(BulwarkDrone)) == BulwarkDrone.instance);

            // ---------- all three wait for the first run start ----------
            GoFasterRexLaunch.Apply(h, me, me);
            DefibHealSources.Apply(h, me, me);
            ClawPurchaseEvent.Apply(h, me, me);
            BrokenDroneEffects.Apply(h, me, me);
            var hook = typeof(GoFaster).GetMethod("FireSonicBoom_OnEnter", Any);
            var buy = typeof(MonkeysPaw).GetMethod("PerformEquipmentAction", Any);
            var novaTick = typeof(CommandHealNovaPulse).GetMethod("FixedUpdate", Any);
            Check("gaps: nothing is patched before the first run start",
                Harmony.GetPatchInfo(hook) == null && Harmony.GetPatchInfo(buy) == null && Harmony.GetPatchInfo(novaTick) == null);
            Check("broken drones: nothing runs before the first run start", CountLogged(brokenMissing) == 2);
            Run.RaiseRunStart(new Run());
            Run.RaiseRunStart(new Run());
            Check("broken drones: the first run start runs it once; with the prefab not set (the drone off) that's one 'not applied' line and nothing else",
                CountLogged(brokenMissing) == 3 && !Logged("Broken drone effects: each broken Bulwark Drone gets"));

            // ---------- Go-Faster Stripes on REX ----------
            Check("gofaster: the first run start patches the hook once and logs one line",
                PatchCount(hook, i => i.Transpilers.Count) == 1
                && CountLogged("Go-Faster REX launch: Go-Faster Stripes grows REX's launch speed from DIRECTIVE: Disperse and Bramble Volley by its whole boost, not its square root") == 1);
            var one = new FireSonicBoom();
            g.Enter(one);
            Check("gofaster: one stack gives 4 times the air distance (8 -> 32), so 2 times the launch speed (the item's formula: 1 + 1 x 1 x 1)",
                one.airKnockbackDistance == 32f && Math.Abs(Speed(one.airKnockbackDistance) / Speed(8f) - 2.0) < 1e-6);
            Check("gofaster: the ground distance stays 0 (the game gives no launch from the ground)", one.groundKnockbackDistance == 0f);
            var ground = new FireSonicBoom { groundKnockbackDistance = 2f };
            g.Enter(ground);
            Check("gofaster: a ground distance gets the same boost (2 -> 8 at one stack), so a ground launch would follow the formula too",
                ground.groundKnockbackDistance == 8f && ground.airKnockbackDistance == 32f);
            g.Stacks = 3;
            var three = new FireSonicBoom();
            g.Enter(three);
            Check("gofaster: three stacks give 4 times the launch speed (1 + 3)", Math.Abs(Speed(three.airKnockbackDistance) / Speed(8f) - 4.0) < 1e-6);
            g.Stacks = 1;
            g.treebotSonicBoom2Frac = 0.5f;
            var plant = new FirePlantSonicBoom();
            g.Enter(plant);
            Check("gofaster: Bramble Volley uses its own fraction (0.5: 1.5 times the speed)", Math.Abs(Speed(plant.airKnockbackDistance) / Speed(8f) - 1.5) < 1e-5);
            g.Stacks = 0;
            var none = new FireSonicBoom();
            g.Enter(none);
            Check("gofaster: no stacks leave the distance as it was", none.airKnockbackDistance == 8f);

            var original = PatchProcessor.GetOriginalInstructions(hook);
            Check("gofaster: the 6.0.1 shape fits: each distance stored once as 'distance x boost' from one local",
                GoFasterRexLaunch.Misfit(original, out var sites) == null && sites.Count == 2);
            int Store(List<CodeInstruction> l, string field) => l.FindIndex(ci => ci.opcode == OpCodes.Stfld && ci.operand is FieldInfo f && f.Name == field);
            var noGround = original.ToList();
            noGround[Store(noGround, "groundKnockbackDistance")] = new CodeInstruction(OpCodes.Pop);
            Check("gofaster: a hook that doesn't store the ground distance doesn't fit",
                GoFasterRexLaunch.Misfit(noGround, out _) == "the hook stores groundKnockbackDistance 0 times, expected 1");
            var byConstant = original.ToList();
            byConstant[Store(byConstant, "groundKnockbackDistance") - 2] = new CodeInstruction(OpCodes.Ldc_R4, 2f);
            Check("gofaster: a hook that multiplies by a constant doesn't fit",
                GoFasterRexLaunch.Misfit(byConstant, out _) == "the hook doesn't store groundKnockbackDistance as a multiply by a local value");
            var twoLocals = original.ToList();
            int gs = Store(twoLocals, "groundKnockbackDistance");
            twoLocals[gs - 2] = new CodeInstruction(twoLocals[gs - 2].opcode == OpCodes.Ldloc_0 ? OpCodes.Ldloc_2 : OpCodes.Ldloc_0);
            Check("gofaster: a hook that multiplies the two distances by different locals doesn't fit",
                GoFasterRexLaunch.Misfit(twoLocals, out _) == "the hook multiplies the two knockback values by different locals");

            // ---------- Defibrillator's heal sources ----------
            Check("defib: the first run start covers the four heal sources and names them in one line",
                DefibHealSources.Covered.SequenceEqual(new[] { "Drone command healing nova", "minion healing its owner", "Remote Caffeinator sodas", "Nameless boss health bar" })
                && DefibHealSources.Missed.Count == 0
                && CountLogged("Defib heal sources: 4 heal source(s) now roll Defibrillator's crit for the body that caused them: Drone command healing nova, minion healing its owner, Remote Caffeinator sodas, Nameless boss health bar") == 1);
            Check("defib: each target has one prefix (and one finalizer where something is pushed)",
                PatchCount(novaTick, i => i.Prefixes.Count) == 1 && PatchCount(novaTick, i => i.Finalizers.Count) == 1
                && PatchCount(typeof(VendingMachineOrb).GetMethod("Begin", Any), i => i.Finalizers.Count) == 0);
            stack.Push(victim);
            nova.FixedUpdate();
            minionHeal.HealMasterServer(0.01f);
            nameless.Death();
            Check("defib: inside a hit, the nova heals with the drone, the minion's heal with the minion, the Nameless bar's with the bar",
                Sources().SequenceEqual(new[] { drone, minion, bar }));
            Check("defib: ...and the hit's body is back on top after each", stack.Count == 1 && stack.Peek() == victim);
            stack.Pop();
            HealSpy.Heals.Clear();

            int begun = HealSpy.Begun;
            machine.Vend(new Interactor { Body = buyer });
            Check("defib: a purchase starts its sodas inside Vend (two here)", HealSpy.Begun == begun + 2);
            OrbManager.ArriveAll();
            Check("defib: both sodas from one purchase (the buyer's and a nearby ally's) heal with the buyer",
                Sources().SequenceEqual(new[] { buyer, buyer }) && stack.Count == 0);
            HealSpy.Heals.Clear();
            OrbManager.AddOrb(new VendingMachineOrb { Target = ally });
            OrbManager.ArriveAll();
            Check("defib: a soda no purchase sent pushes nothing", Sources().SequenceEqual(new CharacterBody[] { null }) && stack.Count == 0);
            HealSpy.Heals.Clear();

            HealSpy.ThrowNext = true;
            Check("defib: a heal that throws still has its body popped, and the error still reaches the game",
                Catch(() => minionHeal.HealMasterServer(0f)) is InvalidOperationException && stack.Count == 0);
            var stray = new CharacterBody();
            HealSpy.During = () => stack.Push(stray);
            minionHeal.HealMasterServer(0f);
            Check("defib: a hook inside that pushed and didn't pop is popped with ours, so the stack is as it was", stack.Count == 0);
            HealSpy.During = () => { stack.Clear(); stack.Push(stray); };
            stack.Push(victim);
            minionHeal.HealMasterServer(0f);
            Check("defib: if the stack was cleared during the heal, what's on it now is left alone", stack.Count == 1 && stack.Peek() == stray);
            HealSpy.During = null;
            stack.Clear();
            HealSpy.Heals.Clear();

            stack.Push(victim);
            new MinionHealOwnerOnDamageDealt(null).HealMasterServer(0f);
            Check("defib: a minion with no body pushes nothing", Sources().SequenceEqual(new[] { victim }) && stack.Count == 1);
            stack.Clear();
            Defib.instance = null;
            Check("defib: with no Defib instance nothing is pushed and nothing throws", NoThrow(nova.FixedUpdate));
            Defib.instance = defib;
            Check("defib: none of the patch's own steps threw", DefibHealSources.Errors == 0 && !Logged("a heal source's step threw"));
            var spare = typeof(SiteTarget).GetMethod("First", Any);
            var spare2 = typeof(SiteTarget).GetMethod("Second", Any);
            DefibHealSources.Site("site that stops", () =>
                DefibHealSources.On(me, typeof(SiteTarget).FullName, "First", Type.EmptyTypes, "SodaBegin", null)
                && DefibHealSources.On(me, typeof(SiteTarget).FullName, "Missing", Type.EmptyTypes, "SodaBegin", null));
            DefibHealSources.Site("site that throws", () =>
                DefibHealSources.On(me, typeof(SiteTarget).FullName, "Second", Type.EmptyTypes, "SodaBegin", null) && SiteTarget.Fail());
            Check("defib: a site whose later step fails or throws takes its earlier patches off again, so 'left as it was' is true",
                PatchCount(spare, i => i.Prefixes.Count) == 0 && PatchCount(spare2, i => i.Prefixes.Count) == 0
                && DefibHealSources.Missed.Count == 2 && DefibHealSources.Missed[0] == "site that stops"
                && DefibHealSources.Missed[1] == "site that throws (site step failed)" && DefibHealSources.Covered.Count == 4);
            DefibHealSources.Missed.Clear();

            // ---------- Lemurian's Claw's purchase event ----------
            Check("claw: the first run start patches the purchase once and logs one line",
                PatchCount(buy, i => i.Transpilers.Count) == 1
                && CountLogged("Claw purchase event: a chest bought with Lemurian's Claw runs the game's global purchase event, like a normal purchase") == 1);
            PurchaseLog.Calls.Clear();
            heard.Clear();
            Check("claw: patched, the purchase still returns true", paw.PerformEquipmentAction(slot));
            Check("claw: the global event runs once, right after the chest's own two, before the chest opens",
                PurchaseLog.Calls.SequenceEqual(new[] { "purchase", "chest", "global", "opened" }) && heard.Count == 1);
            Check("claw: ...with the same cost context and results the chest's event got (the Claw's lowered cost)",
                ReferenceEquals(heard[0].context, PurchaseLog.ChestContext) && ReferenceEquals(heard[0].results, PurchaseLog.ChestResults)
                && ((CostTypeDef.PayCostContext)heard[0].context).cost == 12);

            Action<CostTypeDef.PayCostContext, CostTypeDef.PayCostResults> thrower = (c, r) => throw new InvalidOperationException("stand-in listener failure");
            var after = 0;
            PurchaseInteraction.onPurchaseGlobalServer += thrower;
            PurchaseInteraction.onPurchaseGlobalServer += (c, r) => after++;
            PurchaseLog.Calls.Clear();
            heard.Clear();
            Check("claw: a listener that throws doesn't stop the purchase", NoThrow(() => paw.PerformEquipmentAction(slot)) && PurchaseLog.Calls.Last() == "opened");
            Check("claw: ...the listeners before and after it still run", heard.Count == 1 && after == 1 && ClawPurchaseEvent.ListenerErrors == 1);
            paw.PerformEquipmentAction(slot);
            Check("claw: ...and it's logged once, naming the listener",
                CountLogged("Claw purchase event: the listener ") == 1 && ClawPurchaseEvent.ListenerErrors == 2);
            PurchaseInteraction.ClearGlobal();
            PurchaseLog.Calls.Clear();
            Check("claw: with no listeners the purchase runs as before", NoThrow(() => paw.PerformEquipmentAction(slot))
                && PurchaseLog.Calls.SequenceEqual(new[] { "purchase", "chest", "opened" }));

            var buyIl = PatchProcessor.GetOriginalInstructions(buy);
            Check("claw: the 6.0.1 shape fits: one chest-event Invoke taking two locals",
                ClawPurchaseEvent.Misfit(buyIl, out int at) == null && buyIl[at].operand is MethodInfo inv && inv.Name == "Invoke");
            var noEvent = buyIl.ToList();
            noEvent[at] = new CodeInstruction(OpCodes.Nop);
            Check("claw: a purchase that doesn't invoke the chest's event doesn't fit",
                ClawPurchaseEvent.Misfit(noEvent, out _) == "the purchase invokes onDetailedPurchaseServer 0 times, expected 1");
            var twice = buyIl.ToList();
            twice.InsertRange(at + 1, buyIl.GetRange(at - 3, 4).Select(ci => new CodeInstruction(ci.opcode, ci.operand)));
            Check("claw: a purchase that invokes it twice doesn't fit",
                ClawPurchaseEvent.Misfit(twice, out _) == "the purchase invokes onDetailedPurchaseServer 2 times, expected 1");
            var notLocal = buyIl.ToList();
            notLocal[at - 1] = new CodeInstruction(OpCodes.Ldnull);
            Check("claw: a purchase that doesn't pass two locals doesn't fit",
                ClawPurchaseEvent.Misfit(notLocal, out _) == "the purchase doesn't pass onDetailedPurchaseServer two local variables");
            var already = buyIl.ToList();
            already.Insert(0, new CodeInstruction(OpCodes.Ldsfld, typeof(PurchaseInteraction).GetField("onPurchaseGlobalServer", Any)));
            Check("claw: a purchase that already uses the global event doesn't fit (so it can't run twice)",
                ClawPurchaseEvent.Misfit(already, out _) == "the purchase already uses the global purchase event");

            // ---------- the real DLLs ----------
            Real("gaps real: TinkersSatchel's Go-Faster, Defib and Claw", Plugin("TinkersSatchel.dll"), m =>
            {
                var gf = m.GetType(GoFasterRexLaunch.ItemType);
                var rex = Method(gf, GoFasterRexLaunch.Handler);
                Check("gofaster real: the REX hook takes (orig, FireSonicBoom)",
                    rex?.Parameters.Count == 2 && rex.Parameters[1].ParameterType.FullName == GoFasterRexLaunch.StateType);
                var body = Body(rex).ToList();
                var loads = new List<string>();
                foreach (var name in GoFasterRexLaunch.Fields)
                {
                    var at2 = body.FindIndex(i => i.OpCode.Code == Cil.Code.Stfld && ((Cecil.FieldReference)i.Operand).Name == name);
                    var count = body.Count(i => i.OpCode.Code == Cil.Code.Stfld && ((Cecil.FieldReference)i.Operand).Name == name);
                    if (count == 1 && at2 >= 2 && body[at2 - 1].OpCode.Code == Cil.Code.Mul && body[at2 - 2].OpCode.Name.StartsWith("ldloc"))
                        loads.Add(body[at2 - 2].OpCode.Name + " " + body[at2 - 2].Operand);
                }
                Check("gofaster real: the hook stores each knockback distance once as 'distance x boost' from the same local (the shape the patch changes)",
                    loads.Count == 2 && loads[0] == loads[1]);
                Check("gofaster real: Install still subscribes the REX hook (FireSonicBoom.OnEnter)",
                    Body(Method(gf, "Install")).Any(i => i.OpCode.Code == Cil.Code.Ldftn && ((Cecil.MethodReference)i.Operand).Name == GoFasterRexLaunch.Handler));

                var df = m.GetType(DefibHealSources.DefibType);
                var field = df?.Fields.FirstOrDefault(f => f.Name == DefibHealSources.StackField);
                Check("defib real: Defib has a public healingSourceStack of Stack<CharacterBody>",
                    field != null && field.IsPublic && field.FieldType.FullName == "System.Collections.Generic.Stack`1<RoR2.CharacterBody>");
                var baseType = df?.BaseType?.Resolve();
                Check("defib real: its base Item<Defib> has the static instance property",
                    baseType?.Properties.Any(p => p.Name == "instance" && p.GetMethod?.IsStatic == true) == true);
                var install = Method(df, "Install");
                var hooked = Body(install).Where(i => i.OpCode.Code == Cil.Code.Call && ((Cecil.MethodReference)i.Operand).Name.StartsWith("add_"))
                    .Select(i => ((Cecil.MethodReference)i.Operand).DeclaringType.FullName + "." + ((Cecil.MethodReference)i.Operand).Name).ToList();
                Console.WriteLine("      Defib.Install hooks: " + hooked.Count);
                Check("defib real: Defib hooks UpdateLastHitTime (so the health potion it triggers already has its body pushed)",
                    hooked.Any(x => x == "On.RoR2.HealthComponent.add_UpdateLastHitTime"));
                Check("defib real: Defib hooks none of the four sources this patch covers (nothing is pushed twice)",
                    !hooked.Any(x => x.Contains("CommandHealNovaPulse") || x.Contains("MinionHealOwnerOnDamageDealt") || x.Contains("NamelessHealthBarController")
                        || x.Contains("VendingMachine")));
                Check("defib real: Defib still hooks the cut heal drone (DroneProjectileHoverHeal), which nothing in the game spawns",
                    hooked.Any(x => x.Contains("DroneProjectileHoverHeal")));

                var claw = Method(m.GetType(ClawPurchaseEvent.ClawType), ClawPurchaseEvent.Action);
                var cb = Body(claw).ToList();
                var invokes = Enumerable.Range(3, Math.Max(0, cb.Count - 3)).Where(i => cb[i].OpCode.Code == Cil.Code.Callvirt
                    && ((Cecil.MethodReference)cb[i].Operand).Name == "Invoke" && ((Cecil.MethodReference)cb[i].Operand).Parameters.Count == 2
                    && cb[i - 3].OpCode.Code == Cil.Code.Ldfld && ((Cecil.FieldReference)cb[i - 3].Operand).Name == ClawPurchaseEvent.ChestEvent).ToList();
                Check("claw real: the Claw's purchase invokes the chest's onDetailedPurchaseServer once, with two locals",
                    invokes.Count == 1 && cb[invokes[0] - 2].OpCode.Name.StartsWith("ldloc") && cb[invokes[0] - 1].OpCode.Name.StartsWith("ldloc"));
                Check("claw real: ...and never touches the global purchase event (the gap)",
                    !cb.Any(i => (i.Operand as Cecil.MemberReference)?.Name?.Contains(ClawPurchaseEvent.GlobalEvent) == true));
            });

            Real("gaps real: the game's members", GameDll("RoR2.dll"), gm =>
            {
                var state = gm.GetType(GoFasterRexLaunch.StateType);
                var onEnter = Method(state, "OnEnter");
                Check("gofaster real: DIRECTIVE: Disperse reads each knockback distance once (REX's own launch)",
                    GoFasterRexLaunch.Fields.All(f => Body(onEnter).Count(i => i.OpCode.Code == Cil.Code.Ldfld && ((Cecil.FieldReference)i.Operand).Name == f) == 1));
                Check("gofaster real: ...and turns it into a speed with Trajectory.CalculateInitialYSpeedForHeight",
                    Calls(onEnter).Any(c => c.Name == "CalculateInitialYSpeedForHeight" && c.DeclaringType.FullName == "RoR2.Trajectory"));
                var calc = gm.GetType("RoR2.Trajectory")?.Methods.FirstOrDefault(x => x.Name == "CalculateInitialYSpeedForHeight" && x.Parameters.Count == 2);
                Check("gofaster real: that speed is a square root of the height (the (height, gravity) overload)", Calls(calc).Any(c => c.Name == "Sqrt"));
                Check("gofaster real: Bramble Volley's state is a FireSonicBoom (the same hook covers it)",
                    gm.GetType("EntityStates.Treebot.Weapon.FirePlantSonicBoom")?.BaseType?.FullName == GoFasterRexLaunch.StateType);

                bool HealsFraction(Cecil.MethodDefinition md) => Calls(md).Any(c => c.Name == "HealFraction" && c.DeclaringType.FullName == "RoR2.HealthComponent");
                Cecil.MethodDefinition Declared(string type, string name, int args) => gm.GetType(type)?.Methods.FirstOrDefault(x => x.Name == name && x.Parameters.Count == args);
                Check("defib real: CommandHealNovaPulse.FixedUpdate() heals with HealFraction", HealsFraction(Declared(DefibHealSources.NovaType, "FixedUpdate", 0)));
                Check("defib real: EntityState has the characterBody property the nova's body comes from",
                    gm.GetType("EntityStates.EntityState")?.Properties.Any(p => p.Name == "characterBody" && p.PropertyType.FullName == "RoR2.CharacterBody") == true);
                Check("defib real: the command states run on the drone (BaseCommandState reads the drone's own inventory and AI)",
                    Calls(Method(gm.GetType("EntityStates.Drone.Command.BaseCommandState"), "OnEnter")).Any(c => c.Name == "get_inventory"));
                Check("defib real: MinionHealOwnerOnDamageDealt.HealMasterServer(float) heals with HealFraction, and the class has a characterBody field",
                    HealsFraction(Declared(DefibHealSources.MinionType, "HealMasterServer", 1))
                    && gm.GetType(DefibHealSources.MinionType).Fields.Any(f => f.Name == "characterBody" && f.FieldType.FullName == "RoR2.CharacterBody"));
                Check("defib real: NamelessHealthBarController.ProcessDeathServer(DamageReport) heals with HealFraction, and the class has a characterBody field",
                    HealsFraction(Declared(DefibHealSources.NamelessType, "ProcessDeathServer", 1))
                    && gm.GetType(DefibHealSources.NamelessType).Fields.Any(f => f.Name == "characterBody" && f.FieldType.FullName == "RoR2.CharacterBody"));
                var vend = Declared(DefibHealSources.MachineType, "Vend", 1);
                var send = Declared(DefibHealSources.MachineType, "SendOrbToBody", 1);
                Check("defib real: Vend(Interactor) sends its sodas through SendOrbToBody, which makes a VendingMachineOrb and calls OrbManager.AddOrb",
                    vend?.Parameters[0].ParameterType.FullName == "RoR2.Interactor" && Calls(vend).Any(c => c.Name == "SendOrbToBody")
                    && Body(send).Any(i => i.OpCode.Code == Cil.Code.Newobj && ((Cecil.MethodReference)i.Operand).DeclaringType.FullName == DefibHealSources.SodaType)
                    && Calls(send).Any(c => c.Name == "AddOrb"));
                var orbManager = gm.GetType("RoR2.Orbs.OrbManager");
                Check("defib real: OrbManager.AddOrb starts the orb (Begin) right away, inside the purchase",
                    Calls(Method(orbManager, "AddOrb")).Any(c => c.Name == "AddOrbWork") && Calls(Method(orbManager, "AddOrbWork")).Any(c => c.Name == "Begin"));
                Check("defib real: VendingMachineOrb declares Begin() and OnArrival(), and OnArrival heals with HealFraction",
                    Declared(DefibHealSources.SodaType, "Begin", 0) != null && HealsFraction(Declared(DefibHealSources.SodaType, "OnArrival", 0)));
                Check("defib real: HealFraction only forwards to Heal, where Defib rolls the crit",
                    Calls(Declared("RoR2.HealthComponent", "HealFraction", 2)).Any(c => c.Name == "Heal"));
                Check("defib real: the health potion heal runs inside UpdateLastHitTime (TriggerHealthPotion), which Defib already hooks",
                    Calls(Method(gm.GetType("RoR2.HealthComponent"), "UpdateLastHitTime")).Any(c => c.Name == "TriggerHealthPotion"));
                var pulse = AllTypes(gm).FirstOrDefault(t => t.FullName == "EntityStates.TeleporterHealNovaController.TeleporterHealNovaPulse/HealPulse");
                Check("defib real: Lepton Daisy's pulse heals with HealFraction and holds no body (skipped: no one body causes it)",
                    HealsFraction(Method(pulse, "HealTarget")) && pulse.Fields.All(f => f.FieldType.FullName != "RoR2.CharacterBody"));

                // Every HealFraction caller in the game, sorted into: Defib already pushes a body, this patch does, or skipped.
                var callers = AllTypes(gm).SelectMany(t => t.Methods).Where(HealsFraction)
                    .Select(md => md.DeclaringType.FullName.Replace("/", "+") + "." + md.Name).OrderBy(x => x).ToList();
                var known = new[]
                {
                    "EntityStates.Drone.Command.CommandHealNovaPulse.FixedUpdate", "EntityStates.GhostUtilitySkillState.FixedUpdate",
                    "EntityStates.TeleporterHealNovaController.TeleporterHealNovaPulse+HealPulse.HealTarget", "EntityStates.Treebot.BurrowDash.FixedUpdate",
                    "EntityStates.Treebot.FlowerProjectileHover.HealPulse", "EntityStates.VoidSurvivor.Weapon.CrushBase.OnEnter", "RoR2.EquipmentSlot.FireFruit",
                    "RoR2.EquipmentSlot.FirePassiveHealing", "RoR2.HealingFollowerController.DoHeal", "RoR2.HealthComponent.CmdHealFull",
                    "RoR2.HealthComponent.TriggerHealthPotion", "RoR2.MinionHealOwnerOnDamageDealt.HealMasterServer", "RoR2.MushroomVoidBehavior.FixedUpdate",
                    "RoR2.NamelessHealthBarController.ProcessDeathServer", "RoR2.Orbs.VendingMachineOrb.OnArrival",
                };
                foreach (var c in callers.Except(known)) Console.WriteLine("      new HealFraction caller: " + c);
                Check($"defib real: the game's {known.Length} HealFraction callers are the ones sorted for this change (no new one)", callers.SequenceEqual(known.OrderBy(x => x)));

                var purchase = gm.GetType(ClawPurchaseEvent.PurchaseType);
                var globalField = purchase?.Fields.FirstOrDefault(f => f.Name == ClawPurchaseEvent.GlobalEvent);
                Check("claw real: PurchaseInteraction.onPurchaseGlobalServer is a static Action<PayCostContext, PayCostResults> field",
                    globalField != null && globalField.IsStatic
                    && globalField.FieldType.FullName == "System.Action`2<RoR2.CostTypeDef/PayCostContext,RoR2.CostTypeDef/PayCostResults>");
                var begin = Body(Method(purchase, "OnInteractionBegin")).ToList();
                int chestAt = begin.FindIndex(i => i.OpCode.Code == Cil.Code.Ldfld && ((Cecil.FieldReference)i.Operand).Name == ClawPurchaseEvent.ChestEvent);
                int globalAt = begin.FindIndex(i => i.OpCode.Code == Cil.Code.Ldsfld && ((Cecil.FieldReference)i.Operand).Name == ClawPurchaseEvent.GlobalEvent);
                int Local(Cil.Instruction i) => i.Operand is Cil.VariableDefinition v ? v.Index
                    : i.OpCode.Code == Cil.Code.Ldloc_0 ? 0 : i.OpCode.Code == Cil.Code.Ldloc_1 ? 1 : i.OpCode.Code == Cil.Code.Ldloc_2 ? 2 : i.OpCode.Code == Cil.Code.Ldloc_3 ? 3 : -1;
                int globalInvoke = globalAt < 0 ? -1 : begin.FindIndex(globalAt, i => i.OpCode.Code == Cil.Code.Callvirt && ((Cecil.MethodReference)i.Operand).Name == "Invoke");
                Check("claw real: a normal purchase runs the global event right after the chest's, with the same two locals",
                    chestAt > 0 && globalAt > chestAt && globalAt - chestAt < 12 && globalInvoke > 0
                    && Local(begin[chestAt + 1]) >= 0 && Local(begin[chestAt + 1]) == Local(begin[globalInvoke - 2])
                    && Local(begin[chestAt + 2]) >= 0 && Local(begin[chestAt + 2]) == Local(begin[globalInvoke - 1]));
                var listeners = AllTypes(gm).SelectMany(t => t.Methods).Where(md => md.DeclaringType != purchase
                    && Body(md).Any(i => (i.Operand as Cecil.MemberReference)?.Name == "add_" + ClawPurchaseEvent.GlobalEvent)).Select(md => md.FullName).ToList();
                Console.WriteLine("      game listeners of onPurchaseGlobalServer: " + (listeners.Count == 0 ? "none" : string.Join(", ", listeners)));
                Check("claw real: the game itself has no listener (the change matters for mods that listen)", listeners.Count == 0);
            });

            // ---------- #26 Nautilus Protocol: why the self-hit is doubled (6.0.1's shape; 0.2.7 changes it, see IntentTests) ----------
            int Loc(Cil.Instruction i) => i.Operand is Cil.VariableDefinition v ? v.Index
                : i.OpCode.Name.Length == 7 && char.IsDigit(i.OpCode.Name[6]) ? i.OpCode.Name[6] - '0' : -1;
            Real("gaps real: Nautilus Protocol, Pinball Wizard and the Bulwark Drone", Plugin("TinkersSatchel.dll"), m =>
            {
                var det = Body(Method(m.GetType("ThinkInvisible.TinkersSatchel.NautilusTrackerComponent"), "Detonate")).ToList();
                string Name(int i) => i >= 0 && i < det.Count ? (det[i].Operand as Cecil.MemberReference)?.Name : null;
                bool Two(int i) => i >= 0 && det[i].OpCode.Code == Cil.Code.Ldc_R4 && (float)det[i].Operand == 2f;
                int Store(string type, string field) => det.FindIndex(i => i.OpCode.Code == Cil.Code.Stfld
                    && ((Cecil.FieldReference)i.Operand).Name == field && ((Cecil.FieldReference)i.Operand).DeclaringType.FullName == type);
                int half = det.FindIndex(i => (i.Operand as Cecil.MemberReference)?.Name == "get_fullCombinedHealth");
                int halfLocal = half >= 0 && half + 3 < det.Count && Two(half + 1) && det[half + 2].OpCode.Code == Cil.Code.Div
                    && det[half + 3].OpCode.Name.StartsWith("stloc") ? Loc(det[half + 3]) : -1;
                Check("nautilus real: Detonate keeps half the drone's full health (fullCombinedHealth / 2) in a local", halfLocal >= 0);
                int dmg = Store("RoR2.DamageInfo", "damage");
                Check("nautilus real: the drone hits itself for that half x 2 (the doubling)",
                    dmg >= 3 && Loc(det[dmg - 3]) == halfLocal && det[dmg - 3].OpCode.Name.StartsWith("ldloc") && Two(dmg - 2) && det[dmg - 1].OpCode.Code == Cil.Code.Mul);
                int atk = Store("RoR2.DamageInfo", "attacker");
                Check("nautilus real: ...as its own attacker, so attacker and victim are on the same team", atk >= 2 && Name(atk - 1) == "get_gameObject" && Name(atk - 2) == "body");
                int type = Store("RoR2.DamageInfo", "damageType");
                Check("nautilus real: ...with damage type 66", type >= 2 && Name(type - 1) == "op_Implicit" && Convert.ToInt32(det[type - 2].Operand) == 66);
                int blast = Store("RoR2.BlastAttack", "baseDamage");
                Check("nautilus real: the blast's damage is the same half x detDamage, so it doesn't depend on what the self-hit dealt",
                    blast >= 4 && Loc(det[blast - 4]) == halfLocal && det[blast - 4].OpCode.Name.StartsWith("ldloc") && Name(blast - 2) == "get_detDamage"
                    && det[blast - 1].OpCode.Code == Cil.Code.Mul);

                // ---------- #27 Pinball Wizard and Phase Round (6.0.1's shape; 0.2.7 changes it, see IntentTests) ----------
                var bouncers = AllTypes(m).SelectMany(t => t.Methods).Where(md => Calls(md).Any(c => c.Name == "OnBounce" && c.DeclaringType.Name == "PinballProjectileController"))
                    .Select(md => md.Name).OrderBy(x => x).ToList();
                Check("pinball real: a projectile only bounces from an impact explosion or a single-target impact (the two hooks that call OnBounce)",
                    bouncers.SequenceEqual(new[] { "ProjectileImpactExplosion_OnProjectileImpact", "ProjectileSingleTargetImpact_OnProjectileImpact" }));
                var reads = Body(Method(m.GetType("ThinkInvisible.TinkersSatchel.Pinball"), "OverlapAttack_Fire")).Select(i => (i.Operand as Cecil.FieldReference)?.Name).Where(n => n != null).ToList();
                Check("pinball real: its melee hook (OverlapAttack.Fire) checks only the attacker, so a piercing round's overlap attack also rolls the melee ball",
                    reads.Contains("attacker") && !reads.Contains("inflictor"));

                // ---------- #28 the broken Bulwark Drone ----------
                var bulwark = m.GetType(BrokenDroneEffects.DroneType);
                Check("broken drones real: BulwarkDrone is a Module<BulwarkDrone> whose base has the static instance property",
                    bulwark?.BaseType?.Resolve()?.Properties.Any(p => p.Name == "instance" && p.GetMethod?.IsStatic == true) == true);
                Check("broken drones real: its broken prefab is the GameObject property bulwarkDroneInteractablePrefab",
                    bulwark?.Properties.Any(p => p.Name == BrokenDroneEffects.PrefabProperty && p.PropertyType.FullName == "UnityEngine.GameObject") == true);
                var strings = AllTypes(m).SelectMany(t => t.Methods).SelectMany(Body).Where(i => i.OpCode.Code == Cil.Code.Ldstr).Select(i => (string)i.Operand).ToList();
                Check("broken drones real: the Bulwark Drone is TinkersSatchel's only broken drone prefab",
                    strings.Where(s => s.EndsWith("Broken.prefab")).Distinct().SequenceEqual(new[] { "Assets/TinkersSatchel/Prefabs/Characters/BulwarkDrone/BulwarkDroneBroken.prefab" }));
                var modify = Method(bulwark, "ModifyInteractablePrefabWithVanillaAssets");
                Check("broken drones real: TinkersSatchel finds the broken model at 'Model Base/BulwarkDrone' (a MeshRenderer) and adds no broken-drone effects itself",
                    Body(modify).Any(i => i.OpCode.Code == Cil.Code.Ldstr && (string)i.Operand == BrokenDroneEffects.ModelPath)
                    && Calls(modify).Any(c => c is Cecil.GenericInstanceMethod gi && gi.Name == "GetComponent" && gi.GenericArguments[0].FullName == "UnityEngine.MeshRenderer")
                    && !strings.Contains(BrokenDroneEffects.Vfx));
            });

            Real("gaps real: the game's friendly fire and Phase Round", GameDll("RoR2.dll"), gm =>
            {
                var cctor = Body(gm.GetType("RoR2.TeamCatalog")?.Methods.FirstOrDefault(x => x.Name == ".cctor")).ToList();
                int player = cctor.FindIndex(i => i.OpCode.Code == Cil.Code.Ldstr && (string)i.Operand == "TEAM_PLAYER_NAME");
                int ff = player < 0 ? -1 : cctor.FindIndex(player, i => i.OpCode.Code == Cil.Code.Stfld && ((Cecil.FieldReference)i.Operand).Name == "friendlyFireScaling");
                Check("nautilus real: the player team's friendlyFireScaling is 0.5",
                    ff > player && cctor[ff - 1].OpCode.Code == Cil.Code.Ldc_R4 && (float)cctor[ff - 1].Operand == 0.5f
                    && !cctor.Skip(player + 1).Take(ff - player).Any(i => i.OpCode.Code == Cil.Code.Ldstr && ((string)i.Operand).StartsWith("TEAM_")));
                var tdp = Body(Method(gm.GetType("RoR2.HealthComponent"), "TakeDamageProcess")).ToList();
                Check("nautilus real: TakeDamageProcess multiplies the damage by the team's friendlyFireScaling (attacker and victim on one team)",
                    Enumerable.Range(1, Math.Max(0, tdp.Count - 1)).Any(i => tdp[i].OpCode.Code == Cil.Code.Mul && tdp[i - 1].OpCode.Code == Cil.Code.Ldfld
                        && ((Cecil.FieldReference)tdp[i - 1].Operand).Name == "friendlyFireScaling"));
                var dtype = gm.GetType("RoR2.DamageType");
                long Flag(string n) => Convert.ToInt64(dtype?.Fields.FirstOrDefault(f => f.Name == n)?.Constant ?? -1L);
                Check("nautilus real: 66 is BypassArmor (2) | BypassBlock (64), so armor and Tougher Times don't cut the self-hit", Flag("BypassArmor") == 2 && Flag("BypassBlock") == 64);

                Check("pinball real: Phase Round (FireFMJ) fires a projectile (GenericProjectileBaseState), not a bullet",
                    gm.GetType("EntityStates.Commando.CommandoWeapon.FireFMJ")?.BaseType?.FullName == "EntityStates.GenericProjectileBaseState");
                var poa = gm.GetType("RoR2.Projectile.ProjectileOverlapAttack");
                var impact = Method(poa, "OnProjectileImpact");
                Check("pinball real: a piercing projectile's impact (ProjectileOverlapAttack.OnProjectileImpact) does nothing",
                    impact != null && Body(impact).All(i => i.OpCode.Code == Cil.Code.Ret || i.OpCode.Code == Cil.Code.Nop));
                Check("pinball real: ProjectileOverlapAttack makes its OverlapAttack once, in Start (so Pinball's melee roll happens once per round)",
                    poa?.Methods.Where(x => Body(x).Any(i => i.OpCode.Code == Cil.Code.Newobj && ((Cecil.MethodReference)i.Operand).DeclaringType.FullName == "RoR2.OverlapAttack"))
                        .Select(x => x.Name).SequenceEqual(new[] { "Start" }) == true);
            });

            Real("gaps real: Unity's particle shape", GameDll("UnityEngine.ParticleSystemModule.dll"), um =>
            {
                var ps = um.GetType("UnityEngine.ParticleSystem");
                var shape = ps?.NestedTypes.FirstOrDefault(t => t.Name == "ShapeModule");
                bool Setter(string n, string type) => shape?.Properties.Any(p => p.Name == n && p.SetMethod != null && (type == null || p.PropertyType.FullName == type)) == true;
                bool EnumHas(string type, string value) => um.GetType(type)?.Fields.Any(f => f.Name == value) == true;
                Check("broken drones real: ParticleSystem.shape can set shapeType, meshShapeType and meshRenderer (a MeshRenderer)",
                    ps?.Properties.Any(p => p.Name == "shape") == true && Setter("shapeType", null) && Setter("meshShapeType", null) && Setter("meshRenderer", "UnityEngine.MeshRenderer"));
                Check("broken drones real: the shape enums have MeshRenderer and Edge",
                    EnumHas("UnityEngine.ParticleSystemShapeType", "MeshRenderer") && EnumHas("UnityEngine.ParticleSystemMeshShapeType", "Edge"));
            });
            Real2("gaps real: Addressables' load", GameDll("Unity.Addressables.dll"), GameDll("Unity.ResourceManager.dll"), (am, rm) =>
            {
                Check("broken drones real: Addressables.LoadAssetAsync<T>(object) is public and static",
                    am.GetType("UnityEngine.AddressableAssets.Addressables")?.Methods.Any(x => x.Name == "LoadAssetAsync" && x.IsPublic && x.IsStatic && x.HasGenericParameters
                        && x.Parameters.Count == 1 && x.Parameters[0].ParameterType.FullName == "System.Object") == true);
                Check("broken drones real: its handle has WaitForCompletion()",
                    AllTypes(rm).Any(t => t.Name == "AsyncOperationHandle`1" && t.Methods.Any(x => x.Name == "WaitForCompletion" && x.Parameters.Count == 0)));
            });
            Real("gaps real: the effect names, from another mod", Plugin("ChensGradiusMod.dll"), cm =>
            {
                var s = AllTypes(cm).SelectMany(t => t.Methods).SelectMany(Body).Where(i => i.OpCode.Code == Cil.Code.Ldstr).Select(i => (string)i.Operand).ToList();
                Check("broken drones real: ChensGradiusMod looks up 'BrokenDroneVFX' and 'Small Sparks, Mesh' on the game's broken drones (the harness can't read the game's assets itself)",
                    s.Contains(BrokenDroneEffects.Vfx) && s.Contains(BrokenDroneEffects.MeshSparks));
            });
        }
    }
}
