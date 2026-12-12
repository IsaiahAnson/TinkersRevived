// Stand-ins for mode "displays" (#31): R2API's rule dictionary, the game's item display rule, TinkersSatchel's plugin start
// and item bases, and a few items. The game's followerPrefab is a GameObject, which the harness can't make, so here it is
// an object; the real checks pin the GameObject types.
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace R2API
{
    /// <summary>R2API's ItemDisplayRuleDict: rules by body prefab name. TryGetRules hands out the default rules for a body it
    /// doesn't have and returns false.</summary>
    public class ItemDisplayRuleDict
    {
        public readonly Dictionary<string, RoR2.ItemDisplayRule[]> Rules = new Dictionary<string, RoR2.ItemDisplayRule[]>();
        public RoR2.ItemDisplayRule[] DefaultRules = new RoR2.ItemDisplayRule[0];
        public bool Throw;

        public void Add(string bodyPrefabName, params RoR2.ItemDisplayRule[] itemDisplayRules)
        {
            if (Throw) throw new System.InvalidOperationException("rule dictionary broke");
            Rules.Add(bodyPrefabName, itemDisplayRules);
        }

        public bool TryGetRules(string bodyPrefabName, out RoR2.ItemDisplayRule[] itemDisplayRules)
        {
            if (Rules.TryGetValue(bodyPrefabName, out itemDisplayRules)) return true;
            itemDisplayRules = DefaultRules;
            return false;
        }
    }
}

namespace RoR2
{
    public enum ItemDisplayRuleType { ParentedPrefab, LimbMask }

    public enum LimbFlags { None }

    public struct ItemDisplayRule
    {
        public ItemDisplayRuleType ruleType;
        public object followerPrefab;
        public object followerPrefabAddress;
        public string childName;
        public Vector3 localPos, localAngles, localScale;
        public LimbFlags limbMask;
    }
}

namespace ThinkInvisible.TinkersSatchel
{
    /// <summary>The plugin's start: TinkersSatchel sets up every item in Awake.</summary>
    public partial class TinkersSatchelPlugin
    {
        public static int Awoke;
        public static System.Action SetUp;
        /// <summary>The modules the second setup loop gets: every module but the three early ones.</summary>
        public static System.Func<IEnumerable<Module>> Rest;

        // Same order as TinkersSatchel 6.0.1: set up the three early modules (no items among them), then the rest.
        [MethodImpl(MethodImplOptions.NoInlining)]
        void Awake()
        {
            Awoke++;
            var early = new Module[] { new EarlyModule(), new EarlyModule(), new EarlyModule() };
            Module.SetupAll_PluginAwake(early);
            SetUp?.Invoke();
            Module.SetupAll_PluginAwake((Rest?.Invoke() ?? new Module[0]).Except(early));
        }

        public void Load() => Awake();
    }

    /// <summary>One of the three modules TinkersSatchel sets up first: no display rules.</summary>
    public class EarlyModule : Module { }

    /// <summary>TinkersSatchel's item base: the rule dictionary each item hands to R2API.</summary>
    public abstract class Item : Module
    {
        protected R2API.ItemDisplayRuleDict displayRules = new R2API.ItemDisplayRuleDict();
        public R2API.ItemDisplayRuleDict Rules => displayRules;
    }

    public abstract class DisplayItem<T> : Item where T : DisplayItem<T>
    {
        public static T instance { get; set; }
        public object idrPrefab { get; set; }
    }

    public sealed class ShownA : DisplayItem<ShownA> { }
    public sealed class ShownB : DisplayItem<ShownB> { }
    /// <summary>Turned off in TinkersSatchel's config: no instance.</summary>
    public sealed class OffC : DisplayItem<OffC> { }
    /// <summary>Already has Seeker rules of its own.</summary>
    public sealed class HadD : DisplayItem<HadD> { }
    /// <summary>Has no display prefab.</summary>
    public sealed class NoPrefabE : DisplayItem<NoPrefabE> { }

    /// <summary>TinkersSatchel's equipment base keeps its own rule dictionary.</summary>
    public abstract class Equipment : Module
    {
        protected R2API.ItemDisplayRuleDict displayRules = new R2API.ItemDisplayRuleDict();
        public R2API.ItemDisplayRuleDict Rules => displayRules;
    }

    public sealed class GearF : Equipment
    {
        public static GearF instance { get; set; }
        public object idrPrefab { get; set; }
    }
}
