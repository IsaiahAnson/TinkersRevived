// Opt-in ideas #24 (Pinball Wizard velocity-leading curveballs) and #26 (RC Controller aim assist).
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TinkersSatchelUnofficialPatch;
using UnityEngine;
using Cecil = Mono.Cecil;

namespace PatchTest
{
    public static partial class Program
    {
        static void OptInIdeas(Assembly me, Assembly other)
        {
            // ---------- #24 Pinball Wizard velocity lead ----------
            var shooter = Vector3.zero;
            var target = new Vector3(0f, 0f, 20f);
            Check("pinball-lead: stationary target returns exact current position",
                (PinballVelocityLead.InterceptPoint(shooter, 20f, target, Vector3.zero) - target).sqrMagnitude < 1e-6f);

            var movingVel = new Vector3(10f, 0f, 0f);
            var pred = PinballVelocityLead.InterceptPoint(shooter, 20f, target, movingVel);
            float tLead = (pred.x - target.x) / movingVel.x;
            float projDist = (pred - shooter).magnitude;
            Check("pinball-lead: perpendicularly moving target leads to exact intercept (|pred - shooter| == speed * t)",
                tLead > 0.9f && tLead < 1.3f && Math.Abs(projDist - 20f * tLead) < 0.05f && Math.Abs(pred.z - 20f) < 1e-4f);

            var capped = PinballVelocityLead.InterceptPoint(shooter, 10f, new Vector3(0f, 0f, 100f), new Vector3(15f, 0f, 0f), 2f);
            Check("pinball-lead: lead time clamps to maxLeadSeconds (2 s)",
                Math.Abs((capped.x - 0f) - 30f) < 0.01f);

            Check("pinball-lead: missing TinkersSatchel type is refused cleanly",
                PinballVelocityLead.Resolve(other, me) == "Pinball Wizard's projectile controller isn't there (TinkersSatchel changed?)");

            // ---------- #26 RC Controller aim assist ----------
            float minCos = Mathf.Cos(WranglerAimAssist.MaxAngleDeg * Mathf.Deg2Rad);
            float maxDistSq = WranglerAimAssist.MaxDistance * WranglerAimAssist.MaxDistance;
            float bestCos = -2f, bestDist = float.MaxValue;
            Check("wrangler-assist: target inside 8 deg and 200 m is accepted",
                WranglerAimAssist.IsBetterCandidate(Mathf.Cos(4f * Mathf.Deg2Rad), 100f, minCos, maxDistSq, ref bestCos, ref bestDist));
            Check("wrangler-assist: target outside 8 deg is rejected",
                !WranglerAimAssist.IsBetterCandidate(Mathf.Cos(12f * Mathf.Deg2Rad), 25f, minCos, maxDistSq, ref bestCos, ref bestDist));
            Check("wrangler-assist: target beyond 200 m is rejected",
                !WranglerAimAssist.IsBetterCandidate(1f, 201f * 201f, minCos, maxDistSq, ref bestCos, ref bestDist));
            Check("wrangler-assist: smaller angle beats closer off-axis target",
                WranglerAimAssist.IsBetterCandidate(Mathf.Cos(1f * Mathf.Deg2Rad), 10000f, minCos, maxDistSq, ref bestCos, ref bestDist)
                && !WranglerAimAssist.IsBetterCandidate(Mathf.Cos(3f * Mathf.Deg2Rad), 100f, minCos, maxDistSq, ref bestCos, ref bestDist));
            Check("wrangler-assist: missing TinkersSatchel type is refused cleanly",
                WranglerAimAssist.Resolve(other, me) == "RC Controller's sender component isn't there (TinkersSatchel changed?)");

            // ---------- Real DLL shape checks ----------
            Real("opt-in real: TinkersSatchel", Plugin("TinkersSatchel.dll"), m =>
            {
                var ppc = m.GetType(PinballVelocityLead.ControllerType);
                Check("pinball-lead real: PinballProjectileController has FixedUpdate, currTarget, origSpeed, projectile",
                    ppc?.Methods.Any(x => x.Name == "FixedUpdate" && x.Parameters.Count == 0) == true
                    && ppc.Fields.Any(f => f.Name == "currTarget")
                    && ppc.Fields.Any(f => f.Name == "origSpeed" && f.FieldType.FullName == "System.Single")
                    && ppc.Fields.Any(f => f.Name == "projectile"));
                var ws = m.GetType(WranglerAimAssist.SenderType);
                Check("wrangler-assist real: WranglerSenderComponent has FixedUpdate, body, cachedAimPosition setter",
                    ws?.Methods.Any(x => x.Name == "FixedUpdate" && x.Parameters.Count == 0) == true
                    && ws.Fields.Any(f => f.Name == "body")
                    && ws.Properties.Any(p => p.Name == "cachedAimPosition" && p.SetMethod != null));
            });

            Real("opt-in real: RoR2", GameDll("RoR2.dll"), gm =>
            {
                var pc = gm.GetType(PinballVelocityLead.ProjectileType);
                Check("pinball-lead real: ProjectileController.rigidbody and CharacterMotor.velocity exist",
                    pc?.Fields.Any(f => f.Name == "rigidbody") == true
                    && gm.GetType(PinballVelocityLead.MotorType)?.Fields.Any(f => f.Name == "velocity" && f.FieldType.FullName == "UnityEngine.Vector3") == true);
                var cb = gm.GetType(WranglerAimAssist.BodyType);
                var tc = gm.GetType(WranglerAimAssist.TeamComponentType);
                var ti = gm.GetType(WranglerAimAssist.TeamIndexType);
                Check("wrangler-assist real: CharacterBody/TeamComponent/TeamIndex/LayerIndex members exist",
                    cb?.Properties.Any(p => p.Name == "inputBank") == true
                    && cb.Properties.Any(p => p.Name == "teamComponent") == true
                    && cb.Properties.Any(p => p.Name == "corePosition") == true
                    && tc?.Methods.Any(x => x.Name == "GetTeamMembers" && x.IsStatic) == true
                    && ti?.IsEnum == true
                    && ti.Fields.Any(f => f.Name == "Neutral" && Convert.ToInt32(f.Constant) == 0)
                    && ti.Fields.Any(f => f.Name == "Count")
                    && gm.GetType(WranglerAimAssist.LayerIndexType)?.Fields.Any(f => f.Name == "world" && f.IsStatic) == true);
            });

            Real("opt-in real: UnityEngine.PhysicsModule", GameDll("UnityEngine.PhysicsModule.dll"), pm =>
            {
                Check("opt-in real: Rigidbody.velocity and Physics.Linecast(Vector3,Vector3,int,QueryTriggerInteraction) exist",
                    pm.GetType("UnityEngine.Rigidbody")?.Properties.Any(p => p.Name == "velocity" && p.GetMethod?.IsPublic == true && p.SetMethod?.IsPublic == true) == true
                    && pm.GetType("UnityEngine.Physics")?.Methods.Any(x => x.Name == "Linecast"
                        && Params(x) == "UnityEngine.Vector3,UnityEngine.Vector3,System.Int32,UnityEngine.QueryTriggerInteraction") == true);
            });
        }
    }
}
