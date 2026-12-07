using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Defibrillator lets "any healing caused by you" crit. It rolls the crit in HealthComponent.Heal from the body on top of
    /// its healing-source stack, which its own hooks fill around each heal source it knows. Four heal sources on game 1.5.x
    /// reach Heal with none of those hooks around them, so they never crit, or roll with whichever body is on top at the
    /// time (inside a hit, the body that was hit). Each now has the body that caused the heal pushed for the length of the
    /// call and popped after it, the way Defib's own hooks do:
    ///   a Drone command's healing nova (the drone), a minion that heals its owner by hitting (the minion), the sodas from
    ///   a Remote Caffeinator machine (the body that bought them, for every soda that purchase sends), and the Nameless boss
    ///   health bar healing itself (the bar's body).
    /// Patched at the first run start. Heals and the crit roll only run on the host.
    /// </summary>
    public static class DefibHealSources
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        const BindingFlags Declared = Any | BindingFlags.DeclaredOnly;
        public const string DefibType = "ThinkInvisible.TinkersSatchel.Defib", StackField = "healingSourceStack";
        public const string NovaType = "EntityStates.Drone.Command.CommandHealNovaPulse", MinionType = "RoR2.MinionHealOwnerOnDamageDealt",
            NamelessType = "RoR2.NamelessHealthBarController", MachineType = "RoR2.VendingMachineBehavior", SodaType = "RoR2.Orbs.VendingMachineOrb";

        static Harmony harmony;
        static PropertyInfo instance, stateBody;
        static FieldInfo stack, minionBody, namelessBody;
        static MethodInfo push, pop;
        static Type bodyType;
        static object buyer;
        static readonly ConditionalWeakTable<object, object> sodaBuyer = new ConditionalWeakTable<object, object>();
        static bool reported;
        public static int Pushed, Errors;
        public static readonly List<string> Covered = new List<string>(), Missed = new List<string>();

        /// <summary>Finds the CharacterBody on an Interactor; the harness swaps in a stand-in lookup.</summary>
        public static Func<object, object> BodyOf;

        public static void Apply(Harmony h, Assembly mod, Assembly game) =>
            FirstRunStart.Then(game, "Defib heal sources", () => Patch(h, mod, game));

        internal static void Patch(Harmony h, Assembly mod, Assembly game)
        {
            harmony = h;
            var defib = mod.GetType(DefibType);
            stack = defib?.GetField(StackField, Any);
            for (var t = defib; t != null && instance == null; t = t.BaseType)
                instance = t.GetProperty("instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly);
            push = stack?.FieldType.GetMethod("Push");
            pop = stack?.FieldType.GetMethod("Pop", Type.EmptyTypes);
            bodyType = game.GetType("RoR2.CharacterBody");
            if (instance == null || push == null || pop == null || !typeof(ICollection).IsAssignableFrom(stack.FieldType) || bodyType == null)
            {
                Preloader.Log.LogWarning("Defib heal sources: Defibrillator's healing-source stack or the game's CharacterBody isn't the expected shape (TinkersSatchel or the game changed?), not applied");
                return;
            }

            Site("Drone command healing nova", () =>
            {
                stateBody = game.GetType("EntityStates.EntityState")?.GetProperty("characterBody", Any);
                return stateBody != null && On(game, NovaType, "FixedUpdate", Type.EmptyTypes, nameof(NovaPrefix), nameof(Popped));
            });
            Site("minion healing its owner", () =>
            {
                minionBody = game.GetType(MinionType)?.GetField("characterBody", Declared);
                return minionBody != null && On(game, MinionType, "HealMasterServer", new[] { typeof(float) }, nameof(MinionPrefix), nameof(Popped));
            });
            Site("Remote Caffeinator sodas", () =>
            {
                var interactor = game.GetType("RoR2.Interactor");
                return interactor != null && Has(game, SodaType, "Begin") && Has(game, SodaType, "OnArrival")
                    && On(game, MachineType, "Vend", new[] { interactor }, nameof(VendPrefix), nameof(VendDone))
                    && On(game, SodaType, "Begin", Type.EmptyTypes, nameof(SodaBegin), null)
                    && On(game, SodaType, "OnArrival", Type.EmptyTypes, nameof(SodaPrefix), nameof(Popped));
            });
            Site("Nameless boss health bar", () =>
            {
                namelessBody = game.GetType(NamelessType)?.GetField("characterBody", Declared);
                var report = game.GetType("RoR2.DamageReport");
                return namelessBody != null && report != null && On(game, NamelessType, "ProcessDeathServer", new[] { report }, nameof(NamelessPrefix), nameof(Popped));
            });

            if (Covered.Count > 0)
                Preloader.Log.LogInfo($"Defib heal sources: {Covered.Count} heal source(s) now roll Defibrillator's crit for the body that caused them: {string.Join(", ", Covered)}");
            foreach (var m in Missed)
                Preloader.Log.LogWarning($"Defib heal sources: {m} isn't the expected shape (the game changed?), left as it was");
        }

        // A site can patch more than one method. If a later step fails, the earlier ones come off again,
        // so a site the log calls "left as it was" really is.
        static readonly List<MethodBase> sitePatched = new List<MethodBase>();

        internal static void Site(string label, Func<bool> patch)
        {
            sitePatched.Clear();
            string why = null;
            try { if (!patch()) why = ""; }
            catch (Exception e) { why = $" ({Preloader.Innermost(e).Message})"; }
            if (why == null) { Covered.Add(label); return; }
            foreach (var m in sitePatched)
                try { harmony.Unpatch(m, HarmonyPatchType.All, harmony.Id); } catch { }
            Missed.Add(label + why);
        }

        static bool Has(Assembly game, string type, string method) =>
            game.GetType(type)?.GetMethod(method, Declared, null, Type.EmptyTypes, null) != null;

        internal static bool On(Assembly game, string type, string method, Type[] args, string prefix, string finalizer)
        {
            var target = game.GetType(type)?.GetMethod(method, Declared, null, args, null);
            if (target == null) return false;
            HarmonyMethod M(string n) => n == null ? null : new HarmonyMethod(typeof(DefibHealSources).GetMethod(n, BindingFlags.NonPublic | BindingFlags.Static));
            harmony.Patch(target, prefix: M(prefix), finalizer: M(finalizer));
            sitePatched.Add(target);
            return true;
        }

        // ---------- the patches: none of them may throw into the game ----------

        static void NovaPrefix(object __instance, out object __state) => __state = Push(() => stateBody.GetValue(__instance, null));
        static void MinionPrefix(object __instance, out object __state) => __state = Push(() => minionBody.GetValue(__instance));
        static void NamelessPrefix(object __instance, out object __state) => __state = Push(() => namelessBody.GetValue(__instance));

        // A purchase sends its sodas from inside Vend (OrbManager.AddOrb starts each one right away); each soda remembers
        // the buyer and pushes it when it arrives.
        static void VendPrefix(object __0)
        {
            try { buyer = __0 == null ? null : BodyOf != null ? BodyOf(__0) : UnityBody(__0); }
            catch (Exception e) { buyer = null; Report(e); }
        }

        static void VendDone() => buyer = null;

        static void SodaBegin(object __instance)
        {
            try
            {
                if (buyer == null) return;
                sodaBuyer.Remove(__instance);
                sodaBuyer.Add(__instance, buyer);
            }
            catch (Exception e) { Report(e); }
        }

        static void SodaPrefix(object __instance, out object __state)
        {
            __state = null;
            try
            {
                if (sodaBuyer.TryGetValue(__instance, out var body)) __state = Push(() => body);
            }
            catch (Exception e) { Report(e); }
        }

        /// <summary>Pops what the prefix pushed. A hook in between that pushed and threw before its own pop leaves its
        /// body above ours, so pop down to ours; if ours is gone (the stack was cleared), leave the stack alone.</summary>
        static void Popped(object __state)
        {
            if (__state == null) return;
            try
            {
                var s = Stack();
                if (!(s is ICollection c) || !((IEnumerable)s).Cast<object>().Any(x => ReferenceEquals(x, __state))) return;
                while (c.Count > 0 && !ReferenceEquals(pop.Invoke(s, null), __state)) { }
            }
            catch (Exception e) { Report(e); }
        }

        static object Push(Func<object> source)
        {
            try
            {
                var body = source();
                if (!Alive(body)) return null;
                var s = Stack();
                if (s == null) return null;
                push.Invoke(s, new[] { body });
                Pushed++;
                return body;
            }
            catch (Exception e)
            {
                Report(e);
                return null;
            }
        }

        static object Stack()
        {
            var defib = instance.GetValue(null, null);
            return defib == null ? null : stack.GetValue(defib);
        }

        static bool Alive(object o) => o is UnityEngine.Object u ? u : o != null;

        // Kept apart so the callers compile without Unity's native calls (the offline harness runs them with stand-ins).
        [MethodImpl(MethodImplOptions.NoInlining)]
        static object UnityBody(object interactor) => ((Component)interactor).GetComponent(bodyType);

        static void Report(Exception e)
        {
            Errors++;
            if (reported) return;
            reported = true;
            Preloader.Log.LogWarning($"Defib heal sources: a heal source's step threw and was skipped (logged once): {Preloader.Innermost(e)}");
        }
    }
}
