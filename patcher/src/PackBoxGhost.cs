using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Cardboard Box placing preview (#35, off by default). While a player places what the box holds, TinkersSatchel shows
    /// only a floating arrow over the landing spot. TinkersSatchel's author noted it should show a ground preview like
    /// Engineer's turret blueprints. With this on, a see-through copy of the packed object's model (and of anything packed
    /// with it, like a multishop's terminals) stands at the landing spot, in the game's Engineer blueprint material (the "ok"
    /// one when it can be placed, the "invalid" one when it can't), with the blueprint's blob light under it. The arrow stays.
    /// It is hooked on TinkersSatchel's own target update (PackBox.EquipmentSlot_UpdateTargets), because while the box is
    /// placing that update doesn't call the game's. Only the PC's own player gets a preview (the slot's authority), and it's
    /// visual only: nothing is sent and nothing about the placing changes. The object keeps its rotation, as TinkersSatchel
    /// places it; a drone or turret is put on the nearest safe ground by the game, so it can land a little off the preview.
    /// </summary>
    public static class PackBoxGhost
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public const string ItemType = "ThinkInvisible.TinkersSatchel.PackBox", Handler = "EquipmentSlot_UpdateTargets",
            TrackerType = "ThinkInvisible.TinkersSatchel.PackBoxTracker", HandlerType = "ThinkInvisible.TinkersSatchel.PackBoxHandler",
            SlotType = "RoR2.EquipmentSlot", OkKey = "RoR2/Base/Engi/matBlueprintsOk.mat", BadKey = "RoR2/Base/Engi/matBlueprintsInvalid.mat",
            BlueprintKey = "RoR2/Base/Engi/EngiTurretBlueprints.prefab", LightChild = "BlobLightProjector", GhostName = "TinkersSatchelUnofficialPatch box preview";

        static object item;
        static FieldInfo authority, indicatorField, targetTransform, placeOk, packedObject, groundTarget, aux;
        static PropertyInfo indicatorActive, visualizer, slotBody, modelTransform, corePosition, footPosition;
        static Type trackerType, handlerType, locatorType, bodyType;
        static Material okMaterial, badMaterial;
        static GameObject blobLight;
        static bool stopped;
        sealed class Holder { public Preview Shown; }
        static readonly ConditionalWeakTable<object, Holder> previews = new ConditionalWeakTable<object, Holder>();

        /// <summary>A component of a body (left null in game, so Unity's GetComponent is used; set by the offline checks).</summary>
        internal static Func<object, Type, object> ComponentOf;
        /// <summary>Shows the preview for a slot: (slot, packed object, landing spot, can be placed). Left null in game, so Unity is used.</summary>
        internal static Action<object, object, object, bool> Show;
        /// <summary>Takes a slot's preview away. Left null in game, so Unity is used.</summary>
        internal static Action<object> Hide;

        public static void Apply(Harmony h, Assembly mod, Assembly game) =>
            FirstRunStart.Then(game, "Cardboard Box preview", () => Patch(h, mod, game));

        internal static void Patch(Harmony h, Assembly mod, Assembly game)
        {
            var handler = Resolve(mod, game);
            if (handler == null)
            {
                Preloader.Log.LogWarning("Cardboard Box preview: Cardboard Box's placing or the game's equipment targets aren't the expected shape (TinkersSatchel or the game changed?), not applied");
                return;
            }
            string why = LoadAssets();
            if (why != null)
            {
                Preloader.Log.LogWarning($"Cardboard Box preview: {why} (the game changed?), not applied");
                return;
            }
            Install(h, handler);
            Preloader.Log.LogInfo("Cardboard Box preview: while placing, what the box holds shows as an Engineer blueprint where it will land");
        }

        /// <summary>TinkersSatchel's target update (null when it or the members the preview reads aren't the expected shape).</summary>
        internal static MethodInfo Resolve(Assembly mod, Assembly game)
        {
            var type = mod?.GetType(ItemType);
            item = type == null ? null : BrokenDroneEffects.StaticInstance(type);
            var handler = type?.GetMethod(Handler, Any | BindingFlags.DeclaredOnly);
            trackerType = mod?.GetType(TrackerType);
            handlerType = mod?.GetType(HandlerType);
            placeOk = type?.GetField("placeIndicatorPrefab", Any);
            packedObject = trackerType?.GetField("packedObject", Any);
            groundTarget = trackerType?.GetField("groundTarget", Any);
            aux = handlerType?.GetField("auxiliaryPackedObjects", Any);
            var slot = game?.GetType(SlotType);
            bodyType = game?.GetType("RoR2.CharacterBody");
            locatorType = game?.GetType("RoR2.ModelLocator");
            authority = slot?.GetField("hasEffectiveAuthority", Any);
            indicatorField = slot?.GetField("targetIndicator", Any);
            slotBody = slot?.GetProperty("characterBody", Any);
            targetTransform = indicatorField?.FieldType.GetField("targetTransform", Any);
            indicatorActive = indicatorField?.FieldType.GetProperty("active", Any);
            visualizer = indicatorField?.FieldType.GetProperty("visualizerPrefab", Any);
            modelTransform = locatorType?.GetProperty("modelTransform", Any);
            corePosition = bodyType?.GetProperty("corePosition", Any);
            footPosition = bodyType?.GetProperty("footPosition", Any);
            var ps = handler?.GetParameters();
            return item == null || ps?.Length != 4 || ps[1].ParameterType != slot || placeOk == null || packedObject == null || groundTarget == null || aux == null
                || authority?.FieldType != typeof(bool) || indicatorField == null || slotBody?.PropertyType != bodyType || targetTransform == null
                || indicatorActive?.PropertyType != typeof(bool) || visualizer == null || modelTransform == null || corePosition == null || footPosition == null
                ? null : handler;
        }

        internal static void Install(Harmony h, MethodInfo handler)
        {
            stopped = false;
            h.Patch(handler, postfix: new HarmonyMethod(typeof(PackBoxGhost).GetMethod(nameof(UpdatePostfix), BindingFlags.NonPublic | BindingFlags.Static)));
        }

        /// <summary>After TinkersSatchel's target update for a slot: on the slot's own PC, a preview while it's placing.</summary>
        static void UpdatePostfix(object __1)
        {
            if (stopped || __1 == null) return;
            try
            {
                if (!(bool)authority.GetValue(__1)) return;
                var body = Live(slotBody.GetValue(__1, null));
                var tracker = body == null ? null : Live((ComponentOf ?? UnityComponent)(body, trackerType));
                var packed = tracker == null ? null : Live(packedObject.GetValue(tracker));
                var spot = tracker == null ? null : Live(groundTarget.GetValue(tracker));
                var indicator = indicatorField.GetValue(__1);
                if (packed == null || spot == null || indicator == null || !(bool)indicatorActive.GetValue(indicator, null)
                    || !ReferenceEquals(targetTransform.GetValue(indicator), spot))
                {
                    (Hide ?? UnityHide)(__1);
                    return;
                }
                (Show ?? UnityShow)(__1, packed, spot, ReferenceEquals(visualizer.GetValue(indicator, null), placeOk.GetValue(item)));
            }
            catch (Exception e)
            {
                stopped = true;
                Preloader.Log.LogWarning($"Cardboard Box preview: stopped: {Preloader.Innermost(e).Message} (said once)");
            }
        }

        static object Live(object o) => o is Object u ? (u ? o : null) : o;

        // ---------- Unity (in game only) ----------

        static string LoadAssets()
        {
            okMaterial = AddressableAsset.Load<Material>(OkKey);
            badMaterial = AddressableAsset.Load<Material>(BadKey);
            if (ReferenceEquals(okMaterial, null) || ReferenceEquals(badMaterial, null)) return "the game's Engineer blueprint materials didn't load";
            var blueprint = AddressableAsset.Load<GameObject>(BlueprintKey);
            blobLight = ReferenceEquals(blueprint, null) ? null : BlobLight(blueprint);
            return null;
        }

        static GameObject BlobLight(GameObject blueprint)
        {
            var t = blueprint.transform.Find(LightChild);
            return t ? t.gameObject : null;
        }

        static object UnityComponent(object o, Type t)
        {
            var c = (o as Component)?.GetComponent(t);
            return c ? c : null;
        }

        static void UnityShow(object slot, object packedObj, object spotObj, bool ok)
        {
            var packed = (GameObject)packedObj;
            var spot = (Transform)spotObj;
            var holder = previews.GetOrCreateValue(slot);
            var p = holder.Shown;
            if (!p || !ReferenceEquals(p.For, packed))
            {
                if (p) Object.Destroy(p.gameObject);
                p = holder.Shown = Build(packed);
                if (!p) return;
            }
            p.Seen = Time.frameCount;
            p.transform.SetPositionAndRotation(spot.position + Offset(packed), packed.transform.rotation);
            p.Paint(ok ? okMaterial : badMaterial);
        }

        static void UnityHide(object slot)
        {
            if (!previews.TryGetValue(slot, out var holder) || !holder.Shown) return;
            Object.Destroy(holder.Shown.gameObject);
            holder.Shown = null;
        }

        /// <summary>A drone or turret is put with its core above the ground by its core-to-foot height; anything else at the spot.</summary>
        static Vector3 Offset(GameObject packed)
        {
            var body = packed.GetComponent(bodyType);
            return body ? (Vector3)corePosition.GetValue(body, null) - (Vector3)footPosition.GetValue(body, null) : Vector3.zero;
        }

        /// <summary>The preview: each shown mesh of the packed object (its model too, when the model sits apart from it) and
        /// of what was packed with it, placed as it is relative to the packed object, plus the blueprint's blob light.</summary>
        static Preview Build(GameObject packed)
        {
            var root = new GameObject(GhostName);
            var p = root.AddComponent<Preview>();
            p.For = packed;
            var parts = new List<Renderer>();
            var origin = packed.transform;
            var sources = new List<Transform> { origin };
            var model = ModelOf(origin);
            if (model && !model.IsChildOf(origin)) sources.Add(model);
            var handler = packed.GetComponent(handlerType);
            if (handler && aux.GetValue(handler) is IDictionary others)
                foreach (DictionaryEntry e in others)
                    if (e.Key is GameObject o && o) sources.Add(o.transform);
            foreach (var top in sources) AddParts(p, root.transform, origin, top, ModelOf(top), parts);
            if (parts.Count == 0)
            {
                Object.Destroy(root);
                return null;
            }
            p.Parts = parts.ToArray();
            if (blobLight) Object.Instantiate(blobLight, root.transform, false);
            return p;
        }

        /// <summary>The model of the first ModelLocator under an object (inactive ones too): the one packing turned off.</summary>
        static Transform ModelOf(Transform top)
        {
            var locator = top.GetComponentInChildren(locatorType, true);
            return locator ? modelTransform.GetValue(locator, null) as Transform : null;
        }

        static void AddParts(Preview p, Transform root, Transform origin, Transform top, Transform model, List<Renderer> parts)
        {
            var back = Quaternion.Inverse(origin.rotation);
            foreach (var r in top.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled || !Shown(r.transform, top, model)) continue;
                Mesh mesh = null;
                if (r is SkinnedMeshRenderer skinned) mesh = p.Bake(skinned);
                else if (r is MeshRenderer) mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
                if (!mesh) continue;
                var part = new GameObject("part");
                part.transform.SetParent(root, false);
                part.transform.localPosition = back * (r.transform.position - origin.position);
                part.transform.localRotation = back * r.transform.rotation;
                part.transform.localScale = r.transform.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                var shown = part.AddComponent<MeshRenderer>();
                shown.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                shown.receiveShadows = false;
                shown.sharedMaterials = new Material[Math.Max(1, mesh.subMeshCount)];
                parts.Add(shown);
            }
        }

        /// <summary>Whether a part was shown before packing: it and its parents up to the top are on, apart from the two
        /// packing turned off (the top itself and its model).</summary>
        static bool Shown(Transform t, Transform top, Transform model)
        {
            for (; t && t != top; t = t.parent)
                if (!t.gameObject.activeSelf && t != model) return false;
            return true;
        }

        /// <summary>The preview object. It goes away by itself when nothing has shown it for a few frames (the player died or
        /// left while placing), and takes the meshes it baked with it.</summary>
        public sealed class Preview : MonoBehaviour
        {
            internal object For;
            internal Renderer[] Parts;
            internal int Seen;
            Material painted;
            readonly List<Mesh> baked = new List<Mesh>();

            internal Mesh Bake(SkinnedMeshRenderer skinned)
            {
                var mesh = new Mesh();
                try { skinned.BakeMesh(mesh); }
                catch (Exception) { }
                if (mesh.vertexCount > 0)
                {
                    baked.Add(mesh);
                    return mesh;
                }
                Destroy(mesh);
                return skinned.sharedMesh;
            }

            internal void Paint(Material m)
            {
                if (painted == m) return;
                painted = m;
                foreach (var r in Parts)
                {
                    if (!r) continue;
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = m;
                    r.sharedMaterials = mats;
                }
            }

            void LateUpdate()
            {
                if (Time.frameCount - Seen > 3) Destroy(gameObject);
            }

            void OnDestroy()
            {
                foreach (var m in baked) if (m) Destroy(m);
                baked.Clear();
            }
        }
    }
}
