using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Broken drones' smoke and sparks. The game's broken drones carry a child named "BrokenDroneVFX": a damage point with
    /// smoke and sparks, plus sparks spread over the model ("Small Sparks, Mesh"). TinkersSatchel's broken Bulwark Drone is
    /// its own prefab and has none (its README lists this as a TODO). The prefab is an asset straight from TinkersSatchel's
    /// bundle, and Unity won't parent a new object under an asset ("Cannot instantiate objects with a parent which is
    /// persistent"), so at the first run start the prefab gets a small component instead, and each broken Bulwark Drone
    /// that spawns copies the game's broken Gunner Drone's BrokenDroneVFX onto its own model and moves the mesh sparks onto
    /// that model's mesh. Visuals only. Each PC spawns its own copy of the drone, so every PC needs it.
    /// </summary>
    public static class BrokenDroneEffects
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public const string DroneType = "ThinkInvisible.TinkersSatchel.BulwarkDrone", PrefabProperty = "bulwarkDroneInteractablePrefab",
            ModelPath = "Model Base/BulwarkDrone", Source = "RoR2/Base/Drones/Drone1Broken.prefab", Vfx = "BrokenDroneVFX",
            MeshSparks = "Small Sparks, Mesh";

        public static void Apply(Harmony h, Assembly mod, Assembly game) =>
            FirstRunStart.Then(game, "Broken drone effects", () => Patch(mod));

        internal static void Patch(Assembly mod)
        {
            var type = mod.GetType(DroneType);
            var instance = StaticInstance(type);
            var prefab = instance == null ? null : type.GetProperty(PrefabProperty, Any)?.GetValue(instance, null) as GameObject;
            if (ReferenceEquals(prefab, null))
            {
                Preloader.Log.LogWarning("Broken drone effects: TinkersSatchel's broken Bulwark Drone isn't there or isn't the expected shape (TinkersSatchel changed, or the drone is off?), not applied");
                return;
            }
            Build(prefab);
        }

        static void Build(GameObject prefab)
        {
            if (Find(prefab.transform, Vfx) != null || prefab.GetComponent<AddEffects>() != null)
            {
                Preloader.Log.LogInfo("Broken drone effects: the broken Bulwark Drone already has broken-drone effects, left as it was");
                return;
            }
            var model = prefab.transform.Find(ModelPath);
            var source = LoadAddress(Source);
            var vfx = source != null ? Find(source.transform, Vfx) : null;
            if (model == null || vfx == null)
            {
                Preloader.Log.LogWarning($"Broken drone effects: {(model == null ? "the broken Bulwark Drone's model" : "the game's broken Gunner Drone effects")} isn't the expected shape (TinkersSatchel or the game changed?), not applied");
                return;
            }
            AddEffects.Effects = vfx.gameObject;
            prefab.AddComponent<AddEffects>();
            Preloader.Log.LogInfo("Broken drone effects: each broken Bulwark Drone gets a copy of the game's broken-drone smoke and sparks as it spawns");
        }

        /// <summary>On each broken Bulwark Drone that spawns (a scene copy, where parenting is allowed): copies the game's
        /// broken-drone effects onto its model. Skips the prefab asset itself.</summary>
        public sealed class AddEffects : MonoBehaviour
        {
            internal static GameObject Effects;
            static bool warned;

            void Awake()
            {
                try
                {
                    if (!gameObject.scene.IsValid() || Effects == null) return;
                    var model = transform.Find(ModelPath);
                    if (model == null || Find(transform, Vfx) != null) return;
                    var copy = Instantiate(Effects, model, false);
                    copy.name = Vfx;
                    var sparks = Find(copy.transform, MeshSparks);
                    var renderer = model.GetComponent<MeshRenderer>();
                    if (sparks == null || renderer == null) WarnOnce("the mesh sparks or the drone's mesh weren't found, so the mesh sparks stay at the game drone's spots");
                    else SparksOnMesh(sparks, renderer);
                }
                catch (Exception e) { WarnOnce($"a broken Bulwark Drone didn't get its effects: {Preloader.Innermost(e).Message}"); }
            }

            internal static void WarnOnce(string what)
            {
                if (warned) return;
                warned = true;
                Preloader.Log.LogWarning("Broken drone effects: " + what + " (said once)");
            }
        }

        /// <summary>Points the mesh sparks' emitter shape at the Bulwark Drone's own mesh, as the game does for its drone.</summary>
        static void SparksOnMesh(Transform sparks, MeshRenderer renderer)
        {
            try
            {
                var psType = Type.GetType("UnityEngine.ParticleSystem, UnityEngine.ParticleSystemModule");
                var ps = psType == null ? null : sparks.GetComponent(psType);
                if (ps == null) { AddEffects.WarnOnce("the mesh sparks have no particle system, so they stay at the game drone's spots"); return; }
                object shape = psType.GetProperty("shape").GetValue(ps, null);
                var st = shape.GetType();
                void Set(string name, object value) => st.GetProperty(name).SetValue(shape, value, null);
                Set("shapeType", Enum.Parse(st.GetProperty("shapeType").PropertyType, "MeshRenderer"));
                Set("meshShapeType", Enum.Parse(st.GetProperty("meshShapeType").PropertyType, "Edge"));
                Set("meshRenderer", renderer);
            }
            catch (Exception e)
            {
                AddEffects.WarnOnce($"the mesh sparks couldn't be moved onto the Bulwark Drone's mesh: {Preloader.Innermost(e).Message}");
            }
        }

        static Transform Find(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var found = Find(t.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>TILER2's Module&lt;T&gt;.instance: a static property on a generic base type.</summary>
        internal static object StaticInstance(Type type)
        {
            for (var t = type; t != null; t = t.BaseType)
            {
                var p = t.GetProperty("instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly);
                if (p != null) return p.GetValue(null, null);
            }
            return null;
        }

        /// <summary>Addressables.LoadAssetAsync&lt;GameObject&gt;(key).WaitForCompletion(), by reflection (the build references only Unity's core module).</summary>
        static GameObject LoadAddress(string key)
        {
            var addressables = Type.GetType("UnityEngine.AddressableAssets.Addressables, Unity.Addressables");
            var load = addressables?.GetMethods(BindingFlags.Public | BindingFlags.Static).FirstOrDefault(m => m.Name == "LoadAssetAsync"
                && m.IsGenericMethodDefinition && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(object));
            if (load == null) return null;
            var handle = load.MakeGenericMethod(typeof(GameObject)).Invoke(null, new object[] { key });
            return handle?.GetType().GetMethod("WaitForCompletion", Type.EmptyTypes)?.Invoke(handle, null) as GameObject;
        }
    }
}
