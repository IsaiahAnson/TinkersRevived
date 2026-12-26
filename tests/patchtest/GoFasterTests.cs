// Mode "gofaster": the Go Faster section. #42 Huntress's handled skills, #29 the survivor boosts, #30 the Ice Wall launch
// pad. Each is driven on the stand-ins in GoFasterStandIns.cs (and GoFaster in GapStandIns.cs), then tied to the real
// TinkersSatchel.dll, RoR2.dll and the game's asset catalog with Cecil and a text search.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using EntityStates.Chef;
using EntityStates.Drifter;
using EntityStates.DroneTech;
using EntityStates.FalseSon;
using EntityStates.Mage.Weapon;
using EntityStates.VoidSurvivor;
using HarmonyLib;
using RoR2;
using RoR2.Projectile;
using RoR2.Skills;
using ThinkInvisible.TinkersSatchel;
using TinkersSatchelUnofficialPatch;
using UnityEngine;
using Cecil = Mono.Cecil;
using Cil = Mono.Cecil.Cil;

namespace PatchTest
{
    public static partial class Program
    {
        static void GoFasterMode()
        {
            var me = typeof(Program).Assembly;
            var h = new Harmony("patchtest.gofaster");
            var g = new GoFaster { Stacks = 1 };
            GoFaster.instance = g;

            // ---------- #42 Huntress: before ----------
            var roll = SkillCatalog.Add("CommandoBodyRoll");
            var blink = SkillCatalog.Add(GoFasterBoosts.HuntressDefs[0]);
            var mini = SkillCatalog.Add(GoFasterBoosts.HuntressDefs[1]);
            g.handledSkillDefs.AddRange(new[] { roll, null, null });   // TinkersSatchel's two Huntress lookups find nothing on 1.5.x
            Check("huntress: unpatched, Blink and Phase Blink aren't on the handled list, so they get the generic buff on top of their own boost (the problem)",
                !g.handledSkillDefs.Contains(blink) && !g.handledSkillDefs.Contains(mini) && g.handledSkillDefs.Count(d => d == null) == 2);

            GoFasterBoosts.Apply(h, me, me, true, false);
            Check("go faster: nothing happens before the first run start", g.handledSkillDefs.Count == 3 && !Logged("Go Faster:"));
            Run.RaiseRunStart(new Run());
            Check("huntress: the first run start adds both skill defs to the handled list, with one line",
                g.handledSkillDefs.Contains(blink) && g.handledSkillDefs.Contains(mini) && g.handledSkillDefs.Count == 5
                && CountLogged("Go Faster: Huntress's Blink and Phase Blink count as handled, so they get only their own boost") == 1);
            Run.RaiseRunStart(new Run());
            Check("huntress: a second run start does nothing more", g.handledSkillDefs.Count == 5 && CountLogged("Go Faster: Huntress's") == 1);
            GoFasterBoosts.Patch(h, me, me, true, false);
            Check("huntress: running it again adds nothing twice", g.handledSkillDefs.Count == 5);

            SkillCatalog.Remove(GoFasterBoosts.HuntressDefs[1]);
            g.handledSkillDefs.Remove(mini);
            GoFasterBoosts.Patch(h, me, me, true, false);
            Check("huntress: a skill the game doesn't have is named in one warning, and the other is still handled",
                Logged($"Go Faster: Huntress skill(s) {GoFasterBoosts.HuntressDefs[1]} not found (1 handled), the rest applied") && g.handledSkillDefs.Contains(blink));
            mini = SkillCatalog.Add(GoFasterBoosts.HuntressDefs[1]);

            GoFasterBoosts.Patch(h, typeof(object).Assembly, me, true, true);
            Check("go faster: a TinkersSatchel without Go-Faster Stripes gets one 'not applied' line",
                Logged("Go Faster: TinkersSatchel's Go-Faster Stripes isn't there (TinkersSatchel changed?), not applied"));
            GoFaster.instance = null;
            GoFasterBoosts.Patch(h, me, me, true, true);
            Check("go faster: Go-Faster Stripes with no instance (the item off) gets 'isn't the expected shape'",
                Logged("Go Faster: Go-Faster Stripes isn't the expected shape (TinkersSatchel changed?), not applied"));
            GoFaster.instance = g;
            Check("go faster: the item is found again", GoFasterItem.Find(me) == null && GoFasterItem.Instance == g);

            // ---------- the boost formula ----------
            var body = new CharacterBody();
            g.buffFrac = 1f;
            g.Stacks = 1;
            Check("boost: one stack at frac 0.5 is 1.5 (1 + BuffFrac 1 x 0.5 x 1)", Math.Abs(GoFasterItem.Boost(body, 0.5f) - 1.5f) < 1e-6);
            g.Stacks = 3;
            Check("boost: three stacks at frac 0.35 is 2.05", Math.Abs(GoFasterItem.Boost(body, 0.35f) - 2.05f) < 1e-6);
            g.buffFrac = 0.5f;
            g.Stacks = 2;
            Check("boost: BuffFrac is read each time (0.5 x 0.25 x 2: 1.25)", Math.Abs(GoFasterItem.Boost(body, 0.25f) - 1.25f) < 1e-6);
            g.Stacks = 0;
            Check("boost: no stacks is exactly 1", GoFasterItem.Boost(body, 0.5f) == 1f);
            Check("boost: no body is exactly 1", GoFasterItem.Boost(null, 0.5f) == 1f);
            g.buffFrac = 1f;
            g.Stacks = 1;

            // ---------- #30 the Ice Wall: before ----------
            var wall = new PrepWall();
            g.Exit(wall);
            Check("icewall: unpatched, leaving Ice Wall runs the game's exit, then TinkersSatchel's teleport (what the pad replaces)", wall.Exits == 1 && g.Teleports == 1);

            var handler = typeof(GoFaster).GetMethod(IceWallLaunchPad.Handler, Any);
            IceWallLaunchPad.Patch(h, typeof(object).Assembly, me);
            Check("icewall: a TinkersSatchel without Go-Faster Stripes gets one 'not applied' line and keeps the teleport",
                Logged("Ice Wall launch pad: TinkersSatchel's Go-Faster Stripes isn't there (TinkersSatchel or the game changed?), not applied; the teleport stays"));
            IceWallLaunchPad.Patch(h, me, typeof(object).Assembly);
            Check("icewall: a game without the Ice Wall pillar gets one 'not applied' line, keeps the teleport and patches nothing",
                Logged("Ice Wall launch pad: Artificer's Ice Wall pillar isn't the expected shape (TinkersSatchel or the game changed?), not applied; the teleport stays")
                && Harmony.GetPatchInfo(handler) == null);
            IceWallLaunchPad.Patch(h, me, me);
            Check("icewall: the stand-in prefab isn't set, so the same line (the pillar is looked up before anything is patched)",
                CountLogged("Ice Wall launch pad: Artificer's Ice Wall pillar isn't the expected shape") == 2 && Harmony.GetPatchInfo(handler) == null);

            // The prefix Patch puts on the hook (it needs Unity for the pillar, so it's put on here by hand).
            h.Patch(handler, prefix: new HarmonyMethod(typeof(IceWallLaunchPad).GetMethod("SkipTeleport", BindingFlags.NonPublic | BindingFlags.Static)));
            g.Teleports = 0;
            var wall2 = new PrepWall();
            g.Exit(wall2);
            Check("icewall: with the pad's prefix, leaving Ice Wall runs the game's exit once and skips the teleport", wall2.Exits == 1 && g.Teleports == 0);
            g.Stacks = 0;
            var wall3 = new PrepWall();
            g.Exit(wall3);
            Check("icewall: without Go-Faster Stripes the game's exit still runs once", wall3.Exits == 1 && g.Teleports == 0);
            h.Unpatch(handler, HarmonyPatchType.Prefix, h.Id);
            g.Stacks = 1;

            // ---------- #30 the launch numbers ----------
            Check("icewall: one stack launches at the base speed (scale 1)", IceWallLaunchPad.Scale(1, 1f, 0.5f) == 1f);
            Check("icewall: each stack past the first adds BuffFrac x frac (two stacks: 1.5)", IceWallLaunchPad.Scale(2, 1f, 0.5f) == 1.5f);
            Check("icewall: the launch is capped at double (three stacks: 2, five stacks: 2, not 3)",
                IceWallLaunchPad.Scale(3, 1f, 0.5f) == 2f && IceWallLaunchPad.Scale(5, 1f, 0.5f) == 2f);
            Check("icewall: no stacks, no launch (scale 0)", IceWallLaunchPad.Scale(0, 1f, 0.5f) == 0f);
            bool Near(Vector3 a, Vector3 b) => Math.Abs(a.x - b.x) < 1e-4 && Math.Abs(a.y - b.y) < 1e-4 && Math.Abs(a.z - b.z) < 1e-4;
            Check("icewall: a running body goes 25 m/s up and 15 m/s along where it's running",
                Near(IceWallLaunchPad.Launch(new Vector3(10f, 0f, 0f), new Vector3(0f, 0f, 1f), 1f), new Vector3(15f, 25f, 0f)));
            Check("icewall: a body that's barely moving (under 2 m/s) goes forward along where it faces",
                Near(IceWallLaunchPad.Launch(new Vector3(0.5f, 0f, 0.5f), new Vector3(0f, 0f, 1f), 1f), new Vector3(0f, 25f, 15f)));
            Check("icewall: falling speed doesn't count toward the heading, and the scale multiplies both parts",
                Near(IceWallLaunchPad.Launch(new Vector3(3f, -20f, 4f), Vector3.zero, 2f), new Vector3(18f, 50f, 24f)));
            Check("icewall: a body facing straight up with no speed still goes straight up",
                Near(IceWallLaunchPad.Launch(Vector3.zero, Vector3.up, 1f), new Vector3(0f, 25f, 0f)));
            Check("icewall: fall protection lasts the flight up and down plus 1.5 s (25 m/s up, gravity -30: 3.17 s)",
                Math.Abs(IceWallLaunchPad.Protection(25f, -30f) - (50f / 30f + 1.5f)) < 1e-4);
            Check("icewall: a doubled launch gets protection for its longer flight", IceWallLaunchPad.Protection(50f, -30f) > IceWallLaunchPad.Protection(25f, -30f) + 1.6f);

            // ---------- #29 the survivor boosts ----------
            foreach (var n in SurvivorBoosts.Defs) SkillCatalog.Add(n);
            var player = new CharacterBody();
            var motor = new CharacterMotor();
            T State<T>(T s) where T : EntityStates.EntityState { s.SetBody(player); s.SetMotor(motor); return s; }
            bool Close(float a, double b) => Math.Abs(a - b) < 1e-3;
            SkillDef Def(string n) => SkillCatalog.Named(n);

            var stepBefore = State(new StepBrothers());
            stepBefore.OnEnter();
            motor.rootMotion = Vector3.zero;
            stepBefore.FixedUpdate();
            float dash = motor.rootMotion.x;
            Check("survivors: unpatched, False Son's dash is the same with Go-Faster Stripes (they only get the generic buff, the problem)", Close(dash, 7f * 15f * 0.02f));

            var shape = new Harmony("patchtest.gofaster.shape");
            var savedType = SurvivorBoosts.Table[0].Hooks[0].Type;
            SurvivorBoosts.Table[0].Hooks[0].Type = "RoR2.Projectile.NoSuchExplosion";
            SurvivorBoosts.Patch(shape, me);
            SurvivorBoosts.Table[0].Hooks[0].Type = savedType;
            Check("survivors: a boost whose game code isn't there gets one line, and its skill stays off the handled list (keeps the generic buff) while the rest go on",
                Logged("Go Faster survivor boosts: Railgunner's Concussion Device isn't the expected shape (the game changed?), left with the generic buff")
                && !g.handledSkillDefs.Contains(Def("RailgunnerBodyFireMineConcussive")) && g.handledSkillDefs.Contains(Def("VoidBlinkUp")));
            shape.UnpatchSelf();
            SurvivorBoosts.Patch(shape, typeof(object).Assembly);
            Check("survivors: a game without the entity states gets one 'not applied' line",
                Logged("Go Faster survivor boosts: the game's entity state or character motor isn't the expected shape (the game changed?), not applied; these skills keep the generic buff"));

            GoFasterBoosts.Patch(h, me, me, false, true);
            Check("survivors: every boost patches, with one line naming them all; the 16 skill defs count as handled",
                CountLogged("Go Faster survivor boosts: " + string.Join(", ", SurvivorBoosts.Table.Select(b => b.Name)) + " now get their own boost; 16 skill defs count as handled") == 1
                && SurvivorBoosts.Defs.Count() == 16 && SurvivorBoosts.Defs.All(n => g.handledSkillDefs.Contains(Def(n))));
            Check("survivors: each hook patches the method its state declares, never a shared base method",
                typeof(EntityStates.EntityState).GetMethods(Any | BindingFlags.DeclaredOnly).All(x => Harmony.GetPatchInfo(x) == null)
                && Harmony.GetPatchInfo(typeof(SojournVehicleBase).GetMethod("OnPassengerEnter", Any)) == null
                && Harmony.GetPatchInfo(typeof(DroneLeap).GetMethod("OnEnter", Any)) != null
                && typeof(DroneLeapRepeat).GetMethod("OnEnter", Any | BindingFlags.DeclaredOnly) == null);   // the repeat runs DroneLeap's
            g.Stacks = 1;
            g.buffFrac = 1f;

            // Railgunner, on the host: her own hit from the Concussion mine is scaled, nothing else.
            var her = new CharacterBody();
            var herObject = new object();
            her.healthComponent.body = her;
            her.healthComponent.gameObject = herObject;
            var enemy = new CharacterBody();
            enemy.healthComponent.body = enemy;
            enemy.healthComponent.gameObject = new object();
            var mine = new ProjectileExplosion { Owner = herObject };
            mine.SetIndex(7);
            mine.Targets.Add(her.healthComponent);
            mine.Targets.Add(enemy.healthComponent);
            int others = 0;
            mine.OnModifyBlastAttack += b => others++;
            Vector3 Dealt(CharacterBody b) => BlastAttack.Dealt.Last(d => d.hit == b.healthComponent).force;
            mine.Detonate();
            Check("railgunner: her own push from the mine is 1.5 times at one stack (all of it, the 200 up too)", Near(Dealt(her), new Vector3(0f, 300f, 6000f)));
            Check("railgunner: an enemy in the same blast is pushed as before", Near(Dealt(enemy), new Vector3(0f, 200f, 4000f)));
            Check("railgunner: she gets the game's one-landing fall protection (Drifter's)", her.Buffs.SequenceEqual(new[] { DLC3Content.Buffs.DrifterFallProtection }));
            mine.Detonate();
            Check("railgunner: a second blast adds the callback once, keeps the mine's other listener, and doesn't stack the protection",
                mine.OnModifyBlastAttack.GetInvocationList().Length == 2 && others == 2 && Near(Dealt(her), new Vector3(0f, 300f, 6000f)) && her.Buffs.Count == 1);
            var bolt = new ProjectileExplosion { Owner = herObject };
            bolt.SetIndex(3);
            bolt.Targets.Add(her.healthComponent);
            bolt.Detonate();
            Check("railgunner: another projectile's blast is left alone", bolt.OnModifyBlastAttack == null && Near(Dealt(her), new Vector3(0f, 200f, 4000f)));

            var up = State(new VoidBlinkBase.VoidBlinkUp());
            up.OnEnter();
            var down = State(new VoidBlinkBase.VoidBlinkDown());
            down.OnEnter();
            Check("voidfiend: both Trespass forms blink 1.5 times as fast for the same time (speedCoefficient 25 -> 37.5)",
                Close(up.speedCoefficient, 37.5) && Close(down.speedCoefficient, 37.5) && Close(up.GetVelocity().z, 37.5 * 7));

            var sojourn = new SojournVehicle { Passenger = player };
            sojourn.Enter();
            Check("seeker: Sojourn's start, end and current speed and its velocity are 1.35 times at one stack",
                Close(sojourn.Start, 27 * 1.35) && Close(sojourn.End, 43.5 * 1.35) && Close(sojourn.Current, 27 * 1.35) && Close(sojourn.Velocity.z, 27 * 1.35));
            var reprieve = new ReprieveVehicle { Passenger = player };
            reprieve.Enter();
            Check("seeker: Reprieve is scaled once, after its own override sets its speed (17.5 -> 23.6)",
                Close(reprieve.Start, 17.5 * 1.35) && Close(reprieve.Current, 17.5 * 1.35) && Close(reprieve.Velocity.z, 17.5 * 1.35) && Close(reprieve.End, 43.5 * 1.35));

            var chefRoll = State(new RolyPoly());
            chefRoll.Start();
            Check("chef: the roll's speed multiplier is 1.5 times at one stack (1.33 -> 2.0); the roll lasts as long, so it goes further", Close(chefRoll.Speed, 7 * 1.33 * 1.5));
            motor.velocity = Vector3.zero;
            State(new OilSpillBase()).Bounce(true);
            Check("chef: an Oil Spill bounce goes 1.5 times as far at the same height (flat part only)",
                Near(motor.velocity, new Vector3(0.6f * 3f * 7f * 1.5f, 30f, 0.8f * 3f * 7f * 1.5f)));
            Check("chef: the shared bounce speeds are untouched", OilSpillBase.forwardVelocityBoost == 3f && OilSpillBase.extraUpwardVelocity == 30f);

            var step = State(new StepBrothers());
            step.OnEnter();
            motor.rootMotion = Vector3.zero;
            step.FixedUpdate();
            Check("falseson: Step of the Brothers dashes 1.5 times as far, and the shared speedCoefficient is untouched", Close(motor.rootMotion.x, dash * 1.5) && StepBrothers.speedCoefficient == 15f);
            var aim = State(new MeridiansWillAim());
            aim.OnEnter();
            Check("falseson: Meridian's Will's range is 1.25 times at one stack (52.5 -> 65.6 m)", Close(aim.Range, 52.5 * 1.25));

            motor.velocity = Vector3.zero;
            State(new Repossess()).OnEnter();
            Check("drifter: Repossess leaps 1.5 times as far (flat part) with the same upward speed",
                Near(motor.velocity, new Vector3(0.6f * 5.5f * 7f * 1.5f, 2f, 0.8f * 5.5f * 7f * 1.5f)));
            var tornado = State(new TornadoSlam());
            motor.rootMotion = Vector3.zero;
            tornado.FixedUpdate();
            float spin = (7f + 7.5f) * 0.02f;
            Check("drifter: Tornado Slam travels 1.5 times as far each tick", Close(motor.rootMotion.x, spin * 1.5));
            tornado.SetHitPause(0.1f);
            motor.rootMotion = new Vector3(0.5f, 0f, 0f);
            tornado.FixedUpdate();
            Check("drifter: in hit pause the game sets no travel, and what's there isn't scaled", Close(motor.rootMotion.x, 0.5));
            tornado.SetHitPause(0f);
            motor.disableAirControlUntilCollision = true;
            tornado.FixedUpdate();
            Check("drifter: with air control off (after a knockback) the same", Close(motor.rootMotion.x, 0.5));
            motor.disableAirControlUntilCollision = false;

            motor.velocity = Vector3.zero;
            State(new DroneLeap()).OnEnter();
            var leap = motor.velocity;
            motor.velocity = Vector3.zero;
            State(new DroneLeapRepeat()).OnEnter();
            Check("operator: Ascent Protocol and its repeat leap 1.5 times as far at the same upward speed",
                Near(leap, new Vector3(0f, 9f, (2f * 7f + 9f) * 1.5f)) && Near(motor.velocity, leap));
            var carry = State(new DroneCarry());
            carry.OnEnter();
            var carry2 = State(new DroneCarryRepeat());
            carry2.OnEnter();
            Check("operator: the glide's sideways speed is 1.5 times (1.7 -> 2.55), for both carries", Close(carry.WalkSpeedPenalty, 2.55) && Close(carry2.WalkSpeedPenalty, 2.55));

            motor.velocity = new Vector3(1f, 1f, 1f);
            var remote = State(new Repossess());
            remote.SetAuthority(false);
            remote.OnEnter();
            var remoteTornado = State(new TornadoSlam());
            remoteTornado.SetAuthority(false);
            motor.rootMotion = new Vector3(0.5f, 0f, 0f);
            remoteTornado.FixedUpdate();
            Check("survivors: on a PC that doesn't move the body (no authority), its velocity and travel aren't touched",
                Near(motor.velocity, new Vector3(1f, 1f, 1f)) && Close(motor.rootMotion.x, 0.5));

            g.Stacks = 0;
            var plain = State(new StepBrothers());
            plain.OnEnter();
            motor.rootMotion = Vector3.zero;
            plain.FixedUpdate();
            var plainAim = State(new MeridiansWillAim());
            plainAim.OnEnter();
            Check("survivors: without Go-Faster Stripes nothing changes", Close(motor.rootMotion.x, dash) && Close(plainAim.Range, 52.5));
            g.Stacks = 2;
            var two = State(new MeridiansWillAim());
            two.OnEnter();
            Check("survivors: two stacks give 1 + 1 x 0.25 x 2 = 1.5 times Meridian's Will's range", Close(two.Range, 52.5 * 1.5));
            g.Stacks = 1;
            GoFasterBoosts.Fracs["ChefRollFrac"] = 0f;
            var noRoll = State(new RolyPoly());
            noRoll.Start();
            Check("survivors: a number of 0 in the settings turns that one boost's growth off", Close(noRoll.Speed, 7 * 1.33));
            GoFasterBoosts.Fracs["ChefRollFrac"] = 0.5f;

            var savedCount = GoFasterItem.Count;
            GoFasterItem.Count = _ => throw new InvalidOperationException("stand-in failure");
            bool ran = NoThrow(() => State(new StepBrothers()).OnEnter()) && NoThrow(() => State(new StepBrothers()).OnEnter());
            GoFasterItem.Count = savedCount;
            var after = State(new StepBrothers());
            after.OnEnter();
            motor.rootMotion = Vector3.zero;
            after.FixedUpdate();
            var stillAim = State(new MeridiansWillAim());
            stillAim.OnEnter();
            Check("survivors: a boost that throws stops with one line; the skill still works as the game made it, and the other boosts go on",
                ran && CountLogged("Go Faster survivor boosts: False Son's Step of the Brothers stopped: stand-in failure (said once)") == 1
                && Close(motor.rootMotion.x, dash) && Close(stillAim.Range, 52.5 * 1.25));

            GoFasterReal();
        }

