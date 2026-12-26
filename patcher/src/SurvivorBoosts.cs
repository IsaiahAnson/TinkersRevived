using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Go-Faster Stripes on the utility skills TinkersSatchel 6.0.1 has no boost for (#29). Each listed skill moves its user
    /// by m = 1 + BuffFrac x frac x stacks (frac from the Go Faster section), then joins Go-Faster's handled list so the
    /// generic speed buff stops stacking on top. Movement only: damage, blast radius and enemy knockback are left alone.
    /// Every patch scales a value the state or vehicle owns (set fresh each time), never a value shared by all players, so
    /// nothing needs restoring. The movement runs where the game runs it: on the player's own PC for most (each PC patches
    /// its own states), and on the host for Railgunner's push. A boost whose game code isn't the expected shape is skipped
    /// with one line and keeps the generic buff. Patched at the first run start (GoFasterBoosts).
    /// </summary>
    public static class SurvivorBoosts
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        public const string RailgunnerMine = "RailgunnerMine";

        internal sealed class Hook
        {
            public string Type, Method, Patch;
            public bool Prefix;
        }

        internal sealed class Boost
        {
            public string Name, Frac;
            public string[] Defs;
            public Hook[] Hooks;
            /// <summary>Resolves the members this boost's patches use; false when one isn't there.</summary>
            public Func<Assembly, bool> Ready = _ => true;
            public bool Stopped;
        }

        static Hook Post(string type, string method, string patch) => new Hook { Type = type, Method = method, Patch = patch };
        static Hook Pre(string type, string method, string patch) => new Hook { Type = type, Method = method, Patch = patch, Prefix = true };

        // ---------- shared members ----------
        static PropertyInfo characterBody, characterMotor, characterDirection, isAuthority;
        static FieldInfo moveSpeedStat, velocity, rootMotion, airControlOff;

        // ---------- per-boost members ----------
        static PropertyInfo inHitPause, rigidbodyVelocity, healthObject;
        static FieldInfo meridianRange, meridianSpeed, carrySpeed, blinkSpeed, rollSpeed,
            vehicleStart, vehicleEnd, vehicleCurrent, vehicleRigidbody, vehicleBody,
            projectileController, catalogIndex, onModifyBlast, blastCallback, infoAttacker, infoForce, infoHealth, healthBody, fallBuff;
        static MethodInfo hasBuff, addBuff;
        static Delegate install, selfCallback;
        static int mineIndex = -1;

        internal static readonly Boost[] Table =
        {
            new Boost
            {
                Name = "Railgunner's Concussion Device", Frac = "RailgunnerConcussionFrac", Defs = new[] { "RailgunnerBodyFireMineConcussive" },
                // Her push is the mine's own blast hitting her (it hits its owner on purpose), with the same force value that pushes
                // enemies. So the blast is left alone and only her own hit's force is scaled, per hit, through the blast's
                // per-hit callback; she also gets the game's one-landing fall protection. The blast runs on the host only.
                Hooks = new[] { Pre("RoR2.Projectile.ProjectileExplosion", "PerformDamage", nameof(MineDamage)) },
                Ready = RailgunnerReady,
            },
            new Boost
            {
                Name = "Void Fiend's Trespass", Frac = "VoidFiendTrespassFrac", Defs = new[] { "VoidBlinkUp", "VoidBlinkDown" },
                // Both forms are VoidBlinkBase; its speedCoefficient is this state's copy, read each tick for the velocity.
                Hooks = new[] { Post("EntityStates.VoidSurvivor.VoidBlinkBase", "OnEnter", nameof(BlinkOnEnter)) },
                Ready = game => (blinkSpeed = Float(game.GetType("EntityStates.VoidSurvivor.VoidBlinkBase"), "speedCoefficient")) != null,
            },
            new Boost
            {
                Name = "Seeker's Sojourn", Frac = "SeekerSojournFrac", Defs = new[] { "SeekerBodySojourn" },
                // The vehicle's speeds are its own fields, set when Seeker gets in (each vehicle overrides that step, so each is
                // patched itself, never the shared base).
                Hooks = new[] { Post("RoR2.SojournVehicle", "OnPassengerEnter", nameof(SojournEnter)) },
                Ready = VehicleReady,
            },
            new Boost
            {
                Name = "Seeker's Reprieve", Frac = "SeekerReprieveFrac", Defs = new[] { "SeekerBodyReprieve" },
                Hooks = new[] { Post("RoR2.ReprieveVehicle", "OnPassengerEnter", nameof(ReprieveEnter)) },
                Ready = VehicleReady,
            },
            new Boost
            {
                Name = "CHEF's Roll", Frac = "ChefRollFrac", Defs = new[] { "ChefRolyPoly", "ChefRolyPolyBoosted", "ChefRolyPolyCancel" },
                // The roll speed is this state's speedMultiplierTemp, set once when the roll starts. The cancel moves nothing; it's
                // only listed as handled so it stops getting the generic buff.
                Hooks = new[] { Post("EntityStates.Chef.RolyPoly", "StartRolyPoly", nameof(RollStart)) },
                Ready = game => (rollSpeed = Float(game.GetType("EntityStates.Chef.RolyPoly"), "speedMultiplierTemp")) != null,
            },
            new Boost
            {
                Name = "CHEF's Oil Spill", Frac = "ChefOilSpillFrac", Defs = new[] { "ChefOilSpill", "ChefOilSpillBoosted" },
                // Each bounce sets velocity = up x height + flat direction x forward speed on the player's own PC; scaling the
                // flat part makes it go further at the same height.
                Hooks = new[] { Post("EntityStates.Chef.OilSpillBase", "PerformBounce", nameof(FlatLeapOilSpill)) },
            },
            new Boost
            {
                Name = "False Son's Step of the Brothers", Frac = "FalseSonStepFrac", Defs = new[] { "FalseSonBodyStep" },
                // The dash is rootMotion = direction x moveSpeedStat x speedCoefficient x dt each tick; OnEnter doesn't read
                // moveSpeedStat, so scaling this state's copy after OnEnter scales only the dash.
                Hooks = new[] { Post("EntityStates.FalseSon.StepBrothers", "OnEnter", nameof(StepOnEnter)) },
            },
            new Boost
            {
                Name = "False Son's Meridian's Will", Frac = "FalseSonMeridiansWillFrac", Defs = new[] { "FalseSonMeridiansWill" },
                // OnEnter sets the range to maxDistanceForIndicator + speedModifier x moveSpeedStat; both are this state's own
                // copies, so scaling them before OnEnter scales the whole range.
                Hooks = new[] { Pre("EntityStates.FalseSon.MeridiansWillAim", "OnEnter", nameof(MeridianOnEnter)) },
                Ready = game =>
                {
                    var t = game.GetType("EntityStates.FalseSon.MeridiansWillAim");
                    meridianRange = Float(t, "maxDistanceForIndicator");
                    meridianSpeed = Float(t, "speedModifier");
                    return meridianRange != null && meridianSpeed != null;
                },
            },
            new Boost
            {
                Name = "Drifter's Repossess", Frac = "DrifterRepossessFrac", Defs = new[] { "Repossess" },
                // OnEnter sets the leap velocity on the player's own PC; scaling its flat part keeps the arc's height and air time.
                Hooks = new[] { Post("EntityStates.Drifter.Repossess", "OnEnter", nameof(FlatLeapRepossess)) },
            },
            new Boost
            {
                Name = "Drifter's Tornado Slam", Frac = "DrifterTornadoSlamFrac", Defs = new[] { "TornadoSlam" },
                // Each tick sets rootMotion (=) from GetIdealVelocity on the player's own PC. The same velocity also pushes enemies
                // (ModifyOverlapInfo), so only the result is scaled, after the game set it, under the game's own conditions.
                Hooks = new[] { Post("EntityStates.Drifter.TornadoSlam", "FixedUpdate", nameof(TornadoTick)) },
                Ready = game => (inHitPause = game.GetType("EntityStates.BasicMeleeAttack")?.GetProperty("authorityInHitPause", Any))?.PropertyType == typeof(bool),
            },
            new Boost
            {
                Name = "Operator's Ascent Protocol", Frac = "OperatorAscentFrac", Defs = new[] { "DroneLeap", "DroneLeapRepeat" },
                // The leap (DroneLeap.OnEnter, also run by DroneLeapRepeat) sets velocity on the player's own PC; the glide
                // (DroneCarry, also DroneCarryRepeat) sets the walk speed coefficient from this state's movementSpeedMultiplier.
                Hooks = new[]
                {
                    Post("EntityStates.DroneTech.DroneLeap", "OnEnter", nameof(FlatLeapAscent)),
                    Pre("EntityStates.DroneTech.DroneCarry", "OnEnter", nameof(CarryOnEnter)),
                },
                Ready = game => (carrySpeed = Float(game.GetType("EntityStates.DroneTech.DroneCarry"), "movementSpeedMultiplier")) != null,
            },
        };

        /// <summary>Every skill def name a boost hands to Go-Faster's handled list.</summary>
        public static IEnumerable<string> Defs => Table.SelectMany(b => b.Defs);

        internal static void Patch(Harmony h, Assembly game)
        {
            string why = Setup(game);
            if (why != null)
            {
                Preloader.Log.LogWarning($"Go Faster survivor boosts: {why} (the game changed?), not applied; these skills keep the generic buff");
                return;
            }
            var done = new List<Boost>();
            foreach (var b in Table)
            {
                var patched = new List<MethodBase>();
                try
                {
                    var targets = b.Hooks.Select(k => (hook: k, method: Target(game, k))).ToList();
                    if (targets.Any(t => t.method == null) || !b.Ready(game))
                    {
                        Preloader.Log.LogWarning($"Go Faster survivor boosts: {b.Name} isn't the expected shape (the game changed?), left with the generic buff");
                        continue;
                    }
                    foreach (var (hook, method) in targets)
                    {
                        var patch = new HarmonyMethod(typeof(SurvivorBoosts).GetMethod(hook.Patch, BindingFlags.NonPublic | BindingFlags.Static));
                        if (hook.Prefix) h.Patch(method, prefix: patch);
                        else h.Patch(method, postfix: patch);
                        patched.Add(method);
                    }
                    done.Add(b);
                }
                catch (Exception e)
                {
                    foreach (var m in patched) h.Unpatch(m, HarmonyPatchType.All, h.Id);
                    Preloader.Log.LogWarning($"Go Faster survivor boosts: {b.Name} not applied: {Preloader.Innermost(e).Message}; left with the generic buff");
                }
            }
            if (done.Count == 0) return;
            var missing = new List<string>();
            int handled = GoFasterItem.AddHandled(game, done.SelectMany(b => b.Defs), missing);
            Preloader.Log.LogInfo($"Go Faster survivor boosts: {string.Join(", ", done.Select(b => b.Name))} now get their own boost; {handled} skill defs count as handled");
            if (missing.Count > 0)
                Preloader.Log.LogWarning($"Go Faster survivor boosts: skill def(s) {string.Join(", ", missing)} not found, so they also keep the generic buff");
        }

        /// <summary>The one method of that name the type itself declares (never an inherited one, which every state shares).</summary>
        static MethodInfo Target(Assembly game, Hook k)
        {
            var found = game.GetType(k.Type)?.GetMethods(Declared).Where(m => m.Name == k.Method).ToList();
            return found?.Count == 1 ? found[0] : null;
        }

        /// <summary>The members every boost uses. Returns null when they're all there, or what's missing.</summary>
        static string Setup(Assembly game)
        {
            var state = game?.GetType("EntityStates.EntityState");
            var motorType = game?.GetType("RoR2.CharacterMotor");
            characterBody = state?.GetProperty("characterBody", Any);
            characterMotor = state?.GetProperty("characterMotor", Any);
            characterDirection = state?.GetProperty("characterDirection", Any);
            isAuthority = state?.GetProperty("isAuthority", Any);
            moveSpeedStat = Float(game?.GetType("EntityStates.BaseState"), "moveSpeedStat");
            velocity = motorType?.GetField("velocity", Any);
            rootMotion = motorType?.GetField("rootMotion", Any);
            airControlOff = motorType?.GetField("disableAirControlUntilCollision", Any);
            if (characterBody == null || characterMotor == null || characterDirection == null || isAuthority?.PropertyType != typeof(bool) || moveSpeedStat == null
                || velocity?.FieldType != typeof(Vector3) || rootMotion?.FieldType != typeof(Vector3) || airControlOff?.FieldType != typeof(bool))
                return "the game's entity state or character motor isn't the expected shape";
            return null;
        }

        static FieldInfo Float(Type t, string name)
        {
            var f = t?.GetField(name, Any);
            return f != null && !f.IsStatic && f.FieldType == typeof(float) ? f : null;
        }

        static bool VehicleReady(Assembly game)
        {
            var t = game.GetType("RoR2.SojournVehicleBase");
            vehicleStart = Float(t, "startingSpeed");
            vehicleEnd = Float(t, "trueEndSpeed");
            vehicleCurrent = Float(t, "currentSpeed");
            vehicleRigidbody = t?.GetField("vehicleRigidbody", Any);
            vehicleBody = t?.GetField("characterBody", Any);
            rigidbodyVelocity = vehicleRigidbody?.FieldType.GetProperty("velocity", Any);
            return vehicleStart != null && vehicleEnd != null && vehicleCurrent != null && vehicleBody != null && rigidbodyVelocity?.PropertyType == typeof(Vector3);
        }

        static bool RailgunnerReady(Assembly game)
        {
            var explosion = game.GetType("RoR2.Projectile.ProjectileExplosion");
            var blast = game.GetType("RoR2.BlastAttack");
            var info = blast?.GetNestedType("BlastAttackDamageInfo", Any);
            var hit = blast?.GetNestedType("HitPoint", Any);
            var callbackType = blast?.GetNestedType("ModifyBlastInfoCallback", Any);
            var bodyType = game.GetType("RoR2.CharacterBody");
            var buffType = game.GetType("RoR2.BuffDef");
            projectileController = explosion?.GetField("projectileController", Any);
            catalogIndex = projectileController?.FieldType.GetField("catalogIndex", Any);
            onModifyBlast = explosion?.GetField("OnModifyBlastAttack", Any);
            blastCallback = blast?.GetField("modifyOutgoingBlastInfoCallback", Any);
            infoAttacker = info?.GetField("attacker", Any);
            infoForce = info?.GetField("force", Any);
            infoHealth = info?.GetField("hitHealthComponent", Any);
            healthBody = infoHealth?.FieldType.GetField("body", Any);
            healthObject = infoHealth?.FieldType.GetProperty("gameObject", Any);
            fallBuff = game.GetType("RoR2.DLC3Content+Buffs")?.GetField("DrifterFallProtection", BindingFlags.Public | BindingFlags.Static);
            hasBuff = buffType == null ? null : bodyType?.GetMethod("HasBuff", Any, null, new[] { buffType }, null);
            addBuff = buffType == null ? null : bodyType?.GetMethod("AddBuff", Any, null, new[] { buffType }, null);
            var find = game.GetType("RoR2.ProjectileCatalog")?.GetMethod("FindProjectileIndex", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
            if (new object[] { catalogIndex, onModifyBlast, blastCallback, infoAttacker, infoHealth, healthBody, healthObject, fallBuff, hasBuff, addBuff, find, hit, callbackType }.Any(x => x == null)
                || infoForce?.FieldType != typeof(Vector3) || catalogIndex.FieldType != typeof(int) || blastCallback.FieldType != callbackType)
                return false;
            mineIndex = (int)find.Invoke(null, new object[] { RailgunnerMine });
            if (mineIndex < 0) return false;
            install = Delegate.CreateDelegate(onModifyBlast.FieldType, typeof(SurvivorBoosts).GetMethod(nameof(InstallOn), BindingFlags.NonPublic | BindingFlags.Static).MakeGenericMethod(blast));
            selfCallback = Delegate.CreateDelegate(callbackType, typeof(SurvivorBoosts).GetMethod(nameof(ScaleSelf), BindingFlags.NonPublic | BindingFlags.Static).MakeGenericMethod(info, hit));
            return true;
        }

        // ---------- helpers the patches share ----------

        static Boost Find(string frac) => Table.First(b => b.Frac == frac);

        /// <summary>m for this body: 1 + BuffFrac x frac x stacks, or 1 (no change) when the boost has stopped.</summary>
        internal static float M(object body, string frac)
        {
            if (body == null || Find(frac).Stopped) return 1f;
            return GoFasterItem.Boost(body, GoFasterBoosts.Fracs.TryGetValue(frac, out var f) ? f : 0f);
        }

        static object StateBody(object state) => characterBody.GetValue(state, null);

        static bool Authority(object state) => (bool)isAuthority.GetValue(state, null);

        static bool Alive(object o) => o is UnityEngine.Object u ? u != null : o != null;

        static void Scale(FieldInfo f, object o, float m) => f.SetValue(o, (float)f.GetValue(o) * m);

        /// <summary>A patch that throws stops its boost (the skill keeps working as the game made it), with one line.</summary>
        static void Stop(string frac, Exception e)
        {
            var b = Find(frac);
            if (b.Stopped) return;
            b.Stopped = true;
            Preloader.Log.LogWarning($"Go Faster survivor boosts: {b.Name} stopped: {Preloader.Innermost(e).Message} (said once)");
        }

        // ---------- the patches ----------

        /// <summary>Before a projectile blast: for Railgunner's Concussion Device mine, hand the blast the per-hit callback
        /// (once; removing it first keeps a second run from adding it twice).</summary>
        static void MineDamage(object __instance)
        {
            try
            {
                if (Find("RailgunnerConcussionFrac").Stopped) return;
                var controller = projectileController.GetValue(__instance);
                if (!Alive(controller) || (int)catalogIndex.GetValue(controller) != mineIndex) return;
                var current = (Delegate)onModifyBlast.GetValue(__instance);
                onModifyBlast.SetValue(__instance, Delegate.Combine(Delegate.Remove(current, install), install));
            }
            catch (Exception e) { Stop("RailgunnerConcussionFrac", e); }
        }

        static void InstallOn<TBlast>(TBlast blast)
        {
            try { blastCallback.SetValue(blast, Delegate.Combine((Delegate)blastCallback.GetValue(blast), selfCallback)); }
            catch (Exception e) { Stop("RailgunnerConcussionFrac", e); }
        }

        /// <summary>The blast's per-hit callback: on the mine owner's own hit, scale the whole push and give fall protection.</summary>
        static void ScaleSelf<TInfo, THit>(ref TInfo info, THit hitPoint)
        {
            try
            {
                object boxed = info;
                var health = infoHealth.GetValue(boxed);
                var attacker = infoAttacker.GetValue(boxed);
                if (!Alive(health) || !Alive(attacker) || !Equals(healthObject.GetValue(health, null), attacker)) return;
                var body = healthBody.GetValue(health);
                float m = M(body, "RailgunnerConcussionFrac");
                if (m == 1f) return;
                infoForce.SetValue(boxed, (Vector3)infoForce.GetValue(boxed) * m);
                info = (TInfo)boxed;
                // The game's own one-landing protection (Drifter's), removed by the host at her next landing.
                var buff = fallBuff.GetValue(null);
                if (buff != null && !(bool)hasBuff.Invoke(body, new[] { buff })) addBuff.Invoke(body, new[] { buff });
            }
            catch (Exception e) { Stop("RailgunnerConcussionFrac", e); }
        }

        static void BlinkOnEnter(object __instance)
        {
            try
            {
                float m = M(StateBody(__instance), "VoidFiendTrespassFrac");
                if (m != 1f) Scale(blinkSpeed, __instance, m);
            }
            catch (Exception e) { Stop("VoidFiendTrespassFrac", e); }
        }

        static void SojournEnter(object __instance) => VehicleEnter(__instance, "SeekerSojournFrac");
        static void ReprieveEnter(object __instance) => VehicleEnter(__instance, "SeekerReprieveFrac");

        static void VehicleEnter(object vehicle, string frac)
        {
            try
            {
                float m = M(vehicleBody.GetValue(vehicle), frac);
                if (m == 1f) return;
                Scale(vehicleStart, vehicle, m);
                Scale(vehicleEnd, vehicle, m);
                Scale(vehicleCurrent, vehicle, m);
                var rb = vehicleRigidbody.GetValue(vehicle);
                if (Alive(rb)) rigidbodyVelocity.SetValue(rb, (Vector3)rigidbodyVelocity.GetValue(rb, null) * m, null);
            }
            catch (Exception e) { Stop(frac, e); }
        }

        static void RollStart(object __instance)
        {
            try
            {
                float m = M(StateBody(__instance), "ChefRollFrac");
                if (m != 1f) Scale(rollSpeed, __instance, m);
            }
            catch (Exception e) { Stop("ChefRollFrac", e); }
        }

        static void StepOnEnter(object __instance)
        {
            try
            {
                float m = M(StateBody(__instance), "FalseSonStepFrac");
                if (m != 1f) Scale(moveSpeedStat, __instance, m);
            }
            catch (Exception e) { Stop("FalseSonStepFrac", e); }
        }

        static void MeridianOnEnter(object __instance)
        {
            try
            {
                float m = M(StateBody(__instance), "FalseSonMeridiansWillFrac");
                if (m == 1f) return;
                Scale(meridianRange, __instance, m);
                Scale(meridianSpeed, __instance, m);
            }
            catch (Exception e) { Stop("FalseSonMeridiansWillFrac", e); }
        }

        static void FlatLeapOilSpill(object __instance) => FlatLeap(__instance, "ChefOilSpillFrac");
        static void FlatLeapRepossess(object __instance) => FlatLeap(__instance, "DrifterRepossessFrac");
        static void FlatLeapAscent(object __instance) => FlatLeap(__instance, "OperatorAscentFrac");

        /// <summary>Scales the flat (x, z) part of the velocity the state just set, on the PC that moves the body.</summary>
        static void FlatLeap(object state, string frac)
        {
            try
            {
                if (!Authority(state)) return;
                var motor = characterMotor.GetValue(state, null);
                if (!Alive(motor)) return;
                float m = M(StateBody(state), frac);
                if (m == 1f) return;
                var v = (Vector3)velocity.GetValue(motor);
                v.x *= m;
                v.z *= m;
                velocity.SetValue(motor, v);
            }
            catch (Exception e) { Stop(frac, e); }
        }

        static void TornadoTick(object __instance)
        {
            try
            {
                // The game's own conditions for setting rootMotion this tick.
                if (!Authority(__instance) || (bool)inHitPause.GetValue(__instance, null) || !Alive(characterDirection.GetValue(__instance, null))) return;
                var motor = characterMotor.GetValue(__instance, null);
                if (!Alive(motor) || (bool)airControlOff.GetValue(motor)) return;
                float m = M(StateBody(__instance), "DrifterTornadoSlamFrac");
                if (m != 1f) rootMotion.SetValue(motor, (Vector3)rootMotion.GetValue(motor) * m);
            }
            catch (Exception e) { Stop("DrifterTornadoSlamFrac", e); }
        }

        static void CarryOnEnter(object __instance)
        {
            try
            {
                float m = M(StateBody(__instance), "OperatorAscentFrac");
                if (m != 1f) Scale(carrySpeed, __instance, m);
            }
            catch (Exception e) { Stop("OperatorAscentFrac", e); }
        }
    }
}
