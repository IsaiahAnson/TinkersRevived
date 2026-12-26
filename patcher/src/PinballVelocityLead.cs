using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Pinball Wizard velocity-leading curveballs (#24, off by default). TinkersSatchel's bouncing projectile aims straight at
    /// where its target is now every physics tick. With this on, the projectile leads moving targets using the target's
    /// current velocity (CharacterMotor.velocity or Rigidbody.velocity), capped at MaxLeadSeconds ahead, while keeping the
    /// projectile's original speed unchanged. Falls back to straight-line homing when the target is still or unreachable.
    /// Patched at the first run start. Every PC: each PC updates the projectile toward the target synced by the host.
    /// </summary>
    public static class PinballVelocityLead
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        public const string ControllerType = "ThinkInvisible.TinkersSatchel.PinballProjectileController",
            ProjectileType = "RoR2.Projectile.ProjectileController", MotorType = "RoR2.CharacterMotor";
        public const float MaxLeadSeconds = 2f;

        static FieldInfo currTarget, origSpeed, projectile, rigidbodyField;
        static FieldInfo motorVelocity;
        static Type motorType, rigidbodyType;
        static PropertyInfo rbVelocity;
        static bool stopped;
        /// <summary>Physics ticks where a bouncing projectile led a moving target.</summary>
        public static int Leads;

        // Left null in game, where Unity answers; set by the offline checks.
        internal static Func<object, Vector3> TargetPosOf, ShooterPosOf, TargetVelOf;
        internal static Action<object, Vector3> SetVelocity;

        public static void Apply(Harmony h, Assembly mod, Assembly game) =>
            FirstRunStart.Then(game, "Pinball Wizard velocity lead", () => Patch(h, mod, game));

        internal static void Patch(Harmony h, Assembly mod, Assembly game)
        {
            string why = Resolve(mod, game);
            var fixedUpdate = why == null ? mod.GetType(ControllerType).GetMethod("FixedUpdate", Any, null, Type.EmptyTypes, null) : null;
            if (why == null && fixedUpdate == null) why = "Pinball Wizard's projectile controller has no FixedUpdate (TinkersSatchel changed?)";
            if (why != null)
            {
                Preloader.Log.LogWarning($"Pinball Wizard velocity lead: {why}, not applied");
                return;
            }
            stopped = false;
            h.Patch(fixedUpdate, postfix: new HarmonyMethod(typeof(PinballVelocityLead).GetMethod(nameof(FixedUpdatePostfix), BindingFlags.NonPublic | BindingFlags.Static)));
            Preloader.Log.LogInfo("Pinball Wizard velocity lead: bouncing projectiles lead moving targets using their velocity");
        }

        internal static string Resolve(Assembly mod, Assembly game)
        {
            var ctrl = mod?.GetType(ControllerType);
            if (ctrl == null) return "Pinball Wizard's projectile controller isn't there (TinkersSatchel changed?)";
            currTarget = ctrl.GetField("currTarget", Any);
            origSpeed = ctrl.GetField("origSpeed", Any);
            projectile = ctrl.GetField("projectile", Any);
            var projType = game?.GetType(ProjectileType);
            rigidbodyField = projType?.GetField("rigidbody", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            motorType = game?.GetType(MotorType);
            motorVelocity = motorType?.GetField("velocity", BindingFlags.Public | BindingFlags.Instance);
            rigidbodyType = rigidbodyField?.FieldType;
            rbVelocity = rigidbodyType?.GetProperty("velocity", BindingFlags.Public | BindingFlags.Instance);
            if (currTarget == null || origSpeed?.FieldType != typeof(float) || projectile == null || rigidbodyField == null || rbVelocity == null)
                return "Pinball Wizard's projectile fields aren't the expected shape (TinkersSatchel changed?)";
            return null;
        }

        /// <summary>Computes the predicted intercept point for a constant-speed projectile aiming at a moving target.
        /// Clamps lead time to [0, maxLeadSeconds] and falls back to straight-line pursuit when no positive root exists.</summary>
        public static Vector3 InterceptPoint(Vector3 shooterPos, float speed, Vector3 targetPos, Vector3 targetVel, float maxLeadSeconds = MaxLeadSeconds)
        {
            if (speed <= 0.01f || maxLeadSeconds <= 0f || targetVel.sqrMagnitude < 1e-4f) return targetPos;
            Vector3 r = targetPos - shooterPos;
            float distSq = r.sqrMagnitude;
            if (distSq < 1e-4f) return targetPos;

            float a = Vector3.Dot(targetVel, targetVel) - speed * speed;
            float b = 2f * Vector3.Dot(r, targetVel);
            float t;
            if (Mathf.Abs(a) < 1e-4f)
            {
                t = Mathf.Abs(b) > 1e-4f ? -distSq / b : 0f;
            }
            else
            {
                float disc = b * b - 4f * a * distSq;
                if (disc < 0f)
                {
                    t = Mathf.Sqrt(distSq) / speed;
                }
                else
                {
                    float s = Mathf.Sqrt(disc);
                    float t1 = (-b - s) / (2f * a);
                    float t2 = (-b + s) / (2f * a);
                    if (t1 > 1e-4f && t2 > 1e-4f) t = Mathf.Min(t1, t2);
                    else if (t1 > 1e-4f) t = t1;
                    else if (t2 > 1e-4f) t = t2;
                    else t = Mathf.Sqrt(distSq) / speed;
                }
            }
            if (t <= 0f || float.IsNaN(t) || float.IsInfinity(t)) return targetPos;
            if (t > maxLeadSeconds) t = maxLeadSeconds;
            return targetPos + targetVel * t;
        }

        static void FixedUpdatePostfix(object __instance)
        {
            if (stopped || __instance == null) return;
            try { Lead(__instance); }
            catch (Exception e)
            {
                stopped = true;
                Preloader.Log.LogWarning($"Pinball Wizard velocity lead: stopped: {Preloader.Innermost(e).Message} (said once)");
            }
        }

        internal static bool Lead(object controller)
        {
            var target = currTarget.GetValue(controller);
            if (target == null || (target is UnityEngine.Object uo && !uo)) return false;
            float speed = (float)origSpeed.GetValue(controller);
            if (speed <= 0.01f) return false;
            var proj = projectile.GetValue(controller);
            if (proj == null && SetVelocity == null) return false;
            var rb = SetVelocity == null ? rigidbodyField.GetValue(proj) : null;
            if (SetVelocity == null && (rb == null || (rb is UnityEngine.Object rbo && !rbo))) return false;

            Vector3 vel = TargetVelOf != null ? TargetVelOf(target) : ReadVelocity(target as GameObject);
            if (vel.sqrMagnitude < 0.01f) return false;

            Vector3 shooterPos = ShooterPosOf != null ? ShooterPosOf(controller) : ((Component)controller).transform.position;
            Vector3 targetPos = TargetPosOf != null ? TargetPosOf(target) : ((GameObject)target).transform.position;
            Vector3 predicted = InterceptPoint(shooterPos, speed, targetPos, vel, MaxLeadSeconds);
            Vector3 delta = predicted - shooterPos;
            if (delta.sqrMagnitude < 1e-6f) return false;

            Vector3 newVel = delta.normalized * speed;
            if (SetVelocity != null) SetVelocity(controller, newVel);
            else rbVelocity.SetValue(rb, newVel, null);
            Leads++;
            return true;
        }

        static Vector3 ReadVelocity(GameObject target)
        {
            if (!target) return Vector3.zero;
            if (motorType != null && motorVelocity != null)
            {
                var motor = target.GetComponent(motorType);
                if (motor != null) return (Vector3)motorVelocity.GetValue(motor);
            }
            var body = rigidbodyType != null ? target.GetComponent(rigidbodyType) : null;
            return body != null ? (Vector3)rbVelocity.GetValue(body, null) : Vector3.zero;
        }
    }
}
