using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// TinkersSatchel's Go-Faster Stripes item, found by reflection at the first run start: its instance, its stack count
    /// (GetCountEffective), its BuffFrac setting and its list of handled utility skills (handledSkillDefs). A skill on that
    /// list gets no generic speed buff when it's used. Used by the Go Faster section's changes (#29, #30, #42).
    /// </summary>
    internal static class GoFasterItem
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public const string ItemType = "ThinkInvisible.TinkersSatchel.GoFaster";

        internal static object Instance;
        static MethodInfo countMethod;
        static PropertyInfo buffFracProperty;
        static IList handled;

        /// <summary>The body's Go-Faster Stripes count (0 when it has none). Swappable for the harness.</summary>
        internal static Func<object, int> Count = body => body == null || countMethod == null ? 0 : (int)countMethod.Invoke(Instance, new[] { body });
        /// <summary>Go-Faster Stripes' BuffFrac setting, read each time so a config change takes effect. Swappable for the harness.</summary>
        internal static Func<float> BuffFrac = () => buffFracProperty == null ? 0f : (float)buffFracProperty.GetValue(Instance, null);

        /// <summary>Finds the item. Returns null when it's there, or what's missing.</summary>
        internal static string Find(Assembly mod)
        {
            var type = mod?.GetType(ItemType);
            if (type == null) return "TinkersSatchel's Go-Faster Stripes isn't there";
            var instance = BrokenDroneEffects.StaticInstance(type);
            var count = type.GetMethods(Any).FirstOrDefault(m => m.Name == "GetCountEffective" && m.ReturnType == typeof(int)
                && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.FullName == "RoR2.CharacterBody");
            var frac = type.GetProperty("buffFrac", Any);
            var list = instance == null ? null : type.GetField("handledSkillDefs", Any)?.GetValue(instance) as IList;   // no instance: the item is off
            if (instance == null || count == null || frac == null || frac.PropertyType != typeof(float) || list == null)
                return "Go-Faster Stripes isn't the expected shape";
            Instance = instance;
            countMethod = count;
            buffFracProperty = frac;
            handled = list;
            return null;
        }

        /// <summary>1 + BuffFrac x frac x stacks for the body; 1 when it has no stacks.</summary>
        internal static float Boost(object body, float frac)
        {
            int n = Count(body);
            return n > 0 ? 1f + BuffFrac() * frac * n : 1f;
        }

        /// <summary>Adds the game's skill defs with these names to Go-Faster's handled list. Returns how many are on the list
        /// now (added or already there); names the game doesn't have go into <paramref name="missing"/>.</summary>
        internal static int AddHandled(Assembly game, IEnumerable<string> names, List<string> missing)
        {
            var catalog = game?.GetType("RoR2.Skills.SkillCatalog");
            var find = catalog?.GetMethod("FindSkillIndex", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
            var get = catalog?.GetMethod("GetSkillDef", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(int) }, null);
            int on = 0;
            foreach (var name in names)
            {
                int index = find == null ? -1 : (int)find.Invoke(null, new object[] { name });
                var def = index < 0 || get == null ? null : get.Invoke(null, new object[] { index });
                if (def == null) { missing.Add(name); continue; }
                if (!handled.Contains(def)) handled.Add(def);
                on++;
            }
            return on;
        }

        /// <summary>For the harness: point at a stand-in list.</summary>
        internal static void UseList(IList list) => handled = list;
    }
}