        static void GoFasterReal()
        {
            Real("gofaster real: TinkersSatchel's Go-Faster Stripes", Plugin("TinkersSatchel.dll"), m =>
            {
                var t = m.GetType(GoFasterItem.ItemType);
                Check("gofaster real: GoFaster is an Item<GoFaster> (its instance is the base's static property)",
                    t?.BaseType is Cecil.GenericInstanceType gi && gi.ElementType.Name == "Item`1" && gi.GenericArguments[0].FullName == GoFasterItem.ItemType);
                Check("gofaster real: handledSkillDefs is a public List<SkillDef> field",
                    t?.Fields.Any(f => f.Name == "handledSkillDefs" && f.IsPublic && !f.IsStatic && f.FieldType.FullName == "System.Collections.Generic.List`1<RoR2.Skills.SkillDef>") == true);
                Check("gofaster real: buffFrac is a float property", t?.Properties.Any(p => p.Name == "buffFrac" && p.PropertyType.FullName == "System.Single") == true);
                var activated = Method(t, "CharacterBody_OnSkillActivated");
                Check("gofaster real: the generic buff is skipped for a skill on handledSkillDefs, and counted with GetCountEffective(CharacterBody)",
                    Body(activated).Any(i => i.OpCode.Code == Cil.Code.Ldfld && ((Cecil.FieldReference)i.Operand).Name == "handledSkillDefs")
                    && Calls(activated).Any(c => c.Name == "Contains")
                    && Calls(activated).Any(c => c.Name == "GetCountEffective" && Params(c) == "RoR2.CharacterBody" && c.ReturnType.FullName == "System.Int32"));
                Check("gofaster real: the generic buff is given only on the host (NetworkServer.active)", Calls(activated).Any(c => c.Name == "get_active" && c.DeclaringType.Name == "NetworkServer"));
                var strings = AllTypes(m).SelectMany(x => x.Methods).SelectMany(Body).Where(i => i.OpCode.Code == Cil.Code.Ldstr).Select(i => (string)i.Operand).ToList();
                Check("huntress real: TinkersSatchel looks Huntress up as HuntressBlink and HuntressMiniBlink (old names)",
                    strings.Contains("SkillDefs/HuntressBody/HuntressBlink") && strings.Contains("SkillDefs/HuntressBody/HuntressMiniBlink"));
                var wallHook = Method(t, IceWallLaunchPad.Handler);
                Check("icewall real: the Ice Wall hook takes (orig, self), the names the pad's prefix binds by",
                    wallHook?.Parameters.Select(p => p.Name).SequenceEqual(new[] { "orig", "self" }) == true
                    && wallHook.Parameters[0].ParameterType.FullName == "On.EntityStates.Mage.Weapon.PrepWall/orig_OnExit"
                    && wallHook.Parameters[1].ParameterType.FullName == IceWallLaunchPad.PrepWallType);
                var body = Body(wallHook).ToList();
                int origAt = body.FindIndex(i => (i.Operand as Cecil.MethodReference)?.Name == "Invoke"
                    && ((Cecil.MethodReference)i.Operand).DeclaringType.FullName == "On.EntityStates.Mage.Weapon.PrepWall/orig_OnExit");
                var before = body.Take(Math.Max(0, origAt)).ToList();
                Check("icewall real: before orig(self) the hook only reads where the wall is (getters and vector math, nothing stored), so the prefix running orig alone loses only the teleport",
                    origAt > 0 && body.Count(i => (i.Operand as Cecil.MethodReference)?.Name == "Invoke" && ((Cecil.MethodReference)i.Operand).DeclaringType.Name == "orig_OnExit") == 1
                    && !before.Any(i => i.OpCode.Code == Cil.Code.Stfld || i.OpCode.Code == Cil.Code.Stsfld)
                    && before.Where(i => i.OpCode.Code == Cil.Code.Call || i.OpCode.Code == Cil.Code.Callvirt).Select(i => ((Cecil.MethodReference)i.Operand).Name)
                        .All(n => n.StartsWith("get_") || n.StartsWith("op_")));
                Check("icewall real: the rest is the Go-Faster teleport (counts the item, moves the body)",
                    Calls(wallHook).Any(c => c.Name == "GetCountEffective") && Calls(wallHook).Skip(1).Any(c => c.Name.Contains("Position") || c.Name.Contains("rootMotion") || c.Name.Contains("Teleport")));
            });

            Real("gofaster real: the game's skill catalog and Ice Wall", GameDll("RoR2.dll"), gm =>
            {
                var cat = gm.GetType("RoR2.Skills.SkillCatalog");
                Check("huntress real: SkillCatalog.FindSkillIndex(string) and GetSkillDef(int) are public static",
                    cat?.Methods.Any(x => x.Name == "FindSkillIndex" && x.IsStatic && x.IsPublic && Params(x) == "System.String" && x.ReturnType.FullName == "System.Int32") == true
                    && cat.Methods.Any(x => x.Name == "GetSkillDef" && x.IsStatic && x.IsPublic && Params(x) == "System.Int32" && x.ReturnType.FullName == "RoR2.Skills.SkillDef"));
                Check("huntress real: the catalog's name table is keyed by each skill def's object name (Object.name)",
                    Calls(Method(cat, "SetSkillDefs")).Any(c => c.Name == "get_name" && c.DeclaringType.FullName == "UnityEngine.Object"));

                var prep = gm.GetType(IceWallLaunchPad.PrepWallType);
                Check("icewall real: PrepWall.projectilePrefab is a public static GameObject field",
                    prep?.Fields.Any(f => f.Name == "projectilePrefab" && f.IsStatic && f.IsPublic && f.FieldType.FullName == "UnityEngine.GameObject") == true);
                Check("icewall real: the wall walker's pillar is its firePillarPrefab GameObject field",
                    gm.GetType(IceWallLaunchPad.WalkerType)?.Fields.Any(f => f.Name == "firePillarPrefab" && f.FieldType.FullName == "UnityEngine.GameObject") == true);
                Check("icewall real: ProjectileController.owner is a GameObject field",
                    gm.GetType("RoR2.Projectile.ProjectileController")?.Fields.Any(f => f.Name == "owner" && f.FieldType.FullName == "UnityEngine.GameObject") == true);

                var body = gm.GetType("RoR2.CharacterBody");
                bool Prop(Cecil.TypeDefinition ty, string n, string type = null) => ty?.Properties.Any(p => p.Name == n && (type == null || p.PropertyType.FullName == type)) == true;
                bool Field(Cecil.TypeDefinition ty, string n, string type = null) => ty?.Fields.Any(f => f.Name == n && (type == null || f.FieldType.FullName == type)) == true;
                Check("icewall real: CharacterBody.readOnlyInstancesList is a static field", body?.Fields.Any(f => f.Name == "readOnlyInstancesList" && f.IsStatic) == true);
                Check("icewall real: CharacterBody has footPosition, teamComponent, characterMotor and characterDirection properties",
                    Prop(body, "footPosition", "UnityEngine.Vector3") && Prop(body, "teamComponent", "RoR2.TeamComponent") && Prop(body, "characterMotor", "RoR2.CharacterMotor")
                    && Prop(body, "characterDirection", "RoR2.CharacterDirection"));
                Check("icewall real: CharacterBody.AddTimedBuff(BuffDef, float) exists", body?.Methods.Any(x => x.Name == "AddTimedBuff" && Params(x) == "RoR2.BuffDef,System.Single") == true);
                Check("icewall real: TeamComponent.teamIndex is a property and TeamIndex.Player is 1",
                    Prop(gm.GetType("RoR2.TeamComponent"), "teamIndex", "RoR2.TeamIndex")
                    && Convert.ToInt32(gm.GetType("RoR2.TeamIndex")?.Fields.FirstOrDefault(f => f.Name == "Player")?.Constant ?? -1) == 1);
                var motorType = gm.GetType("RoR2.CharacterMotor");
                Check("icewall real: CharacterMotor has hasEffectiveAuthority, a Vector3 velocity field and a bool disableAirControlUntilCollision field",
                    Prop(motorType, "hasEffectiveAuthority", "System.Boolean") && Field(motorType, "velocity", "UnityEngine.Vector3") && Field(motorType, "disableAirControlUntilCollision", "System.Boolean"));
                Check("icewall real: CharacterMotor is a KinematicCharacterController BaseCharacterController (where Motor is)",
                    motorType?.BaseType?.FullName == "RoR2.BaseCharacterController" || motorType?.BaseType?.FullName == "KinematicCharacterController.BaseCharacterController"
                    || motorType?.BaseType?.Resolve()?.BaseType?.FullName == "KinematicCharacterController.BaseCharacterController");
                Check("icewall real: CharacterDirection.forward is a Vector3 property", Prop(gm.GetType("RoR2.CharacterDirection"), "forward", "UnityEngine.Vector3"));
                var junk = gm.GetType("RoR2.JunkContent")?.NestedTypes.FirstOrDefault(x => x.Name == "Buffs");
                Check("icewall real: JunkContent.Buffs.IgnoreFallDamage is a static BuffDef field",
                    junk?.Fields.Any(f => f.Name == "IgnoreFallDamage" && f.IsStatic && f.FieldType.FullName == "RoR2.BuffDef") == true);
                var jump = gm.GetType("RoR2.JumpVolume")?.Methods.SelectMany(x => Body(x)).ToList() ?? new System.Collections.Generic.List<Cil.Instruction>();
                Check("icewall real: the game's own jump pad does the same three things: IgnoreFallDamage, air control off-until-collision, ForceUnground",
                    jump.Any(i => (i.Operand as Cecil.FieldReference)?.Name == "IgnoreFallDamage")
                    && jump.Any(i => i.OpCode.Code == Cil.Code.Stfld && ((Cecil.FieldReference)i.Operand).Name == "disableAirControlUntilCollision")
                    && jump.Any(i => (i.Operand as Cecil.MethodReference)?.Name == "ForceUnground"));
            });

            Real("gofaster real: the survivor boosts' game code", GameDll("RoR2.dll"), gm =>
            {
                Cecil.TypeDefinition T(string n) => gm.GetType(n.Replace('+', '/')) ?? AllTypes(gm).FirstOrDefault(x => x.FullName == n.Replace('+', '/'));
                Cecil.MethodDefinition M(string type, string name) => T(type)?.Methods.SingleOrDefault(x => x.Name == name);
                int Count(Cecil.MethodDefinition md, Cil.Code code, string member) => Body(md).Count(i => i.OpCode.Code == code && (i.Operand as Cecil.MemberReference)?.Name == member);
                bool Reads(Cecil.MethodDefinition md, string member) => Body(md).Any(i => (i.OpCode.Code == Cil.Code.Ldfld || i.OpCode.Code == Cil.Code.Ldsfld) && (i.Operand as Cecil.MemberReference)?.Name == member);
                bool Writes(Cecil.MethodDefinition md, string member) => Body(md).Any(i => (i.OpCode.Code == Cil.Code.Stfld || i.OpCode.Code == Cil.Code.Stsfld) && (i.Operand as Cecil.MemberReference)?.Name == member);
                bool InstanceFloat(string type, string field) => T(type)?.Fields.Any(f => f.Name == field && !f.IsStatic && f.FieldType.FullName == "System.Single") == true;

                Check("survivors real: each hook's type declares exactly one method of that name (the patch's rule)",
                    SurvivorBoosts.Table.SelectMany(b => b.Hooks).All(k => T(k.Type)?.Methods.Count(x => x.Name == k.Method) == 1));
                var state = T("EntityStates.EntityState");
                Check("survivors real: EntityState has characterBody, characterMotor, characterDirection and isAuthority properties, BaseState a moveSpeedStat float",
                    new[] { "characterBody", "characterMotor", "characterDirection", "isAuthority" }.All(n => state?.Properties.Any(p => p.Name == n) == true)
                    && InstanceFloat("EntityStates.BaseState", "moveSpeedStat"));
                Check("survivors real: CharacterMotor.rootMotion is a Vector3 field", T("RoR2.CharacterMotor")?.Fields.Any(f => f.Name == "rootMotion" && f.FieldType.FullName == "UnityEngine.Vector3") == true);

                // Railgunner
                var perform = M("RoR2.Projectile.ProjectileExplosion", "PerformDamage");
                var pl = Body(perform).ToList();
                int modify = pl.FindIndex(i => (i.Operand as Cecil.FieldReference)?.Name == "OnModifyBlastAttack");
                int fire = pl.FindIndex(i => (i.Operand as Cecil.MethodReference)?.Name == "Fire" && ((Cecil.MethodReference)i.Operand).DeclaringType.Name == "BlastAttack");
                Check("railgunner real: ProjectileExplosion.PerformDamage runs OnModifyBlastAttack on the blast before firing it", modify >= 0 && fire > modify);
                var hits = Body(M("RoR2.BlastAttack", "HandleHits")).ToList();
                int cb = hits.FindIndex(i => (i.Operand as Cecil.FieldReference)?.Name == "modifyOutgoingBlastInfoCallback");
                int deal = hits.FindIndex(i => (i.Operand as Cecil.MethodReference)?.Name == "PerformDamageServer");
                Check("railgunner real: BlastAttack.HandleHits hands each hit to modifyOutgoingBlastInfoCallback before dealing it", cb >= 0 && deal > cb);
                var cbType = T("RoR2.BlastAttack")?.NestedTypes.FirstOrDefault(x => x.Name == "ModifyBlastInfoCallback");
                var invoke = cbType?.Methods.FirstOrDefault(x => x.Name == "Invoke");
                Check("railgunner real: the callback is (ref BlastAttackDamageInfo, HitPoint)",
                    invoke != null && invoke.Parameters.Count == 2 && invoke.Parameters[0].ParameterType.IsByReference
                    && invoke.Parameters[0].ParameterType.GetElementType().Name == "BlastAttackDamageInfo" && invoke.Parameters[1].ParameterType.Name == "HitPoint");
                var info = T("RoR2.BlastAttack")?.NestedTypes.FirstOrDefault(x => x.Name == "BlastAttackDamageInfo");
                Check("railgunner real: a hit's info has attacker (GameObject), force (Vector3) and hitHealthComponent",
                    info?.Fields.Any(f => f.Name == "attacker" && f.FieldType.FullName == "UnityEngine.GameObject") == true
                    && info.Fields.Any(f => f.Name == "force" && f.FieldType.FullName == "UnityEngine.Vector3")
                    && info.Fields.Any(f => f.Name == "hitHealthComponent" && f.FieldType.FullName == "RoR2.HealthComponent"));
                Check("railgunner real: HealthComponent.body is a CharacterBody field", T("RoR2.HealthComponent")?.Fields.Any(f => f.Name == "body" && f.FieldType.FullName == "RoR2.CharacterBody") == true);
                Check("railgunner real: the mine is told apart by ProjectileController.catalogIndex and ProjectileCatalog.FindProjectileIndex(string)",
                    T("RoR2.Projectile.ProjectileController")?.Fields.Any(f => f.Name == "catalogIndex" && f.FieldType.FullName == "System.Int32") == true
                    && M("RoR2.ProjectileCatalog", "FindProjectileIndex")?.IsStatic == true
                    && T("RoR2.Projectile.ProjectileExplosion")?.Fields.Any(f => f.Name == "projectileController") == true);
                var landed = M("RoR2.GlobalEventManager", "OnCharacterHitGroundServer");
                Check("railgunner real: landing removes DrifterFallProtection on the host (so the protection lasts one landing)",
                    Reads(landed, "DrifterFallProtection") && Calls(landed).Any(c => c.Name == "RemoveBuff"));
                var bodyT = T("RoR2.CharacterBody");
                Check("railgunner real: CharacterBody.HasBuff(BuffDef) and AddBuff(BuffDef) exist",
                    bodyT?.Methods.Any(x => x.Name == "HasBuff" && Params(x) == "RoR2.BuffDef") == true && bodyT.Methods.Any(x => x.Name == "AddBuff" && Params(x) == "RoR2.BuffDef"));

                // Void Fiend
                var blinkT = T("EntityStates.VoidSurvivor.VoidBlinkBase");
                Check("voidfiend real: both Trespass forms are VoidBlinkBase with nothing of their own",
                    new[] { "VoidBlinkUp", "VoidBlinkDown" }.All(n => blinkT?.NestedTypes.FirstOrDefault(x => x.Name == n)?.Methods.All(x => x.IsConstructor) == true));
                Check("voidfiend real: speedCoefficient is this state's float, read for the velocity, which each tick sets",
                    InstanceFloat("EntityStates.VoidSurvivor.VoidBlinkBase", "speedCoefficient") && Reads(M("EntityStates.VoidSurvivor.VoidBlinkBase", "GetVelocity"), "speedCoefficient")
                    && Calls(M("EntityStates.VoidSurvivor.VoidBlinkBase", "FixedUpdate")).Any(c => c.Name == "GetVelocity") && Writes(M("EntityStates.VoidSurvivor.VoidBlinkBase", "FixedUpdate"), "velocity"));

                // Seeker
                Check("seeker real: Sojourn's and Reprieve's vehicles each override OnPassengerEnter and call the base first",
                    new[] { "RoR2.SojournVehicle", "RoR2.ReprieveVehicle" }.All(n => Calls(M(n, "OnPassengerEnter")).FirstOrDefault()?.DeclaringType.Name == "SojournVehicleBase")
                    && T("RoR2.ReprieveVehicle")?.BaseType?.Name == "SojournVehicleBase" && T("RoR2.SojournVehicle")?.BaseType?.Name == "SojournVehicleBase");
                Check("seeker real: the vehicle's speeds are its own floats and it holds its rigidbody and passenger body",
                    new[] { "startingSpeed", "trueEndSpeed", "currentSpeed" }.All(f => InstanceFloat("RoR2.SojournVehicleBase", f))
                    && T("RoR2.SojournVehicleBase").Fields.Any(f => f.Name == "vehicleRigidbody" && f.FieldType.FullName == "UnityEngine.Rigidbody")
                    && T("RoR2.SojournVehicleBase").Fields.Any(f => f.Name == "characterBody" && f.FieldType.FullName == "RoR2.CharacterBody"));
                Check("seeker real: Reprieve's override sets its own starting speed and velocity after the base", Writes(M("RoR2.ReprieveVehicle", "OnPassengerEnter"), "startingSpeed")
                    && Calls(M("RoR2.ReprieveVehicle", "OnPassengerEnter")).Any(c => c.Name == "set_velocity"));

                // CHEF
                var roly = T("EntityStates.Chef.RolyPoly");
                Check("chef real: only StartRolyPoly sets the roll's speedMultiplierTemp, and the roll's velocity reads it",
                    roly?.Methods.Where(x => Writes(x, "speedMultiplierTemp")).Select(x => x.Name).SequenceEqual(new[] { "StartRolyPoly" }) == true
                    && Reads(M("EntityStates.Chef.RolyPoly", "GetIdealVelocity"), "speedMultiplierTemp") && InstanceFloat("EntityStates.Chef.RolyPoly", "speedMultiplierTemp"));
                var bounce = M("EntityStates.Chef.OilSpillBase", "PerformBounce");
                Check("chef real: an Oil Spill bounce sets velocity from up x height plus flat x forward speed x moveSpeedStat",
                    Params(bounce) == "UnityEngine.Vector3,System.Boolean" && Count(bounce, Cil.Code.Stfld, "velocity") == 2
                    && Reads(bounce, "forwardVelocity") && Reads(bounce, "upwardVelocity") && Reads(bounce, "moveSpeedStat"));

                // False Son
                var stepT = T("EntityStates.FalseSon.StepBrothers");
                Check("falseson real: in Step of the Brothers only FixedUpdate reads moveSpeedStat (once, for the dash)",
                    stepT?.Methods.Where(x => Reads(x, "moveSpeedStat")).Select(x => x.Name).SequenceEqual(new[] { "FixedUpdate" }) == true
                    && Count(M("EntityStates.FalseSon.StepBrothers", "FixedUpdate"), Cil.Code.Ldfld, "moveSpeedStat") == 1
                    && Writes(M("EntityStates.FalseSon.StepBrothers", "FixedUpdate"), "rootMotion"));
                Check("falseson real: Step's speedCoefficient is shared (static), so it's left alone", stepT?.Fields.Any(f => f.Name == "speedCoefficient" && f.IsStatic) == true);
                var meridian = M("EntityStates.FalseSon.MeridiansWillAim", "OnEnter");
                Check("falseson real: Meridian's Will's range is this state's maxDistanceForIndicator + speedModifier x moveSpeedStat, set in OnEnter",
                    InstanceFloat("EntityStates.FalseSon.MeridiansWillAim", "maxDistanceForIndicator") && InstanceFloat("EntityStates.FalseSon.MeridiansWillAim", "speedModifier")
                    && Writes(meridian, "maxDistanceForIndicator") && Reads(meridian, "speedModifier") && Reads(meridian, "moveSpeedStat"));

                // Drifter
                Check("drifter real: Repossess's OnEnter sets the motor's velocity once", Count(M("EntityStates.Drifter.Repossess", "OnEnter"), Cil.Code.Stfld, "velocity") == 1);
                var spin = M("EntityStates.Drifter.TornadoSlam", "FixedUpdate");
                Check("drifter real: Tornado Slam sets rootMotion once a tick from GetIdealVelocity, under hit pause and air control checks",
                    Count(spin, Cil.Code.Stfld, "rootMotion") == 1 && Calls(spin).Any(c => c.Name == "GetIdealVelocity") && Calls(spin).Any(c => c.Name == "get_authorityInHitPause")
                    && Reads(spin, "disableAirControlUntilCollision"));
                Check("drifter real: the same GetIdealVelocity pushes enemies (ModifyOverlapInfo), which is why only the travel is scaled",
                    Calls(M("EntityStates.Drifter.TornadoSlam", "ModifyOverlapInfo")).Any(c => c.Name == "GetIdealVelocity"));
                Check("drifter real: Tornado Slam is a BasicMeleeAttack, whose authorityInHitPause is a bool property",
                    T("EntityStates.Drifter.TornadoSlam")?.BaseType?.Name == "BasicMeleeAttack"
                    && T("EntityStates.BasicMeleeAttack")?.Properties.Any(p => p.Name == "authorityInHitPause" && p.PropertyType.FullName == "System.Boolean") == true);

                // Operator
                Check("operator real: DroneLeapRepeat only overrides BeginCarryAuthority, so it runs DroneLeap's OnEnter",
                    T("EntityStates.DroneTech.DroneLeapRepeat")?.Methods.Where(x => !x.IsConstructor).Select(x => x.Name).SequenceEqual(new[] { "BeginCarryAuthority" }) == true
                    && T("EntityStates.DroneTech.DroneLeapRepeat").BaseType?.Name == "DroneLeap");
                Check("operator real: DroneLeap's OnEnter sets the motor's velocity once", Count(M("EntityStates.DroneTech.DroneLeap", "OnEnter"), Cil.Code.Stfld, "velocity") == 1);
                Check("operator real: DroneCarryRepeat is DroneCarry with nothing of its own, and movementSpeedMultiplier is this state's float",
                    T("EntityStates.DroneTech.DroneCarryRepeat")?.Methods.All(x => x.IsConstructor) == true && T("EntityStates.DroneTech.DroneCarryRepeat").BaseType?.Name == "DroneCarry"
                    && InstanceFloat("EntityStates.DroneTech.DroneCarry", "movementSpeedMultiplier"));
            });

            Real("gofaster real: KinematicCharacterController", GameDll("KinematicCharacterController.dll"), km =>
            {
                var baseType = km.GetType("KinematicCharacterController.BaseCharacterController");
                Check("icewall real: BaseCharacterController.Motor is a public KinematicCharacterMotor property",
                    baseType?.Properties.Any(p => p.Name == "Motor" && p.GetMethod?.IsPublic == true && p.PropertyType.FullName == "KinematicCharacterController.KinematicCharacterMotor") == true);
                var unground = km.GetType("KinematicCharacterController.KinematicCharacterMotor")?.Methods.FirstOrDefault(x => x.Name == "ForceUnground");
                Check("icewall real: KinematicCharacterMotor.ForceUnground's parameters all have defaults (the pad calls it with them)",
                    unground != null && unground.Parameters.All(p => p.HasDefault));
            });

            Real2("gofaster real: Unity physics", GameDll("UnityEngine.PhysicsModule.dll"), GameDll("UnityEngine.CoreModule.dll"), (pm, cm) =>
            {
                Check("icewall real: Physics.gravity is a static Vector3 property and Collider.bounds a Bounds property",
                    pm.GetType("UnityEngine.Physics")?.Properties.Any(p => p.Name == "gravity" && p.GetMethod?.IsStatic == true && p.PropertyType.FullName == "UnityEngine.Vector3") == true
                    && pm.GetType("UnityEngine.Collider")?.Properties.Any(p => p.Name == "bounds" && p.PropertyType.FullName == "UnityEngine.Bounds") == true);
            });

            var catalog = managed == null ? null : Path.GetFullPath(Path.Combine(managed, @"..\StreamingAssets\aa\catalog.json"));
            if (catalog == null || !File.Exists(catalog)) Skip("gofaster real: the game's asset catalog: file not found");
            else
            {
                var text = File.ReadAllText(catalog);
                var names = GoFasterBoosts.HuntressDefs.Concat(SurvivorBoosts.Defs).ToList();
                var missing = names.Where(n => !text.Contains("/" + n + ".asset")).ToList();
                foreach (var n in missing) Console.WriteLine("      not in the asset catalog: " + n);
                Check($"gofaster real: all {names.Count} skill def names (Huntress's two and the survivor boosts') are assets in the game's catalog", missing.Count == 0);
                Check("huntress real: the old names TinkersSatchel uses are not", !text.Contains("/HuntressBlink.asset") && !text.Contains("/HuntressMiniBlink.asset"));
            }
        }
    }
}
