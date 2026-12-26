using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Cardboard Box's closed-box icon (#34). While the box holds something, the equipment slot shows TinkersSatchel's
    /// closed-box sprite, which has no background, so it doesn't look like an equipment icon. At the first run start the
    /// sprite is drawn over the game's own equipment background, at the open-box icon's size, and kept in Shown, which this
    /// patch's Cardboard Box replacement (RemovedHooks) shows in the slot instead. TinkersSatchel's own field is left as it
    /// is, so the boxed ally's card, which reads it too, keeps its picture. The game's textures can't be read directly, so
    /// each is copied through the graphics card first. Visuals only. Every PC.
    /// </summary>
    public static class PackBoxClosedIcon
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        public const string ItemType = "ThinkInvisible.TinkersSatchel.PackBox", Field = "secondaryIconResource", OpenProperty = "iconResource",
            Background = "RoR2/Base/Common/texEquipmentBGIcon.png", Name = "packBoxIconClosed (equipment background)";

        /// <summary>The closed box over the equipment background, once drawn; null until then or when it couldn't be.</summary>
        internal static Texture Shown;

        public static void Apply(Harmony h, Assembly mod, Assembly game) =>
            FirstRunStart.Then(game, "Cardboard Box icon", () => Patch(mod));

        internal static void Patch(Assembly mod)
        {
            var type = mod?.GetType(ItemType);
            var instance = type == null ? null : BrokenDroneEffects.StaticInstance(type);
            var field = type?.GetField(Field, Any);
            var closed = instance == null || field == null ? null : field.GetValue(instance) as Sprite;
            if (ReferenceEquals(closed, null))
            {
                Preloader.Log.LogWarning("Cardboard Box icon: TinkersSatchel's closed-box icon isn't there or isn't the expected shape (TinkersSatchel changed?), not applied");
                return;
            }
            var background = AddressableAsset.Load<Texture2D>(Background);
            if (ReferenceEquals(background, null))
            {
                Preloader.Log.LogWarning("Cardboard Box icon: the game's equipment background didn't load (the game changed?), not applied");
                return;
            }
            try
            {
                var open = OpenIcon(type, instance);
                Shown = Compose(closed, background, open);
                Preloader.Log.LogInfo("Cardboard Box icon: the closed-box icon in the equipment slot is drawn over the game's equipment background");
            }
            catch (Exception e)
            {
                Preloader.Log.LogWarning($"Cardboard Box icon: drawing the icon failed: {Preloader.Innermost(e).Message}, left as it was");
            }
        }

        /// <summary>The open-box icon (iconResource, a property on one of the item's base types), for its size.</summary>
        static Sprite OpenIcon(Type type, object instance)
        {
            for (var t = type; t != null; t = t.BaseType)
            {
                var p = t.GetProperty(OpenProperty, Any | BindingFlags.DeclaredOnly);
                if (p != null) return p.GetValue(instance, null) as Sprite;
            }
            return null;
        }

        /// <summary>The closed box drawn over the equipment background, at the open icon's size (the closed box's own size
        /// when there's no open icon).</summary>
        static Texture2D Compose(Sprite closed, Texture2D background, Sprite open)
        {
            var sizeFrom = open != null ? open.texture : closed.texture;
            int w = sizeFrom.width, h = sizeFrom.height;
            var bg = Copy(background, new Rect(0, 0, background.width, background.height), w, h);
            var box = Copy(closed.texture, closed.textureRect, w, h);
            var under = bg.GetPixels32();
            var over = box.GetPixels32();
            for (int i = 0; i < under.Length; i++) under[i] = Over(over[i], under[i]);
            var result = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = Name, wrapMode = TextureWrapMode.Clamp };
            result.SetPixels32(under);
            result.Apply(false, true);
            Object.Destroy(bg);
            Object.Destroy(box);
            Object.DontDestroyOnLoad(result);
            return result;
        }

        /// <summary>A readable copy of part of a texture at the given size, made on the graphics card (Graphics.Blit into a
        /// render texture, then ReadPixels), because the game's textures aren't readable.</summary>
        static Texture2D Copy(Texture source, Rect part, int w, int h)
        {
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            try
            {
                var scale = new Vector2(part.width / source.width, part.height / source.height);
                var offset = new Vector2(part.x / source.width, part.y / source.height);
                Graphics.Blit(source, rt, scale, offset);
                RenderTexture.active = rt;
                var copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                copy.Apply();
                return copy;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        /// <summary>Alpha "over": the top pixel over the bottom one (straight alpha).</summary>
        internal static Color32 Over(Color32 top, Color32 bottom)
        {
            float ta = top.a / 255f, ba = bottom.a / 255f;
            float a = ta + ba * (1f - ta);
            if (a <= 0f) return new Color32(0, 0, 0, 0);
            byte Mix(byte t, byte b) => (byte)Mathf.Clamp(Mathf.Round((t * ta + b * ba * (1f - ta)) / a), 0f, 255f);
            return new Color32(Mix(top.r, bottom.r), Mix(top.g, bottom.g), Mix(top.b, bottom.b), (byte)Mathf.Round(a * 255f));
        }
    }
}
