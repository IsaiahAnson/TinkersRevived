// Mode "intent": items that don't work the way TinkersSatchel's author meant, made to. #26 Nautilus Protocol's self-hit takes
// exactly the 50% of the drone's maximum health its text gives; #27 Commando's Phase Round starts Pinball Wizard's bullet
// bounces from its first hit. Each runs on the stand-ins in IntentStandIns.cs, then every member and asset the two rely on
// is tied to the real TinkersSatchel.dll, its English text, RoR2.dll and the game's asset catalog.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RoR2;
using RoR2.Projectile;
using ThinkInvisible.TinkersSatchel;
using TinkersSatchelUnofficialPatch;
using UnityEngine;
using Cecil = Mono.Cecil;
using Cil = Mono.Cecil.Cil;

namespace PatchTest
{
    public static partial class Program
    {
        static void Intent()
        {
            var me = typeof(Program).Assembly;
            var other = typeof(string).Assembly;
            NautilusIntent(me, other);
            PinballIntent(me, other);
            IntentSettings();
            IntentReal();
        }

        // ---------- #26 Nautilus Protocol: exactly 50% ----------

        static void NautilusIntent(Assembly me, Assembly other)
        {
            var h = new Harmony("patchtest.intent.nautilus");
            var det = typeof(NautilusTrackerComponent).GetMethod(NautilusExactSelfHit.Method);
            var drone = new CharacterBody();
            var health = drone.healthComponent;
            health.fullCombinedHealth = 300f;
            var tracker = new NautilusTrackerComponent { body = drone };
            tracker.Detonate();
            var first = health.Taken.Last();
            Check("nautilus: unpatched, the drone hits itself for its whole full health (300) with no bypass flag, leaving friendly fire and the damage sum to cut it (the problem)",
                first.damage == 300f && first.damageType.damageTypeExtended == DamageTypeExtended.Generic && tracker.Blasts.SequenceEqual(new[] { 150f }));

            var take = typeof(HealthComponent).GetMethod("TakeDamage");
            var dmg = typeof(DamageInfo).GetField("damage");
            CodeInstruction Ld(float f) => new CodeInstruction(OpCodes.Ldc_R4, f);
            CodeInstruction Mul() => new CodeInstruction(OpCodes.Mul);
            CodeInstruction Store() => new CodeInstruction(OpCodes.Stfld, dmg);
            CodeInstruction Take() => new CodeInstruction(OpCodes.Callvirt, take);
            string Fit(params CodeInstruction[] code) => NautilusExactSelfHit.Misfit(code.ToList(), out _, out _);
            Check("nautilus: a detonation with no TakeDamage call is refused", Fit(Ld(2f), Mul(), Store()) == "the detonation calls TakeDamage 0 times, expected 1");
            Check("nautilus: one with two TakeDamage calls is refused", Fit(Ld(2f), Mul(), Store(), Take(), Take()) == "the detonation calls TakeDamage 2 times, expected 1");
            Check("nautilus: one that sets two hits' damage is refused", Fit(Ld(2f), Mul(), Store(), Store(), Take()) == "the detonation sets a hit's damage 2 times, expected 1");
            Check("nautilus: a self-hit that isn't value x 2 is refused", Fit(Ld(3f), Mul(), Store(), Take()) == "the detonation doesn't set the self-hit's damage as a value x 2 before the hit");
            Check("nautilus: ...nor one set after the hit", Fit(Take(), Ld(2f), Mul(), Store()) == "the detonation doesn't set the self-hit's damage as a value x 2 before the hit");
            Check("nautilus: the 6.0.1 shape is found where it is",
                NautilusExactSelfHit.Misfit(new List<CodeInstruction> { new CodeInstruction(OpCodes.Ldloc_0), Ld(2f), Mul(), Store(), Take() }, out int factor, out int call) == null
                && factor == 1 && call == 4);

            NautilusExactSelfHit.Patch(h, other, me);
            Check("nautilus: a TinkersSatchel without the tracker gets one 'not applied' line and nothing is patched",
                CountLogged("Nautilus exact self-hit: Nautilus Protocol's detonation isn't there (TinkersSatchel changed?), not applied") == 1 && !HasPatch(det));
            const string noFlag = "the game's damage info has no BypassDamageCalculations flag or isn't the expected shape (the game changed?)";
            Check("nautilus: a game without the bypass flag is refused", NautilusExactSelfHit.Resolve(other) == noFlag);
            NautilusExactSelfHit.Patch(h, me, other);
            Check("nautilus: ...with its own line, and nothing is patched", CountLogged("Nautilus exact self-hit: " + noFlag + ", not applied") == 1 && !HasPatch(det));
            Check("nautilus: the 1.5.1-shaped members are found (TakeDamage(DamageInfo), the float damage, the damage type struct and its flag)",
                NautilusExactSelfHit.Resolve(me) == null);

            NautilusExactSelfHit.Patch(h, me, me);
            Check("nautilus: patched, with one line", HasPatch(det)
                && CountLogged("Nautilus exact self-hit: a Nautilus Protocol detonation takes exactly 50% of the drone's full health, without the drone's own damage items and debuffs") == 1);
            tracker.detCooldown = 0f;
            int exact = NautilusExactSelfHit.Exact, taken = health.Taken.Count;
            tracker.Detonate();
            var hit = health.Taken.Last();
            Check("nautilus: patched, the drone takes half its full health (150) in one hit flagged BypassDamageCalculations, so friendly fire and the damage sum leave it as is",
                health.Taken.Count == taken + 1 && hit.damage == 150f && hit.damageType.damageTypeExtended == DamageTypeExtended.BypassDamageCalculations
                && NautilusExactSelfHit.Exact == exact + 1);
            Check("nautilus: the hit keeps TinkersSatchel's damage type (66) and the blast is the same half x detDamage as before",
                hit.damageType.damageType == 66u && tracker.Blasts.SequenceEqual(new[] { 150f, 150f }));
            tracker.Detonate();
            Check("nautilus: the cooldown still holds the next ping back", health.Taken.Count == taken + 1 && tracker.Blasts.Count == 2);

            var tagged = new DamageInfo { damage = 10f, damageType = new DamageTypeCombo { damageTypeExtended = DamageTypeExtended.Taunt } };
            NautilusExactSelfHit.SelfHit(health, tagged);
            Check("nautilus: flags already on the hit are kept", health.Taken.Last() == tagged && tagged.damage == 10f
                && tagged.damageType.damageTypeExtended == (DamageTypeExtended.Taunt | DamageTypeExtended.BypassDamageCalculations));
            var stopped = typeof(NautilusExactSelfHit).GetField("stopped", Any);
            stopped.SetValue(null, true);
            int fallbacks = NautilusExactSelfHit.Fallbacks;
            var plain = new DamageInfo { damage = 150f };
            NautilusExactSelfHit.SelfHit(health, plain);
            Check("nautilus: once stopped, the hit goes in as TinkersSatchel wrote it (the half doubled back to 300, no flag)",
                health.Taken.Last() == plain && plain.damage == 300f && plain.damageType.damageTypeExtended == DamageTypeExtended.Generic
                && NautilusExactSelfHit.Fallbacks == fallbacks + 1);
            stopped.SetValue(null, false);
            bool threw = false;
            try { NautilusExactSelfHit.SelfHit(null, new DamageInfo { damage = 1f }); }
            catch (NullReferenceException) { threw = true; }
            Check("nautilus: a missing health component throws NullReferenceException, as TinkersSatchel's own call does", threw);
            h.UnpatchSelf();
        }

