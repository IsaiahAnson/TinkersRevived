using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace TinkersRevived
{
    // Art comes from the asset bundle TinkersSatchel already has loaded; this plugin ships none of its files.
    // When the bundle or a path is missing, the game's mystery icon stands in and the log says which path.
    internal static class Art
    {
        static AssetBundle bundle;
        static Sprite placeholder;
        static GameObject placeholderModel;
        static readonly HashSet<string> reported = new HashSet<string>();

        // Reads TinkersSatchelPlugin.resources; its Awake runs first because of the hard dependency.
        public static bool Init()
        {
            var type = Type.GetType("ThinkInvisible.TinkersSatchel.TinkersSatchelPlugin, TinkersSatchel");
            var field = type?.GetField("resources", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            bundle = field?.GetValue(null) as AssetBundle;
            if (bundle != null) TinkersRevivedPlugin.Log.LogInfo("Art: TinkersSatchel bundle found");
            else TinkersRevivedPlugin.Log.LogWarning("Art: TinkersSatchel bundle not found; placeholders used");
            return bundle != null;
        }

        // Never null.
        public static Sprite Sprite(string bundlePath)
        {
            var sprite = bundle != null ? bundle.LoadAsset<Sprite>(bundlePath) : null;
            if (sprite != null) return sprite;
            if (reported.Add(bundlePath)) TinkersRevivedPlugin.Log.LogWarning($"Art: missing {bundlePath}; placeholder used");
            return Placeholder();
        }

        // Never null unless the game's own mystery model fails to load too (then the item has no pickup model).
        public static GameObject Prefab(string bundlePath)
        {
            var prefab = bundle != null ? bundle.LoadAsset<GameObject>(bundlePath) : null;
            if (prefab != null) return prefab;
            if (reported.Add(bundlePath)) TinkersRevivedPlugin.Log.LogWarning($"Art: missing {bundlePath}; placeholder used");
            if (placeholderModel != null) return placeholderModel;
            try { placeholderModel = Addressables.LoadAssetAsync<GameObject>(AssetPaths.PlaceholderModel).WaitForCompletion(); }
            catch (Exception e) { TinkersRevivedPlugin.Log.LogWarning($"Art: placeholder model failed to load ({e.Message})"); }
            return placeholderModel;
        }

        static Sprite Placeholder()
        {
            if (placeholder != null) return placeholder;
            Texture2D texture = null;
            try { texture = Addressables.LoadAssetAsync<Texture2D>(AssetPaths.PlaceholderIcon).WaitForCompletion(); }
            catch (Exception e) { TinkersRevivedPlugin.Log.LogWarning($"Art: placeholder icon failed to load ({e.Message}); plain square used"); }
            if (texture == null) texture = Texture2D.whiteTexture;
            placeholder = UnityEngine.Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
            return placeholder;
        }
    }
}
