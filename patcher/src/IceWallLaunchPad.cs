using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Go-Faster Stripes on Artificer (#30), opt-in. TinkersSatchel 6.0.1 teleports Artificer onto her Ice Wall, which its
    /// author marked as a stand-in for a tilted launch pad. With GoFasterIceWallLaunchPad on, the teleport is skipped and
    /// each Ice Wall pillar becomes a launch pad while it lasts: a player-team body that runs into it is thrown up and
    /// forward along its own heading, with air control and no fall damage, at most once every 0.75 s. Enemies aren't
    /// launched, and only walls whose owner holds Go-Faster Stripes get pads. Works like the game's own jump pad: each PC
    /// sets the speed of the bodies it controls, and the host gives the fall-damage protection (IgnoreFallDamage).
    /// </summary>
    public static class IceWallLaunchPad
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public const string Handler = "PrepWall_OnExit", PrepWallType = "EntityStates.Mage.Weapon.PrepWall",
            WalkerType = "RoR2.Projectile.ProjectileMageFirewallWalkerController";
        public const float UpSpeed = 25f, ForwardSpeed = 15f, MaxScale = 2f, Cooldown = 0.75f, Reach = 1.5f;
        internal static float Frac = 0.5f;

        public static void Apply(Harmony h, Assembly mod, Assembly game) =>
            FirstRunStart.Then(game, "Ice Wall launch pad", () => Patch(h, mod, game));

        internal static void Patch(Harmony h, Assembly mod, Assembly game)
        {
            string why = GoFasterItem.Find(mod);
            var handler = mod?.GetType(GoFasterItem.ItemType)?.GetMethod(Handler, Any);
            if (why == null && (handler == null || handler.GetParameters().Length != 2)) why = "Go-Faster Stripes' Ice Wall hook isn't the expected shape";
            var pillar = why == null ? Pillar(game, out why) : null;
            if (why != null)
            {
                Preloader.Log.LogWarning($"Ice Wall launch pad: {why} (TinkersSatchel or the game changed?), not applied; the teleport stays");
                return;
            }
            Pad.Setup(game);
            pillar.AddComponent<Pad>();
            h.Patch(handler, prefix: new HarmonyMethod(typeof(IceWallLaunchPad).GetMethod(nameof(SkipTeleport), BindingFlags.NonPublic | BindingFlags.Static)));
            Preloader.Log.LogInfo("Ice Wall launch pad: with Go-Faster Stripes, Artificer's Ice Wall pillars launch players instead of teleporting her");
        }

        /// <summary>Runs the game's own OnExit and skips TinkersSatchel's teleport after it.</summary>
        static bool SkipTeleport(object orig, object self)
        {
            ((Delegate)orig).DynamicInvoke(self);
            return false;
        }

        /// <summary>The Ice Wall pillar prefab: PrepWall's projectile (the walker that lays the wall) and its pillar prefab.</summary>
        static GameObject Pillar(Assembly game, out string why)
        {
            why = "Artificer's Ice Wall pillar isn't the expected shape";
            var walker = game?.GetType(PrepWallType)?.GetField("projectilePrefab", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as GameObject;
            var walkerType = game?.GetType(WalkerType);
            var field = walkerType?.GetField("firePillarPrefab", Any);
            return (object)walker == null || field == null ? null : PillarOf(walker, walkerType, field, ref why);
        }

        /// <summary>The Unity half of Pillar (kept apart so the lookups before it can run without the engine).</summary>
        static GameObject PillarOf(GameObject walker, Type walkerType, FieldInfo field, ref string why)
        {
            var controller = walker.GetComponent(walkerType);
            var pillar = controller == null ? null : field.GetValue(controller) as GameObject;
            if (pillar == null) return null;
            if (pillar.GetComponent<Pad>() != null)
            {
                why = "the Ice Wall pillar already has a launch pad";
                return null;
            }
            why = null;
            return pillar;
        }

        /// <summary>Launch speed scale for a wall whose owner has this many stacks: 1 + BuffFrac x frac x (stacks - 1), at most double.</summary>
        internal static float Scale(int stacks, float buffFrac, float frac) =>
            stacks <= 0 ? 0f : Math.Min(MaxScale, 1f + buffFrac * frac * (stacks - 1));

        /// <summary>Launch velocity: up, plus forward along the flat heading (or the facing when it barely moves).</summary>
        internal static Vector3 Launch(Vector3 velocity, Vector3 facing, float scale)
        {
            var flat = new Vector3(velocity.x, 0f, velocity.z);
            if (flat.sqrMagnitude < 4f) flat = new Vector3(facing.x, 0f, facing.z);
            var heading = flat.sqrMagnitude > 1e-6f ? flat.normalized : Vector3.zero;
            return (Vector3.up * UpSpeed + heading * ForwardSpeed) * scale;
        }

        /// <summary>How long the fall-damage protection lasts: the flight up and down, plus a margin.</summary>
        internal static float Protection(float upSpeed, float gravity) => 2f * upSpeed / Math.Max(1f, Math.Abs(gravity)) + 1.5f;

        /// <summary>On each spawned Ice Wall pillar. Skips the prefab asset itself.</summary>
        public sealed class Pad : MonoBehaviour
        {
            static Type bodyType, colliderType, physicsType;
            static PropertyInfo footPosition, teamIndex, motorAuthority, gravity, bounds;
            static FieldInfo bodies, ownerField, airControl, fallBuff;
            static MemberInfo teamComponent, characterMotor, characterDirection, velocity, forward, motor;
            static MethodInfo addTimedBuff, forceUnground, isServer;
            static readonly Dictionary<object, float> lastLaunch = new Dictionary<object, float>();
            static bool warned;
            Component controller;

            internal static void Setup(Assembly game)
            {
                bodyType = game.GetType("RoR2.CharacterBody");
                var motorType = game.GetType("RoR2.CharacterMotor");
                var teamType = game.GetType("RoR2.TeamComponent");
                colliderType = Type.GetType("UnityEngine.Collider, UnityEngine.PhysicsModule");
                physicsType = Type.GetType("UnityEngine.Physics, UnityEngine.PhysicsModule");
                bodies = bodyType.GetField("readOnlyInstancesList", BindingFlags.Public | BindingFlags.Static);
                footPosition = bodyType.GetProperty("footPosition", Any);
                teamComponent = Member(bodyType, "teamComponent");
                characterMotor = Member(bodyType, "characterMotor");
                characterDirection = Member(bodyType, "characterDirection");
                addTimedBuff = bodyType.GetMethod("AddTimedBuff", Any, null, new[] { game.GetType("RoR2.BuffDef"), typeof(float) }, null);
                teamIndex = teamType.GetProperty("teamIndex", Any);
                motorAuthority = motorType.GetProperty("hasEffectiveAuthority", Any);
                velocity = Member(motorType, "velocity");
                airControl = motorType.GetField("disableAirControlUntilCollision", Any);
                motor = Member(motorType, "Motor");
                forward = Member(game.GetType("RoR2.CharacterDirection"), "forward");
                ownerField = game.GetType("RoR2.Projectile.ProjectileController").GetField("owner", Any);
                fallBuff = game.GetType("RoR2.JunkContent+Buffs")?.GetField("IgnoreFallDamage", BindingFlags.Public | BindingFlags.Static);
                gravity = physicsType?.GetProperty("gravity", BindingFlags.Public | BindingFlags.Static);
                bounds = colliderType?.GetProperty("bounds");
                isServer = Type.GetType("UnityEngine.Networking.NetworkServer, com.unity.multiplayer-hlapi.Runtime")?.GetProperty("active", BindingFlags.Public | BindingFlags.Static)?.GetGetMethod();
                if (new object[] { bodies, footPosition, teamComponent, characterMotor, addTimedBuff, teamIndex, motorAuthority, velocity, airControl, motor, ownerField, fallBuff, bounds, isServer }.Any(x => x == null))
                    throw new InvalidOperationException("a member the launch pad uses isn't there");
            }

            void Awake()
            {
                if (!gameObject.scene.IsValid()) { enabled = false; return; }
                controller = GetComponent(ownerField.DeclaringType);
            }

            void FixedUpdate()
            {
                try { Tick(); }
                catch (Exception e)
                {
                    if (!warned) { warned = true; Preloader.Log.LogWarning($"Ice Wall launch pad: a pad stopped: {Preloader.Innermost(e).Message} (said once)"); }
                    enabled = false;
                }
            }

            void Tick()
            {
                var owner = controller == null ? null : ownerField.GetValue(controller) as GameObject;
                var ownerBody = owner == null ? null : owner.GetComponent(bodyType);
                int stacks = ownerBody == null ? 0 : GoFasterItem.Count(ownerBody);
                if (stacks <= 0) return;
                var area = Area();
                if (area.size == Vector3.zero) return;
                float scale = Scale(stacks, GoFasterItem.BuffFrac(), Frac);
                bool server = (bool)isServer.Invoke(null, null);
                foreach (Component body in (IEnumerable)bodies.GetValue(null))
                {
                    if (body == null || !area.Contains(body.transform.position) && !area.Contains((Vector3)footPosition.GetValue(body, null))) continue;
                    var team = Get(teamComponent, body);
                    var motorComponent = Get(characterMotor, body);
                    if (team == null || motorComponent == null || Convert.ToInt32(teamIndex.GetValue(team, null)) != 1) continue;   // TeamIndex.Player
                    if (lastLaunch.TryGetValue(body, out float last) && Time.time - last < Cooldown) continue;
                    lastLaunch[body] = Time.time;
                    var launch = Launch((Vector3)Get(velocity, motorComponent), Facing(body), scale);
                    if (server)
                    {
                        float g = gravity == null ? -30f : ((Vector3)gravity.GetValue(null, null)).y;
                        addTimedBuff.Invoke(body, new[] { fallBuff.GetValue(null), (object)Protection(launch.y, g) });
                    }
                    if ((bool)motorAuthority.GetValue(motorComponent, null))
                    {
                        Set(velocity, motorComponent, launch);
                        airControl.SetValue(motorComponent, false);
                        var kinematic = Get(motor, motorComponent);
                        var unground = kinematic?.GetType().GetMethod("ForceUnground");
                        unground?.Invoke(kinematic, unground.GetParameters().Select(p => p.HasDefaultValue ? p.DefaultValue : (p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null)).ToArray());
                    }
                }
                if (lastLaunch.Count > 64)
                    foreach (var stale in lastLaunch.Where(p => (p.Key as UnityEngine.Object) == null || Time.time - p.Value > 10f).Select(p => p.Key).ToList())
                        lastLaunch.Remove(stale);
            }

            /// <summary>The pillar's colliders, grown by Reach so running into the pillar counts.</summary>
            Bounds Area()
            {
                var area = new Bounds();
                bool any = false;
                foreach (var c in GetComponentsInChildren(colliderType))
                {
                    var b = (Bounds)bounds.GetValue(c, null);
                    if (!any) { area = b; any = true; } else area.Encapsulate(b);
                }
                if (any) area.Expand(Reach * 2f);
                return area;
            }

            Vector3 Facing(Component body)
            {
                var direction = Get(characterDirection, body);
                return direction != null && forward != null ? (Vector3)Get(forward, direction) : body.transform.forward;
            }

            static MemberInfo Member(Type t, string name) => (MemberInfo)t?.GetField(name, Any) ?? t?.GetProperty(name, Any);
            static object Get(MemberInfo m, object o) => m == null || o == null ? null : m is FieldInfo f ? f.GetValue(o) : ((PropertyInfo)m).GetValue(o, null);
            static void Set(MemberInfo m, object o, object v) { if (m is FieldInfo f) f.SetValue(o, v); else ((PropertyInfo)m).SetValue(o, v, null); }
        }
    }
}
