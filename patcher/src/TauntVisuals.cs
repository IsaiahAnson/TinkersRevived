using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// The Taunt debuff's look (#33). TinkersSatchel gives Taunt the game's plain white crossed-swords icon and no marker; its
    /// README lists both as to do. At the first run start the debuff's icon becomes the game's War Cry face, tinted, and each
    /// taunted enemy gets a recoloured copy of Merc's Expose ring for as long as it has the debuff. The ring is driven by the
    /// debuff the way the game drives its own effects (CharacterBody.UpdateAllTemporaryVisualEffects, run on each PC when a
    /// body's stats update), and the host already syncs the debuff to every player, so every PC shows it with no networking.
    /// Visuals only. Every PC.
    /// </summary>
    public static class TauntVisuals
    {
        const BindingFlags Inst = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        public const string ModuleType = "ThinkInvisible.TinkersSatchel.TauntDebuffModule", BuffField = "tauntDebuff", BodyType = "RoR2.CharacterBody",
            IconKey = "RoR2/Base/WarCryOnMultiKill/texWarcryBuffIcon.tif", MarkerKey = "RoR2/Base/Merc/MercExposeEffect.prefab",
            RingMaterial = "matMercExposed", Tint = "_TintColor", MarkerName = "TauntMarkerEffect";

        /// <summary>The taunt colour, orange-red #FF7326, for the icon, and a saturated non-HDR tint for the Cloud Remap
        /// ring (keeping texRampHuntress preserves the crisp curved alpha; capping _Boost prevents cream/white washout).
        /// Kept as numbers so nothing here touches Unity while DLLs load.</summary>
        public const float R = 1f, G = 0.45f, B = 0.15f;
        public const float RingR = 1f, RingG = 0.12f, RingB = 0f, RingBoost = 0.6f;

        static object buff;
        static MethodInfo hasBuff, single;
        static PropertyInfo radius;
        internal static GameObject Marker;
        static bool stopped;
        static readonly object[] args = new object[5], one = new object[1];
        sealed class Holder { public object Effect; }
        static readonly ConditionalWeakTable<object, Holder> effects = new ConditionalWeakTable<object, Holder>();

        public static void Apply(Harmony h, Assembly mod, Assembly game) =>
            FirstRunStart.Then(game, "Taunt visuals", () => Patch(h, mod, game));

        internal static void Patch(Harmony h, Assembly mod, Assembly game)
        {
            var debuff = mod?.GetType(ModuleType)?.GetField(BuffField, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
            if (debuff == null)
            {
                Preloader.Log.LogWarning("Taunt visuals: TinkersSatchel's taunt debuff isn't there or isn't the expected shape (TinkersSatchel changed?), not applied");
                return;
            }
            var iconField = debuff.GetType().GetField("iconSprite");
            var colorField = debuff.GetType().GetField("buffColor");
            string icon = iconField == null || colorField == null ? "the game's buff isn't the expected shape" : SetIcon(debuff, iconField, colorField);

            string marker = Resolve(game, debuff);
            if (marker == null)
            {
                var source = AddressableAsset.Load<GameObject>(MarkerKey);
                if (ReferenceEquals(source, null)) marker = "Merc's Expose effect didn't load";
                else
                {
                    var copy = Recolour(source);
                    if (ReferenceEquals(copy, null)) marker = "Merc's Expose ring wasn't found in its effect, so the marker would look like Expose";
                    else if (!Install(h, game, copy)) marker = "the game's temporary effects aren't the expected shape";
                }
            }
            if (icon == null && marker == null)
                Preloader.Log.LogInfo("Taunt visuals: the Taunt debuff shows the War Cry face in the taunt colour, and each taunted enemy gets a ring in that colour");
            else if (icon == null || marker == null)
                Preloader.Log.LogWarning($"Taunt visuals: {(icon == null ? "the icon changed, but the marker isn't added: " + marker : "the marker is added, but the icon is left as it was: " + icon)} (the game changed?)");
            else
                Preloader.Log.LogWarning($"Taunt visuals: {icon}, and {marker} (the game changed?), not applied");
        }

        /// <summary>The game's members the marker needs, or why it can't be added.</summary>
        internal static string Resolve(Assembly game, object debuff)
        {
            var body = game?.GetType(BodyType);
            var update = body?.GetMethod("UpdateAllTemporaryVisualEffects", Inst, null, Type.EmptyTypes, null);
            single = body?.GetMethods(Inst).FirstOrDefault(m =>
            {
                var ps = m.GetParameters();
                return m.Name == "UpdateSingleTemporaryVisualEffect" && ps.Length == 5 && ps[0].ParameterType.IsByRef
                    && ps[1].ParameterType == typeof(GameObject) && ps[2].ParameterType == typeof(float) && ps[3].ParameterType == typeof(bool) && ps[4].ParameterType == typeof(string);
            });
            hasBuff = body?.GetMethod("HasBuff", new[] { debuff.GetType() });
            radius = body?.GetProperty("radius", BindingFlags.Public | BindingFlags.Instance);
            buff = debuff;
            return update == null || single == null || hasBuff == null || radius?.PropertyType != typeof(float)
                ? "the game's temporary effects aren't the expected shape" : null;
        }

        /// <summary>Hooks the game's per-body effect update so each taunted body gets the marker; returns false when the game's
        /// members aren't there. <paramref name="marker"/> is the recoloured ring (null in the harness).</summary>
        internal static bool Install(Harmony h, Assembly game, GameObject marker)
        {
            var update = game?.GetType(BodyType)?.GetMethod("UpdateAllTemporaryVisualEffects", Inst, null, Type.EmptyTypes, null);
            if (update == null || single == null) return false;
            Marker = marker;
            stopped = false;
            h.Patch(update, postfix: new HarmonyMethod(typeof(TauntVisuals).GetMethod(nameof(UpdatePostfix), BindingFlags.NonPublic | BindingFlags.Static)));
            return true;
        }

        /// <summary>After the game updates a body's own effects: shows the marker while the body has the Taunt debuff and
        /// takes it away when the debuff is gone, through the game's own UpdateSingleTemporaryVisualEffect.</summary>
        static void UpdatePostfix(object __instance)
        {
            if (stopped || __instance == null) return;
            try
            {
                one[0] = buff;
                bool active = (bool)hasBuff.Invoke(__instance, one);
                if (!effects.TryGetValue(__instance, out var holder))
                {
                    if (!active) return;
                    holder = effects.GetOrCreateValue(__instance);
                }
                args[0] = holder.Effect;
                args[1] = Marker;
                args[2] = radius.GetValue(__instance, null);
                args[3] = active;
                args[4] = "";
                single.Invoke(__instance, args);
                holder.Effect = args[0];
                if (holder.Effect == null) effects.Remove(__instance);
            }
            catch (Exception e)
            {
                stopped = true;
                Preloader.Log.LogWarning($"Taunt visuals: the marker stopped: {Preloader.Innermost(e).Message} (said once)");
            }
            finally { Array.Clear(args, 0, args.Length); one[0] = null; }
        }

        /// <summary>The War Cry face, tinted, on TinkersSatchel's Taunt debuff. Null when done, else why not.</summary>
        static string SetIcon(object debuff, FieldInfo iconField, FieldInfo colorField)
        {
            var sprite = AddressableAsset.Load<Sprite>(IconKey);
            if (ReferenceEquals(sprite, null)) return "the War Cry icon didn't load";
            iconField.SetValue(debuff, sprite);
            colorField.SetValue(debuff, new Color(R, G, B, 1f));
            return null;
        }

        /// <summary>A copy of Merc's Expose effect with its ring tinted the taunt colour (the dark backdrop stays). The copy
        /// sits under an inactive holder kept across scenes, so it never runs itself; the game instantiates it as it does
        /// its own effects. Null when the ring's material isn't there.</summary>
        static GameObject Recolour(GameObject source)
        {
            var holder = new GameObject("TinkersSatchelUnofficialPatch effects");
            holder.SetActive(false);
            Object.DontDestroyOnLoad(holder);
            var copy = Object.Instantiate(source, holder.transform);
            copy.name = MarkerName;
            int tinted = 0;
            foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || mats[i].name != RingMaterial) continue;
                    var m = new Material(mats[i]) { name = "matTauntMarker" };
                    m.SetColor(Tint, new Color(RingR, RingG, RingB, 1f));
                    // Keep MercExposeEffect's _RemapTex so its curved ring alpha stays intact (null or opaque ramps draw a square).
                    // Lower Cloud Remap HDR boost so the orange-red tint doesn't wash out to cream/white.
                    if (m.HasProperty("_Boost")) m.SetFloat("_Boost", RingBoost);
                    mats[i] = m;
                    changed = true;
                    tinted++;
                }
                if (changed) r.sharedMaterials = mats;
            }
            if (tinted > 0) return copy;
            Object.Destroy(holder);
            return null;
        }
    }
}