        // ---------- #27 Pinball Wizard on Phase Round ----------

        static void PinballIntent(Assembly me, Assembly other)
        {
            var h = new Harmony("patchtest.intent.pinball");
            var start = typeof(ProjectileOverlapAttack).GetMethod("Start", Any);
            Pinball.instance = null;
            bool server = true;
            PinballPhaseRound.ServerActive = () => server;
            PinballPhaseRound.Patch(h, me, me);
            Check("pinball: with Pinball Wizard not set up, one 'not applied' line and nothing is patched",
                CountLogged("Pinball Wizard on Phase Round: Pinball Wizard isn't there or isn't set up (TinkersSatchel changed?), not applied") == 1 && !HasPatch(start));
            var pin = Pinball.instance = new Pinball { Stacks = 1 };
            Check("pinball: a game without the piercing projectile or bullets is refused",
                PinballPhaseRound.Resolve(me, other) == "the game's attacks aren't the expected shape (the game changed?)");
            Check("pinball: the 1.5.1-shaped members are found (the round's attack and hit event, the bullet's fields and ProcessHitList, Pinball's set, blacklist and count)",
                PinballPhaseRound.Resolve(me, me) == null);

            var bodies = new Dictionary<object, CharacterBody>();
            PinballPhaseRound.NameOf = c => ((ProjectileOverlapAttack)c).Name;
            PinballPhaseRound.PositionOf = c => ((ProjectileOverlapAttack)c).Position;
            PinballPhaseRound.ForwardOf = c => ((ProjectileOverlapAttack)c).Forward;
            PinballPhaseRound.BodyOf = o => bodies.TryGetValue(o, out var b) ? b : null;
            PinballPhaseRound.Listen = (c, a) => ((ProjectileOverlapAttack)c).Listeners.Add(a);
            PinballPhaseRound.Patch(h, me, me);
            Check("pinball: patched on the piercing projectile's Start, with one line", HasPatch(start)
                && CountLogged("Pinball Wizard on Phase Round: the first enemy each Phase Round passes through starts Pinball Wizard's bullet bounces, in place of its melee roll") == 1);

            var commando = new object();
            bodies[commando] = new CharacterBody();
            var spark = new object();
            ProjectileOverlapAttack Fire(string name = "FMJRamping(Clone)", object shooter = null)
            {
                var r = new ProjectileOverlapAttack { Name = name, Position = new Vector3(1f, 2f, 3f), Forward = new Vector3(0f, 0f, 1f), impactEffect = spark };
                var a = r.Template;
                a.attacker = shooter ?? commando;
                a.inflictor = r;
                a.damage = 30f;
                a.isCrit = true;
                a.procCoefficient = 0.75f;
                a.procChainMask = new ProcChainMask { mask = 5u };
                a.damageType = new DamageTypeCombo { damageType = 32u, damageTypeExtended = DamageTypeExtended.Taunt };
                a.damageColorIndex = DamageColorIndex.Item;
                r.Begin();
                return r;
            }

            var processed = BulletAttack.Processed;
            int armed = PinballPhaseRound.Armed, chains = PinballPhaseRound.Chains;
            var round = Fire();
            Check("pinball: a Phase Round started on the host is armed: its attack is in Pinball's melee set (no melee roll) and it listens for its first hit",
                pin.Rolled(round.Attack) && round.Listeners.Count == 1 && PinballPhaseRound.Armed == armed + 1 && processed.Count == 0);
            round.Hit();
            var b = processed.Count == 1 ? processed[0].bullet : null;
            Check("pinball: its first hit hands Pinball one bullet with no hits of its own, ending at the round, with nothing ignored",
                processed.Count == 1 && processed[0].hits == 0 && processed[0].end == round.Position && processed[0].ignored == 0 && PinballPhaseRound.Chains == chains + 1);
            Check("pinball: the bullet is the round's: Commando as owner, the round as weapon, its damage, crit, proc chain and coefficient, damage type and colour",
                b != null && b.owner == commando && b.weapon == round && b.damage == 30f && b.isCrit && b.procChainMask.mask == 5u && b.procCoefficient == 0.75f
                && b.damageType.damageType == 32u && b.damageType.damageTypeExtended == DamageTypeExtended.Taunt && b.damageColorIndex == DamageColorIndex.Item);
            Check("pinball: ...with the round's hit spark, no falloff, no tracer, the game's 200 m reach, from the round along its heading",
                b != null && b.hitEffectPrefab == spark && b.falloffModel == BulletAttack.FalloffModel.None && b.tracerEffectPrefab == null && b.maxDistance == 200f
                && b.origin == round.Position && b.aimVector == round.Forward);
            round.Hit();
            Check("pinball: only the first hit starts bounces (the round pierces on)", processed.Count == 1);

            pin.Stacks = 0;
            var without = Fire();
            without.Hit();
            Check("pinball: a round whose owner has no Pinball Wizard is armed, but its hit starts nothing", without.Listeners.Count == 1 && processed.Count == 1);
            pin.Stacks = 2;
            var orphan = Fire(shooter: new object());
            orphan.Hit();
            Check("pinball: ...nor does one whose owner has no body", processed.Count == 1);

            server = false;
            int rolled = pin.RolledCount;
            var client = Fire();
            Check("pinball: on a client nothing is armed (the round's hits run on the host)", client.Listeners.Count == 0 && pin.RolledCount == rolled && !pin.Rolled(client.Attack));
            server = true;
            var knife = Fire("Bandit2KnifeProjectile(Clone)");
            Check("pinball: another projectile is left alone", knife.Listeners.Count == 0 && !pin.Rolled(knife.Attack));
            pin.projectileNameBlacklist.Add("FMJRamping(Clone)");
            var listed = Fire();
            Check("pinball: a Phase Round on Pinball Wizard's blacklist is left alone", listed.Listeners.Count == 0 && !pin.Rolled(listed.Attack));
            pin.projectileNameBlacklist.Clear();

            var late = Fire();
            BulletAttack.Throw = true;
            var broken = Fire();
            broken.Hit();
            Check("pinball: when the bullet step throws, one 'stopped' line (said once)",
                CountLogged("Pinball Wizard on Phase Round: stopped: stand-in failure (said once); Phase Round works as before") == 1);
            BulletAttack.Throw = false;
            late.Hit();
            var after = Fire();
            Check("pinball: once stopped, armed rounds start nothing and new rounds aren't armed", processed.Count == 1 && after.Listeners.Count == 0);
            h.UnpatchSelf();
            PinballPhaseRound.ServerActive = null;
            PinballPhaseRound.NameOf = null;
            PinballPhaseRound.PositionOf = PinballPhaseRound.ForwardOf = null;
            PinballPhaseRound.BodyOf = null;
            PinballPhaseRound.Listen = null;
        }

