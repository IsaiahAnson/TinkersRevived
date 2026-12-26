using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.ExceptionServices;
using HarmonyLib;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Nautilus Protocol's detonation (#26). The item's text says the pinged drone takes 50% of its maximum health. Its
    /// detonation works out half the drone's full health, then hits the drone with twice that, which the player team's
    /// friendly-fire scaling (0.5) halves back. But that hit also goes through every other step of the game's damage
    /// sum: the drone's own Crowbar, Focus Crystal, Delicate Watch, Voidsent Flame, Death Mark and Lunar Ruin raise it, and
    /// Shattering Justice and Symbiotic Scorpion debuff the drone itself. Engineer's turrets copy their owner's items, so
    /// the self-hit drifts from half. With this on, the self-hit carries the game's own BypassDamageCalculations flag
    /// (which skips friendly-fire scaling and that whole sum) and deals the half once: exactly 50% of the drone's full
    /// health. The attacker stays the drone, as TinkersSatchel wrote it. The blast on enemies is unchanged. Detonations run
    /// on the host. Patched at the first run start.
    /// </summary>
    public static class NautilusExactSelfHit
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public const string TrackerType = "ThinkInvisible.TinkersSatchel.NautilusTrackerComponent", Method = "Detonate",
            HealthType = "RoR2.HealthComponent", InfoType = "RoR2.DamageInfo", Flag = "BypassDamageCalculations";

        static MethodInfo takeDamage;
        static FieldInfo damageField, damageTypeField, extendedField;
        static object flag;
        static int changed;
        static string misfit;
        static bool stopped;
        /// <summary>Self-hits dealt exactly, and ones that fell back to TinkersSatchel's own hit.</summary>
        public static int Exact, Fallbacks;

        public static void Apply(Harmony h, Assembly mod, Assembly game) =>
            FirstRunStart.Then(game, "Nautilus exact self-hit", () => Patch(h, mod, game));

        internal static void Patch(Harmony h, Assembly mod, Assembly game)
        {
            var m = mod?.GetType(TrackerType)?.GetMethod(Method, Any, null, Type.EmptyTypes, null);
            string why = m == null ? "Nautilus Protocol's detonation isn't there (TinkersSatchel changed?)" : Resolve(game);
            if (why != null)
            {
                Preloader.Log.LogWarning($"Nautilus exact self-hit: {why}, not applied");
                return;
            }
            int before = changed;
            misfit = null;
            stopped = false;
            h.Patch(m, transpiler: new HarmonyMethod(typeof(NautilusExactSelfHit).GetMethod(nameof(Transpiler), BindingFlags.NonPublic | BindingFlags.Static)));
            if (changed == before)
            {
                h.Unpatch(m, HarmonyPatchType.Transpiler, h.Id);
                Preloader.Log.LogWarning($"Nautilus exact self-hit: {misfit ?? "the detonation didn't change"} (TinkersSatchel changed?), not applied");
                return;
            }
            Preloader.Log.LogInfo("Nautilus exact self-hit: a Nautilus Protocol detonation takes exactly 50% of the drone's full health, without the drone's own damage items and debuffs");
        }

        /// <summary>The game's members the exact hit needs, or why they aren't there.</summary>
        internal static string Resolve(Assembly game)
        {
            var health = game?.GetType(HealthType);
            var info = game?.GetType(InfoType);
            takeDamage = info == null ? null : health?.GetMethod("TakeDamage", BindingFlags.Public | BindingFlags.Instance, null, new[] { info }, null);
            damageField = info?.GetField("damage", BindingFlags.Public | BindingFlags.Instance);
            damageTypeField = info?.GetField("damageType", BindingFlags.Public | BindingFlags.Instance);
            extendedField = damageTypeField?.FieldType.IsValueType == true ? damageTypeField.FieldType.GetField("damageTypeExtended", BindingFlags.Public | BindingFlags.Instance) : null;
            var extended = extendedField?.FieldType;
            flag = extended != null && extended.IsEnum && Enum.IsDefined(extended, Flag) ? Enum.Parse(extended, Flag) : null;
            return takeDamage == null || damageField?.FieldType != typeof(float) || flag == null
                ? "the game's damage info has no BypassDamageCalculations flag or isn't the expected shape (the game changed?)" : null;
        }

        /// <summary>The self-hit's "x 2" becomes "x 1", and its TakeDamage call becomes SelfHit (same two values on the stack).
        /// Both are changed in place, so labels and blocks stay where they were.</summary>
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var list = instructions.ToList();
            misfit = Misfit(list, out int factor, out int call);
            if (misfit != null) return list;
            list[factor].operand = 1f;
            list[call].opcode = OpCodes.Call;
            list[call].operand = typeof(NautilusExactSelfHit).GetMethod(nameof(SelfHit));
            changed++;
            return list;
        }

        /// <summary>Null when the detonation has one TakeDamage call and, before it, one store of the hit's damage as
        /// "value x 2" (ldc.r4 2; mul; stfld DamageInfo.damage); otherwise why not.</summary>
        internal static string Misfit(List<CodeInstruction> list, out int factor, out int call)
        {
            factor = call = -1;
            var calls = Enumerable.Range(0, list.Count).Where(i => (list[i].opcode == OpCodes.Callvirt || list[i].opcode == OpCodes.Call)
                && list[i].operand is MethodInfo mi && mi.Name == "TakeDamage" && mi.DeclaringType?.FullName == HealthType).ToList();
            if (calls.Count != 1) return $"the detonation calls TakeDamage {calls.Count} times, expected 1";
            var stores = Enumerable.Range(0, list.Count).Where(i => list[i].opcode == OpCodes.Stfld && list[i].operand is FieldInfo f
                && f.Name == "damage" && f.DeclaringType?.FullName == InfoType).ToList();
            if (stores.Count != 1) return $"the detonation sets a hit's damage {stores.Count} times, expected 1";
            int s = stores[0];
            if (s < 2 || s > calls[0] || list[s - 1].opcode != OpCodes.Mul || list[s - 2].opcode != OpCodes.Ldc_R4
                || !(list[s - 2].operand is float two) || two != 2f)
                return "the detonation doesn't set the self-hit's damage as a value x 2 before the hit";
            factor = s - 2;
            call = calls[0];
            return null;
        }

        /// <summary>Takes the place of TinkersSatchel's TakeDamage call: adds BypassDamageCalculations, so the half it now
        /// carries is dealt as is. If the flag can't be added, the damage is doubled back and the hit goes in as
        /// TinkersSatchel wrote it.</summary>
        public static void SelfHit(object healthComponent, object damageInfo)
        {
            bool exact = false;
            if (!stopped && damageInfo != null)
            {
                try { exact = Mark(damageInfo); }
                catch (Exception e) { Stop(e); }
            }
            if (exact) Exact++;
            else if (damageInfo != null)
            {
                damageField.SetValue(damageInfo, (float)damageField.GetValue(damageInfo) * 2f);
                Fallbacks++;
            }
            if (healthComponent == null) throw new NullReferenceException();
            try { takeDamage.Invoke(healthComponent, new[] { damageInfo }); }
            catch (TargetInvocationException e) when (e.InnerException != null) { ExceptionDispatchInfo.Capture(e.InnerException).Throw(); }
        }

        /// <summary>Adds BypassDamageCalculations to the hit's extended damage type, keeping the flags already there.</summary>
        internal static bool Mark(object damageInfo)
        {
            var combo = damageTypeField.GetValue(damageInfo);
            ulong current = Convert.ToUInt64(extendedField.GetValue(combo)), add = Convert.ToUInt64(flag);
            extendedField.SetValue(combo, Enum.ToObject(extendedField.FieldType, current | add));
            damageTypeField.SetValue(damageInfo, combo);
            return true;
        }

        static void Stop(Exception e)
        {
            if (stopped) return;
            stopped = true;
            Preloader.Log.LogWarning($"Nautilus exact self-hit: stopped: {Preloader.Innermost(e).Message} (said once); detonations hit the drone as before");
        }
    }
}
