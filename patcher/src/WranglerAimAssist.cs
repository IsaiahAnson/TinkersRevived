using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// RC Controller aim assist (#26, off by default). TinkersSatchel's WranglerSenderComponent raycasts straight along the
    /// player's aim ray, so boosted drones and turrets miss whenever the player's crosshair drifts slightly off a moving
    /// enemy. With this on, when a living enemy sits within MaxAngleDeg degrees of the aim ray (within MaxDistance metres
    /// and with clear line of sight against the world), cachedAimPosition snaps to that enemy's core position so boosted
    /// drones track and follow the player's aim. Uses a zero-allocation TeamComponent scan. Patched at the first run start.
    /// </summary>
    public static class WranglerAimAssist
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        public const string SenderType = "ThinkInvisible.TinkersSatchel.WranglerSenderComponent",
            BodyType = "RoR2.CharacterBody", TeamComponentType = "RoR2.TeamComponent", TeamIndexType = "RoR2.TeamIndex",
            LayerIndexType = "RoR2.LayerIndex";
        public const float MaxAngleDeg = 8f, MaxDistance = 200f;

        static FieldInfo bodyField;
        static PropertyInfo cachedAimPos, inputBankProp, teamProp, bodyProp, corePosProp, teamIndexProp;
        static MethodInfo getTeamMembers, linecast;
        static MethodInfo aimOriginGet, aimDirGet;
        static int worldMask = -1;
        static object qtiIgnore;
        static object[] teamValues;
        static bool stopped;
        static readonly object[] one = new object[1];
        static readonly object[] lineArgs = new object[4];
        /// <summary>Physics ticks where RC Controller locked onto an enemy inside the assist cone.</summary>
        public static int Assists;

        // Left null in game, where Unity answers; set by the offline checks.
        internal static Func<Vector3, Vector3, bool> HasLineOfSight;

        public static void Apply(Harmony h, Assembly mod, Assembly game) =>
            FirstRunStart.Then(game, "RC Controller aim assist", () => Patch(h, mod, game));

        internal static void Patch(Harmony h, Assembly mod, Assembly game)
        {
            string why = Resolve(mod, game);
            var fixedUpdate = why == null ? mod.GetType(SenderType).GetMethod("FixedUpdate", Any, null, Type.EmptyTypes, null) : null;
            if (why == null && fixedUpdate == null) why = "RC Controller's sender component has no FixedUpdate (TinkersSatchel changed?)";
            if (why != null)
            {
                Preloader.Log.LogWarning($"RC Controller aim assist: {why}, not applied");
                return;
            }
            stopped = false;
            h.Patch(fixedUpdate, postfix: new HarmonyMethod(typeof(WranglerAimAssist).GetMethod(nameof(FixedUpdatePostfix), BindingFlags.NonPublic | BindingFlags.Static)));
            Preloader.Log.LogInfo($"RC Controller aim assist: boosted drones lock onto enemies within {MaxAngleDeg:0} deg and {MaxDistance:0} m of your aim");
        }

        internal static string Resolve(Assembly mod, Assembly game)
        {
            var sender = mod?.GetType(SenderType);
            if (sender == null) return "RC Controller's sender component isn't there (TinkersSatchel changed?)";
            bodyField = sender.GetField("body", Any);
            cachedAimPos = sender.GetProperty("cachedAimPosition", Any);
            var bodyType = game?.GetType(BodyType);
            var tcType = game?.GetType(TeamComponentType);
            var tiType = game?.GetType(TeamIndexType);
            if (bodyField == null || cachedAimPos?.PropertyType != typeof(Vector3) || cachedAimPos.GetSetMethod(true) == null
                || bodyType == null || tcType == null || tiType == null || !tiType.IsEnum)
                return "RC Controller or the game's team types aren't the expected shape (TinkersSatchel changed?)";

            inputBankProp = bodyType.GetProperty("inputBank", BindingFlags.Public | BindingFlags.Instance);
            teamProp = bodyType.GetProperty("teamComponent", BindingFlags.Public | BindingFlags.Instance);
            corePosProp = bodyType.GetProperty("corePosition", BindingFlags.Public | BindingFlags.Instance);
            bodyProp = tcType.GetProperty("body", BindingFlags.Public | BindingFlags.Instance);
            teamIndexProp = tcType.GetProperty("teamIndex", BindingFlags.Public | BindingFlags.Instance);
            getTeamMembers = tcType.GetMethod("GetTeamMembers", BindingFlags.Public | BindingFlags.Static, null, new[] { tiType }, null);
            var ibType = inputBankProp?.PropertyType;
            aimOriginGet = ibType?.GetProperty("aimOrigin", BindingFlags.Public | BindingFlags.Instance)?.GetGetMethod();
            aimDirGet = ibType?.GetProperty("aimDirection", BindingFlags.Public | BindingFlags.Instance)?.GetGetMethod();
            if (inputBankProp == null || teamProp == null || corePosProp == null || bodyProp == null
                || teamIndexProp == null || getTeamMembers == null || aimOriginGet == null || aimDirGet == null)
                return "the game's body or team members aren't the expected shape (the game changed?)";

            var rawTeams = Enum.GetValues(tiType);
            var usable = new System.Collections.Generic.List<object>(rawTeams.Length);
            foreach (var v in rawTeams)
            {
                int iv = Convert.ToInt32(v);
                if (iv > 0 && Enum.GetName(tiType, v) != "Count") usable.Add(v);
            }
            teamValues = usable.ToArray();
            var physType = Type.GetType("UnityEngine.Physics, UnityEngine.PhysicsModule");
            var qtiType = Type.GetType("UnityEngine.QueryTriggerInteraction, UnityEngine.PhysicsModule");
            qtiIgnore = qtiType != null && qtiType.IsEnum ? Enum.Parse(qtiType, "Ignore") : null;
            linecast = physType != null && qtiType != null
                ? physType.GetMethod("Linecast", BindingFlags.Public | BindingFlags.Static, null,
                    new[] { typeof(Vector3), typeof(Vector3), typeof(int), qtiType }, null)
                : null;
            worldMask = ReadWorldMask(game);
            return null;
        }

        static int ReadWorldMask(Assembly game)
        {
            var li = game?.GetType(LayerIndexType);
            var field = li?.GetField("world", BindingFlags.Public | BindingFlags.Static);
            if (field == null) return -1;
            var box = field.GetValue(null);
            var maskProp = field.FieldType.GetProperty("mask", BindingFlags.Public | BindingFlags.Instance);
            if (maskProp == null) return -1;
            var lm = maskProp.GetValue(box, null);
            return lm is LayerMask m ? (int)m : -1;
        }

        /// <summary>Returns true when a candidate inside the cone and range beats the current best target
        /// (smallest angle first, then closest distance).</summary>
        public static bool IsBetterCandidate(float cosAngle, float distSq, float minCos, float maxDistSq, ref float bestCos, ref float bestDistSq)
        {
            if (distSq <= 1e-4f || distSq > maxDistSq || cosAngle < minCos) return false;
            if (cosAngle > bestCos + 1e-4f || (Mathf.Abs(cosAngle - bestCos) <= 1e-4f && distSq < bestDistSq))
            {
                bestCos = cosAngle;
                bestDistSq = distSq;
                return true;
            }
            return false;
        }

        static void FixedUpdatePostfix(object __instance)
        {
            if (stopped || __instance == null) return;
            try { Assist(__instance); }
            catch (Exception e)
            {
                stopped = true;
                Preloader.Log.LogWarning($"RC Controller aim assist: stopped: {Preloader.Innermost(e).Message} (said once)");
            }
            finally { one[0] = null; Array.Clear(lineArgs, 0, lineArgs.Length); }
        }

        internal static bool Assist(object sender)
        {
            var body = bodyField.GetValue(sender);
            if (body == null || (body is UnityEngine.Object uo && !uo)) return false;
            var ib = inputBankProp.GetValue(body, null);
            var myTc = teamProp.GetValue(body, null);
            if (ib == null || (ib is UnityEngine.Object ibo && !ibo) || myTc == null) return false;

            Vector3 origin = (Vector3)aimOriginGet.Invoke(ib, null);
            Vector3 dir = (Vector3)aimDirGet.Invoke(ib, null);
            if (dir.sqrMagnitude < 1e-4f) return false;
            dir.Normalize();

            var myTeam = teamIndexProp.GetValue(myTc, null);
            int myTeamInt = Convert.ToInt32(myTeam);
            float minCos = Mathf.Cos(MaxAngleDeg * Mathf.Deg2Rad);
            float maxDistSq = MaxDistance * MaxDistance;
            float bestCos = -2f;
            float bestDistSq = float.MaxValue;
            Vector3 bestPos = Vector3.zero;
            bool found = false;

            for (int t = 0; t < teamValues.Length; t++)
            {
                var teamVal = teamValues[t];
                if (Convert.ToInt32(teamVal) == myTeamInt) continue;
                one[0] = teamVal;
                var members = getTeamMembers.Invoke(null, one) as IList;
                if (members == null) continue;
                for (int i = 0; i < members.Count; i++)
                {
                    var tc = members[i];
                    if (tc == null) continue;
                    var candidate = bodyProp.GetValue(tc, null);
                    if (candidate == null || (candidate is UnityEngine.Object co && !co)) continue;
                    Vector3 pos = (Vector3)corePosProp.GetValue(candidate, null);
                    Vector3 to = pos - origin;
                    float distSq = to.sqrMagnitude;
                    if (distSq <= 1e-4f || distSq > maxDistSq) continue;
                    float cos = Vector3.Dot(to / Mathf.Sqrt(distSq), dir);
                    float prevCos = bestCos, prevDistSq = bestDistSq;
                    if (!IsBetterCandidate(cos, distSq, minCos, maxDistSq, ref prevCos, ref prevDistSq)) continue;
                    if (!ClearSight(origin, pos)) continue;
                    bestCos = prevCos;
                    bestDistSq = prevDistSq;
                    bestPos = pos;
                    found = true;
                }
            }

            if (!found) return false;
            cachedAimPos.SetValue(sender, bestPos, null);
            Assists++;
            return true;
        }

        static bool ClearSight(Vector3 from, Vector3 to)
        {
            if (HasLineOfSight != null) return HasLineOfSight(from, to);
            if (worldMask == -1 || linecast == null || qtiIgnore == null) return true;
            lineArgs[0] = from;
            lineArgs[1] = to;
            lineArgs[2] = worldMask;
            lineArgs[3] = qtiIgnore;
            return !(bool)linecast.Invoke(null, lineArgs);
        }
    }
}