        // ---------- the two settings ----------

        static void IntentSettings()
        {
            var gaps = Settings.All.Where(e => e.section == Settings.Gaps).Select(e => e.key + "=" + e.value).ToList();
            Check("intent: both changes are in section 5 (Unfinished item parts), on by default, after the broken drone effects",
                gaps.SkipWhile(k => k != "BrokenDroneEffects=True").Skip(1).SequenceEqual(new[] { "NautilusExactSelfHit=True", "PinballPhaseRound=True" }));
            Check("intent: both say they matter on the host only",
                Settings.All.Where(e => e.key == "NautilusExactSelfHit" || e.key == "PinballPhaseRound").Count(e => e.description.Contains("Host only")) == 2);
            var d = Settings.Defaults();
            var csOn = CompatShieldState.From(FakeCompatShield(true, true, true, true, true, true), true);
            var plan = Plan.For(d, csOn);
            Check("intent: CompatShield has neither, so the plan keeps both with all of CompatShield on", d.NautilusExactSelfHit && d.PinballPhaseRound && plan.NautilusExactSelfHit && plan.PinballPhaseRound);
            var off = Plan.For(new Settings { NautilusExactSelfHit = false, PinballPhaseRound = false }, csOn);
            Check("intent: turned off, they stay off", !off.NautilusExactSelfHit && !off.PinballPhaseRound);
            Check("intent: the summary line lists both", d.Summary().Contains("NautilusExactSelfHit=True") && d.Summary().Contains("PinballPhaseRound=True"));
        }

