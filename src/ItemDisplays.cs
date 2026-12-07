using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Item displays on newer survivors (#31). TinkersSatchel 6.0.1 gives each item display rules for the 13 survivors it
    /// knew, keyed by body name in an R2API ItemDisplayRuleDict (displayRules.Add("CommandoBody", ...)), so a survivor added
    /// since shows none of its items. Each item hands that dictionary itself to R2API (new CustomItem(def, displayRules)),
    /// and R2API reads it when the game builds its item display rule sets, after every plugin has started. A postfix on
    /// TinkersSatchelPlugin.Awake, which runs once every item is set up, adds one more body to each dictionary in
    /// TinkersSatchel's own shape: a parented copy of the item's idrPrefab on one bone. An item turned off in TinkersSatchel's
    /// config has no instance and is skipped; a body the item already has rules for is left as it is. Not deferred to the
    /// first run start like the others: by then R2API has used the dictionaries. Visuals only. Every PC: each PC builds its
    /// own displays.
    /// </summary>
    public static class ItemDisplays
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        public const string Namespace = "ThinkInvisible.TinkersSatchel.", PluginType = Namespace + "TinkersSatchelPlugin", Hook = "Awake",
            ItemBase = Namespace + "Item", RulesField = "displayRules", PrefabProperty = "idrPrefab", RuleType = "RoR2.ItemDisplayRule",
            Parented = "ParentedPrefab";

        /// <summary>One display: the TinkersSatchel class, the bone, the position and angles in the bone's space and a uniform scale.
        /// Plain numbers, so building the table touches nothing of Unity's.</summary>
        public struct Rule
        {
            public readonly string Class, Child;
            public readonly float X, Y, Z, Pitch, Yaw, Roll, Scale;

            public Rule(string cls, string child, float x, float y, float z, float pitch, float yaw, float roll, float scale)
            {
                Class = cls; Child = child; X = x; Y = y; Z = z; Pitch = pitch; Yaw = yaw; Roll = roll; Scale = scale;
            }
        }

        /// <summary>One entry per survivor: its body prefab name (R2API's key), the name the log uses, and its rules.</summary>
        internal static (string Body, string Name, Rule[] Rules)[] Bodies = { (SeekerDisplays.Body, "Seeker", SeekerDisplays.Rules) };

        /// <summary>Seam: the item's display prefab, or null when it has none. Null = the Unity default.</summary>
        internal static Func<Type, object, object> PrefabOf;

        static Assembly mod;
        static Type ruleType;
        static FieldInfo kindField, prefabField, childField, posField, anglesField, scaleField;
        static object parented;
        static MethodInfo add, tryGet;
        static bool stopped;
        public static int Added, Off, Kept, Missing;

        public static void Apply(Harmony h, Assembly mod, Assembly game)
        {
            var awake = mod?.GetType(PluginType)?.GetMethod(Hook, Declared);
            if (awake == null)
            {
                Preloader.Log.LogWarning("Item displays on newer survivors: TinkersSatchel's plugin start isn't there (TinkersSatchel changed?), not applied");
                return;
            }
            var why = Resolve(mod, game);
            if (why != null)
            {
                Preloader.Log.LogWarning($"Item displays on newer survivors: {why}, not applied");
                return;
            }
            ItemDisplays.mod = mod;
            stopped = false;
            h.Patch(awake, postfix: new HarmonyMethod(typeof(ItemDisplays).GetMethod(nameof(Postfix), BindingFlags.NonPublic | BindingFlags.Static)));
        }

        /// <summary>Finds the rule dictionary's Add and TryGetRules and the game's rule fields. Null when all are there.</summary>
        internal static string Resolve(Assembly mod, Assembly game)
        {
            var dictType = RulesFieldOf(mod?.GetType(ItemBase))?.FieldType;
            ruleType = game?.GetType(RuleType);
            if (dictType == null) return "TinkersSatchel's item display rules aren't the expected shape (TinkersSatchel changed?)";
            if (ruleType == null || !ruleType.IsValueType) return "the game's item display rule isn't the expected shape (the game changed?)";
            var array = ruleType.MakeArrayType();
            add = dictType.GetMethod("Add", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(string), array }, null);
            tryGet = dictType.GetMethod("TryGetRules", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(string), array.MakeByRefType() }, null);
            if (add == null || tryGet == null || tryGet.ReturnType != typeof(bool))
                return "R2API's item display rule dictionary isn't the expected shape (R2API changed?)";
            FieldInfo F(string name) => ruleType.GetField(name, BindingFlags.Public | BindingFlags.Instance);
            kindField = F("ruleType"); prefabField = F("followerPrefab"); childField = F("childName");
            posField = F("localPos"); anglesField = F("localAngles"); scaleField = F("localScale");
            if (kindField == null || !kindField.FieldType.IsEnum || prefabField == null || childField?.FieldType != typeof(string)
                || posField?.FieldType != typeof(Vector3) || anglesField?.FieldType != typeof(Vector3) || scaleField?.FieldType != typeof(Vector3))
                return "the game's item display rule isn't the expected shape (the game changed?)";
            try { parented = Enum.Parse(kindField.FieldType, Parented); }
            catch (ArgumentException) { return "the game's item display rule has no parented prefab type (the game changed?)"; }
            return null;
        }

        /// <summary>displayRules, declared on the item's class or one of its base classes.</summary>
        internal static FieldInfo RulesFieldOf(Type type)
        {
            for (var t = type; t != null; t = t.BaseType)
            {
                var f = t.GetField(RulesField, Declared);
                if (f != null) return f;
            }
            return null;
        }

        static void Postfix()
        {
            if (stopped) return;
            try { Fill(); }
            catch (Exception e) { Stop(e); }
        }

        internal static void Fill()
        {
            foreach (var (body, name, rules) in Bodies)
            {
                int added = 0, off = 0, kept = 0, missing = 0;
                foreach (var r in rules)
                {
                    var type = mod.GetType(Namespace + r.Class);
                    var instance = type == null ? null : BrokenDroneEffects.StaticInstance(type);
                    if (type != null && instance == null) { off++; continue; }
                    var dict = instance == null ? null : RulesFieldOf(type)?.GetValue(instance);
                    var prefab = dict == null ? null : (PrefabOf ?? UnityPrefab)(type, instance);
                    if (prefab == null) { missing++; continue; }
                    var found = new object[] { body, null };
                    if ((bool)tryGet.Invoke(dict, found)) { kept++; continue; }
                    var one = Array.CreateInstance(ruleType, 1);
                    one.SetValue(Make(r, prefab), 0);
                    add.Invoke(dict, new object[] { body, one });
                    added++;
                }
                Added += added; Off += off; Kept += kept; Missing += missing;
                var line = $"Item displays on newer survivors: {name} gets {added} of TinkersSatchel's item displays";
                if (off > 0) line += $", {off} skipped (turned off in TinkersSatchel's config)";
                if (kept > 0) line += $", {kept} left as TinkersSatchel has them";
                if (missing > 0) line += $", {missing} not found (TinkersSatchel changed?)";
                if (missing > 0) Preloader.Log.LogWarning(line);
                else Preloader.Log.LogInfo(line);
            }
        }

        /// <summary>A boxed rule in TinkersSatchel's shape: a parented prefab on one bone.</summary>
        internal static object Make(Rule r, object prefab)
        {
            var rule = Activator.CreateInstance(ruleType);
            kindField.SetValue(rule, parented);
            prefabField.SetValue(rule, prefab);
            childField.SetValue(rule, r.Child);
            posField.SetValue(rule, new Vector3(r.X, r.Y, r.Z));
            anglesField.SetValue(rule, new Vector3(r.Pitch, r.Yaw, r.Roll));
            scaleField.SetValue(rule, new Vector3(r.Scale, r.Scale, r.Scale));
            return rule;
        }

        static object UnityPrefab(Type type, object instance)
        {
            var prefab = type.GetProperty(PrefabProperty, Any)?.GetValue(instance, null) as GameObject;
            return prefab ? prefab : null;
        }

        static void Stop(Exception e)
        {
            stopped = true;
            Preloader.Log.LogWarning($"Item displays on newer survivors: stopped: {Preloader.Innermost(e).Message} (said once); TinkersSatchel's own displays are as before");
        }

        /// <summary>For the checks: forget what an earlier run of Apply found.</summary>
        internal static void Reset()
        {
            stopped = false;
            Added = Off = Kept = Missing = 0;
        }
    }
}
