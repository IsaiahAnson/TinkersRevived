using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Pinball Wizard on Commando's Phase Round (#27). TinkersSatchel's author left a note that Pinball Wizard doesn't work
    /// with Phase Round. The round is a piercing projectile, not a bullet, so Pinball's bullet bounces never start from it;
    /// it has no impact for the projectile bounce either, and the only Pinball effect it got was the melee roll (one 15%
    /// chance of a ball fired from Commando). With this on, the first enemy each round passes through starts Pinball's own
    /// bullet bounces, as a bullet's hit does: on the host, a bullet is built from the round (owner, damage, crit, proc
    /// values, damage type, the round's hit effect, no distance falloff, the game's default 200 m reach) and handed to
    /// BulletAttack.ProcessHitList with no hits of its own. That call runs Pinball's bullet hook, which rolls each bounce,
    /// picks each target and deals half the round's damage, with Pinball's own effect at each bounce. The melee roll is
    /// skipped for the round: its attack goes into Pinball's own "already rolled" set. The round's damage and piercing are
    /// unchanged. Projectiles named in Pinball's blacklist are left alone. Patched at the first run start.
    /// </summary>
    public static class PinballPhaseRound
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        const BindingFlags Public = BindingFlags.Public | BindingFlags.Instance;
        public const string ItemType = "ThinkInvisible.TinkersSatchel.Pinball", FiredField = "firedAttacks", Blacklist = "projectileNameBlacklist",
            OverlapType = "RoR2.OverlapAttack", ProjectileAttackType = "RoR2.Projectile.ProjectileOverlapAttack", BulletType = "RoR2.BulletAttack",
            BodyType = "RoR2.CharacterBody", HitList = "ProcessHitList", Round = "FMJRamping";
        /// <summary>The fields copied from the round's OverlapAttack to the bullet, same name and type on both.</summary>
        public static readonly string[] Copied = { "damage", "isCrit", "procChainMask", "procCoefficient", "damageType", "damageColorIndex" };

        static object pinball, fired, blacklist;
        static MethodInfo firedAdd, countOf, processHitList, serverActive;
        static Type weakType, hitListType, bodyType, bulletType;
        static FieldInfo attackField, hitEvent, impactEffect, attacker, inflictor, owner, weapon, falloff, hitEffect, origin;
        static PropertyInfo aim;
        static readonly List<(FieldInfo from, FieldInfo to)> copies = new List<(FieldInfo, FieldInfo)>();
        static object falloffNone;
        static bool stopped;
        /// <summary>Rounds armed on the host, and bounce chains started from them.</summary>
        public static int Armed, Chains;

        // Left null in game, where Unity answers; set by the offline checks.
        internal static Func<bool> ServerActive;
        internal static Func<object, string> NameOf;
        internal static Func<object, Vector3> PositionOf, ForwardOf;
        internal static Func<object, object> BodyOf;
        internal static Action<object, Action> Listen;

        public static void Apply(Harmony h, Assembly mod, Assembly game) =>
            FirstRunStart.Then(game, "Pinball Wizard on Phase Round", () => Patch(h, mod, game));

        internal static void Patch(Harmony h, Assembly mod, Assembly game)
        {
            string why = Resolve(mod, game);
            var start = why == null ? game.GetType(ProjectileAttackType).GetMethod("Start", Any | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null) : null;
            if (why == null && start == null) why = "the game's piercing projectile has no Start (the game changed?)";
            if (why != null)
            {
                Preloader.Log.LogWarning($"Pinball Wizard on Phase Round: {why}, not applied");
                return;
            }
            stopped = false;
            h.Patch(start, postfix: new HarmonyMethod(typeof(PinballPhaseRound).GetMethod(nameof(StartPostfix), BindingFlags.NonPublic | BindingFlags.Static)));
            Preloader.Log.LogInfo("Pinball Wizard on Phase Round: the first enemy each Phase Round passes through starts Pinball Wizard's bullet bounces, in place of its melee roll");
        }

        /// <summary>The members the change needs, or why they aren't there.</summary>
        internal static string Resolve(Assembly mod, Assembly game)
        {
            var item = mod?.GetType(ItemType);
            pinball = item == null ? null : BrokenDroneEffects.StaticInstance(item);
            if (pinball == null) return "Pinball Wizard isn't there or isn't set up (TinkersSatchel changed?)";
            var overlap = game?.GetType(OverlapType);
            var projectile = game?.GetType(ProjectileAttackType);
            bulletType = game?.GetType(BulletType);
            bodyType = game?.GetType(BodyType);
            if (overlap == null || projectile == null || bulletType == null || bodyType == null) return "the game's attacks aren't the expected shape (the game changed?)";

            weakType = typeof(WeakReference<>).MakeGenericType(overlap);
            fired = item.GetField(FiredField, Any)?.GetValue(pinball);
            firedAdd = fired?.GetType() == typeof(HashSet<>).MakeGenericType(weakType) ? fired.GetType().GetMethod("Add") : null;
            blacklist = item.GetProperty(Blacklist, Any)?.GetValue(pinball, null);
            countOf = item.GetMethod("GetCountEffective", Public, null, new[] { bodyType }, null);
            if (firedAdd == null || !(blacklist is HashSet<string>) || countOf?.ReturnType != typeof(int))
                return "Pinball Wizard's melee set, blacklist or count isn't the expected shape (TinkersSatchel changed?)";

            attackField = projectile.GetField("attack", Any);
            hitEvent = projectile.GetField("onServerHit", Public);
            impactEffect = projectile.GetField("impactEffect", Public);
            attacker = overlap.GetField("attacker", Public);
            inflictor = overlap.GetField("inflictor", Public);
            owner = bulletType.GetField("owner", Public);
            weapon = bulletType.GetField("weapon", Public);
            falloff = bulletType.GetField("falloffModel", Public);
            hitEffect = bulletType.GetField("hitEffectPrefab", Public);
            origin = bulletType.GetField("origin", Public);
            aim = bulletType.GetProperty("aimVector", Public);
            copies.Clear();
            foreach (var name in Copied)
            {
                FieldInfo from = overlap.GetField(name, Public), to = bulletType.GetField(name, Public);
                if (from == null || to == null || from.FieldType != to.FieldType) return $"the round's attack and the game's bullets don't share {name} (the game changed?)";
                copies.Add((from, to));
            }
            falloffNone = falloff?.FieldType.IsEnum == true && Enum.IsDefined(falloff.FieldType, "None") ? Enum.Parse(falloff.FieldType, "None") : null;
            var hit = bulletType.GetNestedType("BulletHit", Any);
            hitListType = hit == null ? null : typeof(List<>).MakeGenericType(hit);
            processHitList = hitListType == null ? null : bulletType.GetMethod(HitList, Any, null,
                new[] { hitListType, typeof(Vector3).MakeByRefType(), typeof(List<GameObject>) }, null);
            serverActive = Type.GetType("UnityEngine.Networking.NetworkServer, com.unity.multiplayer-hlapi.Runtime")?.GetProperty("active", BindingFlags.Public | BindingFlags.Static)?.GetGetMethod();
            // GameObjects in the game (the real-DLL checks pin that); here only that each value fits where it is copied.
            bool objects = attacker != null && inflictor != null && impactEffect != null && attacker.FieldType == owner?.FieldType
                && inflictor.FieldType == weapon?.FieldType && impactEffect.FieldType == hitEffect?.FieldType;
            if (attackField?.FieldType != overlap || hitEvent?.FieldType != typeof(UnityEvent) || !objects || falloffNone == null
                || origin?.FieldType != typeof(Vector3) || aim?.PropertyType != typeof(Vector3) || aim.GetSetMethod() == null
                || processHitList == null || (serverActive == null && ServerActive == null))
                return "the game's piercing projectile or bullets aren't the expected shape (the game changed?)";
            if (bulletType.GetConstructor(Type.EmptyTypes) == null) return "the game's bullets can't be made (the game changed?)";
            return null;
        }

        static void StartPostfix(object __instance)
        {
            if (stopped) return;
            try { Arm(__instance); }
            catch (Exception e) { Stop(e); }
        }

        /// <summary>On the host, for a Phase Round not on Pinball's blacklist: marks the round's attack as already rolled for
        /// Pinball's melee ball, and listens for its first hit.</summary>
        internal static bool Arm(object projectileAttack)
        {
            if (projectileAttack == null || !(ServerActive ?? UnityServerActive)()) return false;
            string name = (NameOf ?? UnityName)(projectileAttack);
            if (name != Round + "(Clone)" && name != Round || ((HashSet<string>)blacklist).Contains(name)) return false;
            var attack = attackField.GetValue(projectileAttack);
            if (attack == null) return false;
            firedAdd.Invoke(fired, new[] { Activator.CreateInstance(weakType, attack) });
            (Listen ?? UnityListen)(projectileAttack, new FirstHit { Projectile = projectileAttack, Attack = attack }.Fire);
            Armed++;
            return true;
        }

        sealed class FirstHit
        {
            public object Projectile, Attack;
            bool done;

            public void Fire()
            {
                if (done || stopped) return;
                done = true;
                try { Chain(Projectile, Attack); }
                catch (Exception e) { Stop(e); }
            }
        }

        /// <summary>Hands Pinball a bullet built from the round, at the round's position and heading, when its owner holds
        /// Pinball Wizard. True when the chain was started (each bounce still rolls).</summary>
        internal static bool Chain(object projectileAttack, object attack)
        {
            var shooter = attacker.GetValue(attack);
            var body = shooter == null ? null : (BodyOf ?? UnityBody)(shooter);
            if (body == null || !(countOf.Invoke(pinball, new[] { body }) is int stacks) || stacks <= 0) return false;
            var bullet = Activator.CreateInstance(bulletType);
            owner.SetValue(bullet, shooter);
            weapon.SetValue(bullet, inflictor.GetValue(attack));
            foreach (var (from, to) in copies) to.SetValue(bullet, from.GetValue(attack));
            falloff.SetValue(bullet, falloffNone);
            hitEffect.SetValue(bullet, impactEffect.GetValue(projectileAttack));
            var at = (PositionOf ?? UnityPosition)(projectileAttack);
            origin.SetValue(bullet, at);
            aim.SetValue(bullet, (ForwardOf ?? UnityForward)(projectileAttack), null);
            processHitList.Invoke(bullet, new[] { Activator.CreateInstance(hitListType), at, new List<GameObject>() });
            Chains++;
            return true;
        }

        static void Stop(Exception e)
        {
            if (stopped) return;
            stopped = true;
            Preloader.Log.LogWarning($"Pinball Wizard on Phase Round: stopped: {Preloader.Innermost(e).Message} (said once); Phase Round works as before");
        }

        // Unity's answers, kept out of the methods the offline checks run.
        static bool UnityServerActive() => (bool)serverActive.Invoke(null, null);

        static string UnityName(object component)
        {
            var c = component as Component;
            return c ? c.gameObject.name : null;
        }

        static Vector3 UnityPosition(object component) => ((Component)component).transform.position;

        static Vector3 UnityForward(object component) => ((Component)component).transform.forward;

        static object UnityBody(object shooter)
        {
            var go = shooter as GameObject;
            if (!go) return null;
            var b = go.GetComponent(bodyType);
            return b ? b : null;
        }

        static void UnityListen(object projectileAttack, Action onHit)
        {
            var ev = hitEvent.GetValue(projectileAttack) as UnityEvent;
            if (ev == null)
            {
                ev = new UnityEvent();
                hitEvent.SetValue(projectileAttack, ev);
            }
            ev.AddListener(new UnityAction(onHit));
        }
    }
}