        // ---------- the real DLLs ----------

        static int LocalOf(Cil.Instruction i) => i.Operand is Cil.VariableDefinition v ? v.Index
            : i.OpCode.Name.Length == 7 && char.IsDigit(i.OpCode.Name[6]) ? i.OpCode.Name[6] - '0' : -1;

        static string FieldType(Cecil.TypeDefinition t, string name, bool publicOnly = true)
        {
            var f = t?.Fields.FirstOrDefault(x => x.Name == name);
            return f == null || f.IsStatic || publicOnly && !f.IsPublic ? null : f.FieldType.FullName;
        }

        static void IntentReal()
        {
            var tsDll = Plugin("TinkersSatchel.dll");
            Real("intent real: TinkersSatchel", tsDll, m =>
            {
                var det = Method(m.GetType(NautilusExactSelfHit.TrackerType), NautilusExactSelfHit.Method);
                var code = Body(det).ToList();
                var takes = Enumerable.Range(0, code.Count).Where(i => (code[i].OpCode.Code == Cil.Code.Callvirt || code[i].OpCode.Code == Cil.Code.Call)
                    && code[i].Operand is Cecil.MethodReference r && r.Name == "TakeDamage" && r.DeclaringType.FullName == NautilusExactSelfHit.HealthType).ToList();
                var stores = Enumerable.Range(0, code.Count).Where(i => code[i].OpCode.Code == Cil.Code.Stfld && code[i].Operand is Cecil.FieldReference f
                    && f.Name == "damage" && f.DeclaringType.FullName == NautilusExactSelfHit.InfoType).ToList();
                Check("nautilus real: Detonate() is a public instance method with no parameters (the lookup)",
                    det != null && det.IsPublic && !det.IsStatic && det.Parameters.Count == 0);
                Check("nautilus real: it calls TakeDamage(DamageInfo) once, returning nothing, and sets one hit's damage, as a value x 2, before it (what the transpiler changes)",
                    takes.Count == 1 && stores.Count == 1 && stores[0] < takes[0] && stores[0] >= 2 && code[stores[0] - 1].OpCode.Code == Cil.Code.Mul
                    && code[stores[0] - 2].OpCode.Code == Cil.Code.Ldc_R4 && (float)code[stores[0] - 2].Operand == 2f
                    && Params((Cecil.MethodReference)code[takes[0]].Operand) == "RoR2.DamageInfo" && ((Cecil.MethodReference)code[takes[0]].Operand).ReturnType.FullName == "System.Void");

                var pin = m.GetType(PinballPhaseRound.ItemType);
                var fired = pin?.Fields.FirstOrDefault(f => f.Name == PinballPhaseRound.FiredField);
                Check("pinball real: Pinball's firedAttacks is an instance HashSet<WeakReference<OverlapAttack>>",
                    fired != null && !fired.IsStatic && fired.FieldType.FullName == "System.Collections.Generic.HashSet`1<System.WeakReference`1<RoR2.OverlapAttack>>");
                var melee = Method(pin, "OverlapAttack_Fire");
                Check("pinball real: its melee hook reads firedAttacks to skip attacks already rolled and adds the ones it rolls for (so an attack put in first gets no roll)",
                    Body(melee).Count(i => i.Operand is Cecil.FieldReference f && f.Name == PinballPhaseRound.FiredField) >= 2
                    && Calls(melee).Any(c => c.Name == "Any") && Calls(melee).Any(c => c.Name == "Add" && c.DeclaringType.FullName.StartsWith("System.Collections.Generic.HashSet`1")));
                var inPin = new[] { pin }.Concat(pin?.NestedTypes ?? Enumerable.Empty<Cecil.TypeDefinition>()).Where(t => t != null).SelectMany(t => t.Methods).ToList();
                Check("pinball real: the projectile blacklist is a HashSet<string> property holding names with '(Clone)' added",
                    pin?.Properties.Any(p => p.Name == PinballPhaseRound.Blacklist && p.PropertyType.FullName == "System.Collections.Generic.HashSet`1<System.String>") == true
                    && inPin.Any(x => Body(x).Any(i => i.OpCode.Code == Cil.Code.Ldstr && (string)i.Operand == "(Clone)")));
                var bullet = Method(pin, "BulletAttack_ProcessHitList");
                var bc = Calls(bullet).ToList();
                Check("pinball real: its bullet hook counts the item with GetCountEffective(CharacterBody), an int (what the patch asks first)",
                    bc.Any(c => c.Name == "GetCountEffective" && Params(c) == PinballPhaseRound.BodyType && c.ReturnType.FullName == "System.Int32"));
                Check("pinball real: the bullet hook runs the hits first, then rolls each bounce, finds enemies, sets half damage and hits through the bullet's own ProcessHit",
                    bc.FirstOrDefault()?.Name == "Invoke" && bc.Any(c => c.Name == "CheckRoll") && bc.Any(c => c.Name == "GatherEnemies") && bc.Any(c => c.Name == "get_bounceDamageFrac")
                    && bc.Any(c => c.Name == "InitBulletHitFromRaycastHit") && bc.Any(c => c.Name == "ProcessHit") && bc.Any(c => c.Name == "get_aimVector"));
                Check("pinball real: ...with Pinball's own effect at each bounce, and a tracer only when the bullet has one",
                    Body(bullet).Any(i => i.Operand is Cecil.FieldReference f && f.Name == "effectPrefab") && Body(bullet).Any(i => i.Operand is Cecil.FieldReference f && f.Name == "tracerEffectPrefab"));
                Check("pinball real: the bounce range is the bullet's maxDistance (read in the target filter)",
                    inPin.Any(x => Calls(x).Any(c => c.Name == "get_maxDistance" && c.DeclaringType.FullName == PinballPhaseRound.BulletType)));
                Check("pinball real: Pinball hooks BulletAttack.ProcessHitList (so the patch's call reaches it)", inPin.Any(x => Calls(x).Any(c => c.Name == "add_ProcessHitList")));
            });

            var lang = tsDll == null ? null : Path.Combine(Path.GetDirectoryName(tsDll), "en.language");
            if (lang == null || !File.Exists(lang)) Skip("nautilus real: TinkersSatchel's English text: file not found");
            else Check("nautilus real: the item's text says the pinged ally takes 50% of its MAXIMUM health (what the patch makes exact)",
                File.ReadAllText(lang).Contains("damaging the ally for <style=cDeath>50% MAXIMUM health</style>"));

            Real("intent real: the game", GameDll("RoR2.dll"), gm =>
            {
                var ext = gm.GetType("RoR2.DamageTypeExtended");
                var flag = ext?.Fields.FirstOrDefault(f => f.Name == NautilusExactSelfHit.Flag);
                Check("nautilus real: DamageTypeExtended is a uint flags enum with BypassDamageCalculations = 0x40000",
                    ext?.IsEnum == true && ext.Fields.FirstOrDefault(f => f.Name == "value__")?.FieldType.FullName == "System.UInt32" && Convert.ToUInt32(flag?.Constant) == 0x40000u);
                var info = gm.GetType(NautilusExactSelfHit.InfoType);
                var combo = gm.GetType("RoR2.DamageTypeCombo");
                Check("nautilus real: DamageInfo.damage is a float and DamageInfo.damageType a DamageTypeCombo struct whose damageTypeExtended is that enum",
                    FieldType(info, "damage") == "System.Single" && FieldType(info, "damageType") == "RoR2.DamageTypeCombo" && combo?.IsValueType == true
                    && FieldType(combo, "damageTypeExtended") == "RoR2.DamageTypeExtended");
                var hc = gm.GetType(NautilusExactSelfHit.HealthType);
                Check("nautilus real: HealthComponent.TakeDamage(DamageInfo) is a public instance method",
                    hc?.Methods.Any(x => x.Name == "TakeDamage" && x.IsPublic && !x.IsStatic && Params(x) == NautilusExactSelfHit.InfoType) == true);
                var tdp = Body(Method(hc, "TakeDamageProcess")).ToList();
                int at = tdp.FindIndex(i => (i.OpCode.Code == Cil.Code.Ldc_I4) && Convert.ToInt64(i.Operand) == 0x40000);
                int set = at < 0 ? -1 : tdp.FindIndex(at, i => i.OpCode.Name.StartsWith("stloc"));
                int local = set < 0 || set - at > 6 ? -1 : LocalOf(tdp[set]);
                var reads = local < 0 ? new List<int>() : Enumerable.Range(set + 1, tdp.Count - set - 1).Where(i => tdp[i].OpCode.Name.StartsWith("ldloc") && LocalOf(tdp[i]) == local).ToList();
                int ff = tdp.FindIndex(i => i.OpCode.Code == Cil.Code.Ldfld && ((Cecil.FieldReference)i.Operand).Name == "friendlyFireScaling");
                Check("nautilus real: TakeDamageProcess keeps BypassDamageCalculations as one flag, tested before the friendly-fire scaling and again after it (the damage sum)",
                    local >= 0 && reads.Count >= 2 && ff > 0 && reads[0] < ff && reads.Any(r => r > ff));

                var poa = gm.GetType(PinballPhaseRound.ProjectileAttackType);
                var start = poa?.Methods.FirstOrDefault(x => x.Name == "Start" && x.Parameters.Count == 0);
                Check("pinball real: ProjectileOverlapAttack.Start() is a private instance method (the patch's postfix), where the attack is made",
                    start != null && start.IsPrivate && !start.IsStatic && Body(start).Any(i => i.OpCode.Code == Cil.Code.Newobj && ((Cecil.MethodReference)i.Operand).DeclaringType.FullName == PinballPhaseRound.OverlapType));
                Check("pinball real: its private 'attack' is an OverlapAttack, onServerHit a public UnityEvent and impactEffect a public GameObject",
                    FieldType(poa, "attack", false) == PinballPhaseRound.OverlapType && FieldType(poa, "onServerHit") == "UnityEngine.Events.UnityEvent"
                    && FieldType(poa, "impactEffect") == "UnityEngine.GameObject");
                var tick = Body(Method(poa, "MyFixedUpdate")).ToList();
                int damage = tick.FindIndex(i => i.OpCode.Code == Cil.Code.Stfld && ((Cecil.FieldReference)i.Operand).Name == "damage");
                int fire = tick.FindIndex(i => i.Operand is Cecil.MethodReference r && r.Name == "Fire" && r.DeclaringType.FullName == PinballPhaseRound.OverlapType);
                int raise = tick.FindIndex(i => i.Operand is Cecil.MethodReference r && r.Name == "Invoke" && r.DeclaringType.FullName == "UnityEngine.Events.UnityEvent");
                Check("pinball real: each tick sets the attack's damage, fires it, and raises onServerHit only when it hit (so the listener reads the damage of that hit)",
                    damage >= 0 && fire > damage && raise > fire && tick.Skip(fire + 1).Take(2).Any(i => i.OpCode.FlowControl == Cil.FlowControl.Cond_Branch));
                var update = Body(Method(poa, "UpdateAttackValues")).Where(i => i.OpCode.Code == Cil.Code.Stfld).Select(i => (Cecil.FieldReference)i.Operand)
                    .Where(f => f.DeclaringType.FullName == PinballPhaseRound.OverlapType).Select(f => f.Name).ToList();
                Check("pinball real: the attack gets the owner as attacker, the round as inflictor, and each copied value from the projectile",
                    new[] { "attacker", "inflictor" }.Concat(PinballPhaseRound.Copied).All(update.Contains));

                var oa = gm.GetType(PinballPhaseRound.OverlapType);
                var ba = gm.GetType(PinballPhaseRound.BulletType);
                Check("pinball real: OverlapAttack and BulletAttack share each copied field, public, with one type",
                    PinballPhaseRound.Copied.All(n => FieldType(oa, n) != null && FieldType(oa, n) == FieldType(ba, n)));
                Check("pinball real: the round's attacker and inflictor and the bullet's owner, weapon and hit effect are public GameObjects",
                    new[] { FieldType(oa, "attacker"), FieldType(oa, "inflictor"), FieldType(ba, "owner"), FieldType(ba, "weapon"), FieldType(ba, "hitEffectPrefab") }
                        .All(t => t == "UnityEngine.GameObject"));
                var falloff = ba?.Fields.FirstOrDefault(f => f.Name == "falloffModel")?.FieldType.Resolve();
                Check("pinball real: BulletAttack.origin is a Vector3, aimVector a Vector3 property with a setter, and falloffModel an enum with None",
                    FieldType(ba, "origin") == "UnityEngine.Vector3" && ba.Properties.Any(p => p.Name == "aimVector" && p.PropertyType.FullName == "UnityEngine.Vector3" && p.SetMethod != null)
                    && falloff?.IsEnum == true && falloff.Fields.Any(f => f.Name == "None"));
                var list = ba?.Methods.FirstOrDefault(x => x.Name == PinballPhaseRound.HitList);
                Check("pinball real: ProcessHitList(List<BulletHit>, ref Vector3, List<GameObject>) is a private instance method returning a GameObject",
                    list != null && list.IsPrivate && !list.IsStatic && list.ReturnType.FullName == "UnityEngine.GameObject"
                    && Params(list) == "System.Collections.Generic.List`1<RoR2.BulletAttack/BulletHit>,UnityEngine.Vector3&,System.Collections.Generic.List`1<UnityEngine.GameObject>");
                Check("pinball real: ...and with no hits it does nothing: every hit step is inside its loop over the hits (one ProcessHit call, after the hit count)",
                    Calls(list).Count(c => c.Name == "ProcessHit") == 1 && Calls(list).Any(c => c.Name == "get_Count"));
                var ctor = ba?.Methods.FirstOrDefault(x => x.IsConstructor && !x.IsStatic && x.Parameters.Count == 0);
                var cb = Body(ctor).ToList();
                int reach = cb.FindIndex(i => i.OpCode.Code == Cil.Code.Stfld && ((Cecil.FieldReference)i.Operand).Name == "_maxDistance");
                Check("pinball real: a new BulletAttack has the game's 200 m reach and the default hit and filter callbacks",
                    reach > 0 && cb[reach - 1].OpCode.Code == Cil.Code.Ldc_R4 && (float)cb[reach - 1].Operand == 200f
                    && cb.Any(i => i.OpCode.Code == Cil.Code.Stfld && ((Cecil.FieldReference)i.Operand).Name == "hitCallback")
                    && cb.Any(i => i.OpCode.Code == Cil.Code.Stfld && ((Cecil.FieldReference)i.Operand).Name == "filterCallback"));
                var hitCb = Calls(Method(ba, "DefaultHitCallbackImplementation")).ToList();
                Check("pinball real: the default hit callback deals each bounce with TakeDamage and raises OnHitEnemy and OnHitAll on the host",
                    hitCb.Any(c => c.Name == "TakeDamage") && hitCb.Any(c => c.Name == "OnHitEnemy") && hitCb.Any(c => c.Name == "OnHitAll")
                    && hitCb.Any(c => c.Name == "get_active" && c.DeclaringType.Name == "NetworkServer"));
            });

            var catalog = managed == null ? null : Path.GetFullPath(Path.Combine(managed, @"..\StreamingAssets\aa\catalog.json"));
            if (catalog == null || !File.Exists(catalog)) Skip("pinball real: the game's asset catalog: file not found");
            else Check("pinball real: Phase Round's projectile is the asset FMJRamping in the game's catalog (the name the patch looks for)",
                File.ReadAllText(catalog).Contains("/" + PinballPhaseRound.Round + ".prefab"));
        }
    }
}
