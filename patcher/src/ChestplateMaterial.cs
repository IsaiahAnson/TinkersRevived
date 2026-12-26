using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Chestplate's shine (#34). TinkersSatchel puts the game's small-chest material (matChest1) on Chestplate's plate, and
    /// that material forces specular highlights (its FORCE_SPEC keyword), so spots of the plate shine where the chest
    /// texture lands on its UVs. At the first run start the plate gets a copy of that material with the forced specular
    /// turned off. Chestplate has no item displays, so only its pickup model and logbook model change. Visuals only. Every PC.
    /// </summary>
    public static class ChestplateMaterial
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        public const string ItemType = "ThinkInvisible.TinkersSatchel.GoldenGear", ModelProperty = "modelResource", Part = "GoldenGear2",
            Source = "matChest1", Keyword = "FORCE_SPEC";

        public static void Apply(Harmony h, Assembly mod, Assembly game) =>
            FirstRunStart.Then(game, "Chestplate material", () => Patch(mod));

        internal static void Patch(Assembly mod)
        {
            var type = mod?.GetType(ItemType);
            var instance = type == null ? null : BrokenDroneEffects.StaticInstance(type);
            var model = instance == null ? null : Property(type)?.GetValue(instance, null) as GameObject;
            if (ReferenceEquals(model, null))
            {
                Preloader.Log.LogWarning("Chestplate material: Chestplate's model isn't there or isn't the expected shape (TinkersSatchel changed?), not applied");
                return;
            }
            var why = Matte(model);
            if (why == null) Preloader.Log.LogInfo("Chestplate material: Chestplate's plate uses a copy of the game's chest material with its forced shine off");
            else Preloader.Log.LogWarning($"Chestplate material: {why}, left as it was");
        }

        /// <summary>modelResource, a property on one of the item's base types.</summary>
        internal static PropertyInfo Property(System.Type type)
        {
            for (var t = type; t != null; t = t.BaseType)
            {
                var p = t.GetProperty(ModelProperty, Any | BindingFlags.DeclaredOnly);
                if (p != null) return p;
            }
            return null;
        }

        /// <summary>Gives the plate a copy of its chest material with the forced specular off. Null when done, else why not.</summary>
        static string Matte(GameObject model)
        {
            var part = model.transform.Find(Part);
            var renderer = part == null ? null : part.GetComponent<MeshRenderer>();
            if (renderer == null) return "Chestplate's plate isn't the expected shape (TinkersSatchel changed?)";
            var material = renderer.sharedMaterial;
            if (material == null || !material.name.StartsWith(Source)) return "Chestplate's plate doesn't use the game's chest material";
            var copy = new Material(material) { name = Source + " (no forced shine)" };
            copy.DisableKeyword(Keyword);
            copy.SetFloat("_ForceSpecOn", 0f);
            copy.SetFloat("_SpecularStrength", 0f);
            renderer.sharedMaterial = copy;
            return null;
        }
    }
}
