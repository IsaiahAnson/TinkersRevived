using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using R2API;
using RoR2;
using RoR2.Orbs;
using RoR2.Scripts.GameBehaviors;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Networking;

namespace TinkersRevived
{
    // Item Drone (TKREVItemDrone): clones the vanilla Equipment Drone body, master, broken interactable, and spawn card.
    // Players feed it an allowed permanent item (up to 5 white / 3 green / 1 other) through a scrapper-style picker.
    // The living drone shares those items with nearby allies via a safe ItemShareController subclass, survives stage
    // transitions via ItemDroneLedger on its master, stays out of Alloyed Collective drone scrapper/combiner duplication
    // (canScrap = false, canCombine = false), and returns its stored items to the player who fed them on death.
    public static class ItemDrone
    {
        public const string NameToken = "TKREV_ITEMDRONE_NAME";
        public const string PickupToken = "TKREV_ITEMDRONE_PICKUP";
        public const string DescToken = "TKREV_ITEMDRONE_DESC";
        public const string ContextToken = ItemDroneRules.ContextToken;

        public static GameObject BodyPrefab { get; private set; }
        public static GameObject MasterPrefab { get; private set; }
        public static GameObject BrokenPrefab { get; private set; }
        public static InteractableSpawnCard BrokenSpawnCard { get; private set; }
        public static DroneDef Def { get; private set; }

        static bool steppedAside, registered;
        static bool reportedCatalogError, reportedPickerError, reportedSelectError, reportedDeathError;

        public static bool IsOn =>
            registered && TinkersRevivedPlugin.Cfg.ItemDroneEnabled && !steppedAside;

        public static void Register()
        {
            try
            {
                LanguageAPI.Add(NameToken, "Item Drone");
                LanguageAPI.Add(PickupToken, "Shares fed items with nearby allies.");
                LanguageAPI.Add(DescToken, "Feed an item to activate. Shares those items with nearby players and returns them on death.");
                LanguageAPI.Add(ContextToken, "Feed an item to Item Drone");

                var baseBody = Load(AssetPaths.EquipmentDroneBody);
                var baseMaster = Load(AssetPaths.EquipmentDroneMaster);
                var baseBroken = Load(AssetPaths.EquipmentDroneBroken);
                var baseCard = LoadCard(AssetPaths.EquipmentDroneSpawnCard);
                var pickerPanel = Load(AssetPaths.ScrapperPickerPanel);

                if (baseBody == null || baseMaster == null || baseBroken == null || baseCard == null || pickerPanel == null)
                {
                    TinkersRevivedPlugin.Log.LogWarning("Item Drone: not applied (vanilla Equipment Drone or Scrapper assets missing)");
                    return;
                }

                // Body clone
                BodyPrefab = PrefabAPI.InstantiateClone(baseBody, "TKREVItemDroneBody", true);
                var body = BodyPrefab.GetComponent<CharacterBody>();
                body.baseNameToken = NameToken;
                var iconSprite = Art.Sprite(AssetPaths.ItemDroneIcon);
                if (iconSprite != null) body.portraitIcon = iconSprite.texture;
                TrySwapModel(BodyPrefab, AssetPaths.ItemDroneBody, "mdlItemDrone");

                var share = BodyPrefab.GetComponent<ItemDroneShareController>() ?? BodyPrefab.AddComponent<ItemDroneShareController>();
                share.ShareRange = TinkersRevivedPlugin.Cfg.ItemDroneShareRange;
                share.ShareCheckFrequency = TinkersRevivedPlugin.Cfg.ItemDroneShareCheckFrequency;
                share.allowNoShareInventory = true;

                // Master clone
                MasterPrefab = PrefabAPI.InstantiateClone(baseMaster, "TKREVItemDroneMaster", true);
                var master = MasterPrefab.GetComponent<CharacterMaster>();
                master.bodyPrefab = BodyPrefab;
                if (MasterPrefab.GetComponent<ItemDroneLedger>() == null)
                    MasterPrefab.AddComponent<ItemDroneLedger>();

                // Broken interactable clone
                BrokenPrefab = PrefabAPI.InstantiateClone(baseBroken, "TKREVItemDroneBroken", true);
                var purchase = BrokenPrefab.GetComponent<PurchaseInteraction>();
                if (purchase != null) purchase.SetAvailable(false);
                if (purchase != null) UnityEngine.Object.DestroyImmediate(purchase);
                var summon = BrokenPrefab.GetComponent<SummonMasterBehavior>();
                if (summon != null) UnityEngine.Object.DestroyImmediate(summon);
                TrySwapModel(BrokenPrefab, AssetPaths.ItemDroneBroken, "mdlItemDrone");

                var picker = BrokenPrefab.GetComponent<PickupPickerController>() ?? BrokenPrefab.AddComponent<PickupPickerController>();
                picker.panelPrefab = pickerPanel;
                picker.cutoffDistance = 10f;
                picker.contextString = ContextToken;
                picker.shouldProximityHighlight = true;
                picker.canUseTemporaryItems = false;
                picker.canUseRentalItems = false;
                picker.allowRemoteOpInteraction = false;
                if (BrokenPrefab.GetComponent<ItemDroneBrokenController>() == null)
                    BrokenPrefab.AddComponent<ItemDroneBrokenController>();

                // Highlight / ping display name token if present
                var disp = BrokenPrefab.GetComponent<GenericDisplayNameProvider>();
                if (disp != null) disp.displayToken = NameToken;

                // Spawn card clone (matches Equipment Drone credit cost and placement rules)
                BrokenSpawnCard = UnityEngine.Object.Instantiate(baseCard);
                BrokenSpawnCard.name = "iscTKREVItemDroneBroken";
                BrokenSpawnCard.prefab = BrokenPrefab;
                BrokenSpawnCard.sendOverNetwork = true;

                // DroneDef keeps it out of Alloyed Collective drone scrapper/combiner duplication.
                var droneDef = ScriptableObject.CreateInstance<DroneDef>();
                droneDef.name = "TKREVItemDrone";
                droneDef.nameToken = NameToken;
                droneDef.pickupToken = PickupToken;
                droneDef.descriptionToken = DescToken;
                droneDef.bodyPrefab = BodyPrefab;
                AccessTools.FieldRefAccess<DroneDef, GameObject>("_masterPrefab")(droneDef) = MasterPrefab;
                droneDef.droneBrokenSpawnCard = BrokenSpawnCard;
#pragma warning disable CS0618 // Addressables reference is empty for runtime-borrowed sprites
                droneDef.iconSprite = iconSprite;
#pragma warning restore CS0618
                droneDef.canDrop = false;
                droneDef.canScrap = false;
                droneDef.canCombine = false;
                droneDef.droneType = DroneType.Utility;
                droneDef.tier = ItemTier.Tier2;

                ContentAddition.AddBody(BodyPrefab);
                ContentAddition.AddMaster(MasterPrefab);
                PrefabAPI.RegisterNetworkPrefab(BrokenPrefab);
                ContentAddition.AddDroneDef(droneDef);
                Def = droneDef;

                if (TinkersRevivedPlugin.Cfg.ItemDroneEnabled)
                {
                    DirectorAPI.Helpers.AddNewInteractable(new DirectorAPI.DirectorCardHolder
                    {
                        Card = new DirectorCard { spawnCard = BrokenSpawnCard, selectionWeight = 2, preventOverhead = false },
                        InteractableCategory = DirectorAPI.InteractableCategory.Drones,
                    });
                }

                registered = true;
                TinkersRevivedPlugin.Log.LogInfo($"Item Drone: registered (Enabled = {(TinkersRevivedPlugin.Cfg.ItemDroneEnabled ? "true" : "false")} in this PC's config; the host's setting decides)");
            }
            catch (Exception e)
            {
                TinkersRevivedPlugin.Log.LogWarning($"Item Drone: not applied ({e.GetType().Name}: {e.Message})");
            }
        }

        public static void Hook()
        {
            if (!registered) return;
            BodyCatalog.availability.CallWhenAvailable(OnCatalogReady);
            GlobalEventManager.onCharacterDeathServer += OnCharacterDeath;
        }

        static void OnCatalogReady()
        {
            try
            {
                if (BodyCatalog.FindBodyIndex(StepAside.OriginalItemDroneBodyName) == BodyIndex.None) return;
                steppedAside = true;
                TinkersRevivedPlugin.Log.LogWarning("Item Drone: TinkersSatchel's own version is back; ours stays off");
            }
            catch (Exception e) { ReportOnce(ref reportedCatalogError, "catalog check", e); }
        }

        static void OnCharacterDeath(DamageReport report)
        {
            try
            {
                if (!NetworkServer.active || report == null || report.victimMaster == null) return;
                var ledger = report.victimMaster.GetComponent<ItemDroneLedger>();
                if (ledger == null) return;
                var body = report.victimBody;
                var share = body != null ? body.GetComponent<ItemDroneShareController>() : null;
                if (share != null) share.ClearAllSharedItems();
                var pos = body != null ? body.corePosition : Vector3.zero;
                ledger.ReturnAll(pos, TinkersRevivedPlugin.Cfg.ItemDroneReturnItemsOnDeath);
            }
            catch (Exception e) { ReportOnce(ref reportedDeathError, "death return", e); }
        }

        // Swaps only the visual mesh subtree from TinkersSatchel's prefab if found, leaving vanilla physics/colliders safe.
        static void TrySwapModel(GameObject clone, string bundlePath, string modelName)
        {
            var src = Art.Prefab(bundlePath);
            if (src == null) return;
            var modelSrc = FindChild(src.transform, modelName) ?? src.GetComponent<ModelLocator>()?.modelTransform;
            if (modelSrc == null) return;
            var modelLocator = clone.GetComponent<ModelLocator>();
            var targetParent = modelLocator != null && modelLocator.modelTransform != null ? modelLocator.modelTransform : null;
            if (targetParent == null) return;
            // Hide vanilla mesh renderers on the clone while keeping its animation/transform root intact.
            // Use forceRenderingOff so EquipmentDrone's CharacterModel won't re-enable them during material updates.
            Material fallbackMat = null;
            foreach (var r in targetParent.GetComponentsInChildren<Renderer>(true))
            {
                if (fallbackMat == null && r.sharedMaterial != null) fallbackMat = r.sharedMaterial;
                r.enabled = false;
                r.forceRenderingOff = true;
            }
            var visual = UnityEngine.Object.Instantiate(modelSrc.gameObject, targetParent, false);
            visual.name = modelName;
            // Apply materials recorded in TinkersSatchel's CharacterModel.baseRendererInfos before stripping CharacterModel
            // (ItemDroneBody.prefab ships null sharedMaterials on its MeshRenderers; ItemDroneBroken holds fallback materials).
            foreach (var cm in visual.GetComponentsInChildren<CharacterModel>(true))
            {
                if (cm == null || cm.baseRendererInfos == null) continue;
                foreach (var info in cm.baseRendererInfos)
                {
                    if (info.renderer != null && info.defaultMaterial != null && info.renderer.sharedMaterial == null)
                        info.renderer.sharedMaterial = info.defaultMaterial;
                }
            }
            // Fall back to ItemDroneBroken's matching renderer materials or vanilla EquipmentDrone's material if still null.
            Dictionary<string, Material> brokenMats = null;
            foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
            {
                if (r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name != "Hidden/InternalErrorShader") continue;
                if (brokenMats == null)
                {
                    brokenMats = new Dictionary<string, Material>(StringComparer.Ordinal);
                    var brokenSrc = Art.Prefab(AssetPaths.ItemDroneBroken);
                    if (brokenSrc != null)
                        foreach (var br in brokenSrc.GetComponentsInChildren<Renderer>(true))
                            if (br.sharedMaterial != null && !brokenMats.ContainsKey(br.name))
                                brokenMats[br.name] = br.sharedMaterial;
                }
                if (brokenMats.TryGetValue(r.name, out var bm) && bm != null) r.sharedMaterial = bm;
                else if (fallbackMat != null) r.sharedMaterial = fallbackMat;
            }
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            // Scale to match vanilla broken Equipment Drone size (~0.65 world scale) on the pre-scaled 0.12 parent root.
            const float targetWorldScale = 0.65f;
            var parentScale = targetParent.lossyScale;
            var srcScale = modelSrc.localScale;
            visual.transform.localScale = new Vector3(
                parentScale.x > 0.001f ? (srcScale.x * targetWorldScale) / parentScale.x : srcScale.x,
                parentScale.y > 0.001f ? (srcScale.y * targetWorldScale) / parentScale.y : srcScale.y,
                parentScale.z > 0.001f ? (srcScale.z * targetWorldScale) / parentScale.z : srcScale.z);
            // Strip TILER2/TinkersSatchel scripts and any unwired gameplay/aim/hurtbox components so only visual meshes survive.
            foreach (var c in visual.GetComponentsInChildren<AimAnimator>(true))
                UnityEngine.Object.DestroyImmediate(c);
            foreach (var c in visual.GetComponentsInChildren<HurtBox>(true))
                UnityEngine.Object.DestroyImmediate(c);
            foreach (var c in visual.GetComponentsInChildren<HurtBoxGroup>(true))
                UnityEngine.Object.DestroyImmediate(c);
            foreach (var c in visual.GetComponentsInChildren<HealthComponent>(true))
                UnityEngine.Object.DestroyImmediate(c);
            foreach (var c in visual.GetComponentsInChildren<CharacterModel>(true))
                UnityEngine.Object.DestroyImmediate(c);
            foreach (var c in visual.GetComponentsInChildren<Component>(true))
            {
                if (c == null) continue;
                var tn = c.GetType().Name;
                var ns = c.GetType().Namespace ?? "";
                if (ns == "UnityEngine" && tn.EndsWith("Collider", StringComparison.Ordinal))
                    UnityEngine.Object.DestroyImmediate(c);
            }
            foreach (var mb in visual.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                var ns = mb.GetType().Namespace ?? "";
                if (ns.StartsWith("TILER2", StringComparison.Ordinal) || ns.StartsWith("ThinkInvisible", StringComparison.Ordinal))
                    UnityEngine.Object.DestroyImmediate(mb);
            }
        }

        static Transform FindChild(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindChild(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        static GameObject Load(string key)
        {
            try { return Addressables.LoadAssetAsync<GameObject>(key).WaitForCompletion(); }
            catch (Exception e) { TinkersRevivedPlugin.Log.LogWarning($"Item Drone: failed loading {key} ({e.Message})"); return null; }
        }

        static InteractableSpawnCard LoadCard(string key)
        {
            try { return Addressables.LoadAssetAsync<InteractableSpawnCard>(key).WaitForCompletion(); }
            catch (Exception e) { TinkersRevivedPlugin.Log.LogWarning($"Item Drone: failed loading {key} ({e.Message})"); return null; }
        }

        static void ReportOnce(ref bool reported, string what, Exception e)
        {
            if (reported) return;
            reported = true;
            TinkersRevivedPlugin.Log.LogWarning($"Item Drone: {what} failed; shown once: {e.GetType().Name}: {e.Message}");
        }

        // Attached to TKREVItemDroneBroken: wires PickupPickerController to the player's allowed permanent items.
        public sealed class ItemDroneBrokenController : MonoBehaviour
        {
            PickupPickerController picker;
            Interactor lastInteractor;
            bool consumed;

            void Awake()
            {
                picker = GetComponent<PickupPickerController>();
                if (picker == null) return;
                picker.onServerInteractionBegin.AddListener(OnInteractBegin);
                picker.onUniquePickupSelected.AddListener(OnPickupSelected);
            }

            void OnInteractBegin(Interactor interactor)
            {
                try
                {
                    if (!NetworkServer.active || consumed) return;
                    if (!IsOn)
                    {
                        picker.SetAvailable(false);
                        return;
                    }
                    lastInteractor = interactor;
                    var body = interactor != null ? interactor.GetComponent<CharacterBody>() : null;
                    var inv = body != null ? body.inventory : null;
                    if (inv == null)
                    {
                        picker.SetOptionsServer(Array.Empty<PickupPickerController.Option>());
                        return;
                    }
                    var exclude = MimicRules.ParseList(TinkersRevivedPlugin.Cfg.MimicExclude);
                    var options = new List<PickupPickerController.Option>();
                    var seen = new HashSet<ItemIndex>();
                    foreach (var idx in inv.itemAcquisitionOrder)
                    {
                        if (!seen.Add(idx)) continue;
                        var def = ItemCatalog.GetItemDef(idx);
                        if (def == null) continue;
                        int perm = inv.GetItemCountPermanent(idx);
                        if (!ItemDroneRules.IsAllowedItem(perm, def.hidden, (int)def.tier, def.name,
                                def.ContainsTag(ItemTag.Scrap) || def.ContainsTag(ItemTag.PriorityScrap),
                                def.ContainsTag(ItemTag.CannotCopy), def.isConsumed, exclude)) continue;
                        var pickup = PickupCatalog.FindPickupIndex(idx);
                        if (pickup.Equals(PickupIndex.none)) continue;
                        options.Add(new PickupPickerController.Option
                        {
                            available = true,
                            pickup = new UniquePickup(pickup),
                        });
                    }
                    picker.SetOptionsServer(options.ToArray());
                }
                catch (Exception e) { ReportOnce(ref reportedPickerError, "picker options", e); }
            }

            void OnPickupSelected(UniquePickup uniquePickup)
            {
                try
                {
                    if (!NetworkServer.active || consumed || !IsOn) return;
                    var body = lastInteractor != null ? lastInteractor.GetComponent<CharacterBody>() : null;
                    var master = body != null ? body.master : null;
                    var inv = master != null ? master.inventory : null;
                    if (inv == null) return;

                    var pickupDef = PickupCatalog.GetPickupDef(uniquePickup.pickupIndex);
                    if (pickupDef == null || pickupDef.itemIndex == ItemIndex.None) return;
                    var itemDef = ItemCatalog.GetItemDef(pickupDef.itemIndex);
                    if (itemDef == null) return;

                    var exclude = MimicRules.ParseList(TinkersRevivedPlugin.Cfg.MimicExclude);
                    int perm = inv.GetItemCountPermanent(itemDef.itemIndex);
                    if (!ItemDroneRules.IsAllowedItem(perm, itemDef.hidden, (int)itemDef.tier, itemDef.name,
                            itemDef.ContainsTag(ItemTag.Scrap) || itemDef.ContainsTag(ItemTag.PriorityScrap),
                            itemDef.ContainsTag(ItemTag.CannotCopy), itemDef.isConsumed, exclude)) return;

                    int take = ItemDroneRules.TakeCount(perm, (int)itemDef.tier);
                    if (take <= 0) return;

                    consumed = true;
                    picker.SetAvailable(false);
                    inv.RemoveItemPermanent(itemDef.itemIndex, take);

                    var droneMaster = new MasterSummon
                    {
                        masterPrefab = MasterPrefab,
                        position = transform.position + Vector3.up * 2f,
                        rotation = transform.rotation,
                        summonerBodyObject = body.gameObject,
                        ignoreTeamMemberLimit = true,
                        teamIndexOverride = master.teamIndex,
                    }.Perform();

                    if (droneMaster == null)
                    {
                        // Roll back so the player never loses items if the summon fails.
                        inv.GiveItemPermanent(itemDef.itemIndex, take);
                        consumed = false;
                        picker.SetAvailable(true);
                        return;
                    }

                    var ledger = droneMaster.GetComponent<ItemDroneLedger>() ?? droneMaster.gameObject.AddComponent<ItemDroneLedger>();
                    ledger.Record(master, itemDef.itemIndex, take);
                    droneMaster.inventory.GiveItemPermanent(itemDef.itemIndex, take);

                    var droneBody = droneMaster.GetBody();
                    if (droneBody != null)
                    {
                        var share = droneBody.GetComponent<ItemDroneShareController>();
                        if (share != null) share.SyncFromLedger(ledger);
                        if (droneBody.mainHurtBox != null)
                        {
                            ItemTransferOrb.DispatchItemTransferOrb(new ItemTransferOrb.DispatchArgs
                            {
                                origin = body.corePosition,
                                inventoryToGrantTo = null,
                                itemIndex = itemDef.itemIndex,
                                permanentCount = take,
                                onArrivalBehavior = _ => { },
                                orbDestinationOverride = droneBody.mainHurtBox,
                                travelDuration = 0.7f,
                            });
                        }
                    }

                    if (TinkersRevivedPlugin.Cfg.DebugLog)
                        TinkersRevivedPlugin.Log.LogInfo(ItemDroneRules.FeedLine(itemDef.name, take));

                    NetworkServer.Destroy(gameObject);
                }
                catch (Exception e) { ReportOnce(ref reportedSelectError, "feed item", e); }
            }
        }

        // Attached to TKREVItemDroneMaster: persists fed items across stages and returns them on death.
        public sealed class ItemDroneLedger : MonoBehaviour
        {
            public struct Entry
            {
                public CharacterMaster Feeder;
                public ItemIndex Item;
                public int Count;
            }

            readonly List<Entry> entries = new List<Entry>();
            public IReadOnlyList<Entry> Entries => entries;

            public void Record(CharacterMaster feeder, ItemIndex item, int count)
            {
                if (count <= 0 || item == ItemIndex.None) return;
                entries.Add(new Entry { Feeder = feeder, Item = item, Count = count });
            }

            public void ReturnAll(Vector3 dropPosition, bool returnToFeeder)
            {
                if (entries.Count == 0) return;
                int count = entries.Count;
                bool dropped = false;
                foreach (var e in entries)
                {
                    if (returnToFeeder && e.Feeder != null && e.Feeder.inventory != null)
                    {
                        e.Feeder.inventory.GiveItemPermanent(e.Item, e.Count);
                    }
                    else
                    {
                        dropped = true;
                        var pickup = PickupCatalog.FindPickupIndex(e.Item);
                        if (!pickup.Equals(PickupIndex.none))
                        {
                            for (int i = 0; i < e.Count; i++)
                            {
                                PickupDropletController.CreatePickupDroplet(new GenericPickupController.CreatePickupInfo
                                {
                                    pickup = new UniquePickup(pickup),
                                    position = dropPosition,
                                    rotation = Quaternion.identity,
                                }, dropPosition, Vector3.up * 20f);
                            }
                        }
                    }
                }
                entries.Clear();
                if (TinkersRevivedPlugin.Cfg.DebugLog)
                    TinkersRevivedPlugin.Log.LogInfo(ItemDroneRules.ReturnLine(count, dropped));
            }
        }

        // Safe subclass of RoR2's ItemShareController: filters targets (players only by default, optional minions),
        // avoids mutating _shareObjects while iterating forward, and syncs strictly from ItemDroneLedger.
        public sealed class ItemDroneShareController : ItemShareController
        {
            readonly HashSet<CharacterMaster> desired = new HashSet<CharacterMaster>();
            readonly List<CharacterMaster> toRemove = new List<CharacterMaster>();
            readonly List<CharacterMaster> toAdd = new List<CharacterMaster>();
            readonly Dictionary<ItemIndex, int> sharedSnapshot = new Dictionary<ItemIndex, int>();
            bool synced;

            void Start()
            {
                if (!NetworkServer.active) return;
                var body = GetComponent<CharacterBody>();
                var ledger = body != null && body.master != null ? body.master.GetComponent<ItemDroneLedger>() : null;
                if (ledger != null) SyncFromLedger(ledger);
            }

            public void SyncFromLedger(ItemDroneLedger ledger)
            {
                if (!NetworkServer.active || ledger == null) return;
                if (synced) ClearAllSharedItems();
                sharedSnapshot.Clear();
                foreach (var e in ledger.Entries)
                {
                    if (sharedSnapshot.TryGetValue(e.Item, out int existing)) sharedSnapshot[e.Item] = existing + e.Count;
                    else sharedSnapshot[e.Item] = e.Count;
                }
                synced = true;
                // Keep ItemShareController.isSharing true while items are stored; Update() returns immediately when it is false.
                set_isSharing_Safe(sharedSnapshot.Count > 0);
                if (sharedSnapshot.Count > 0) UpdateShare();
            }

            public void ClearAllSharedItems()
            {
                if (!NetworkServer.active) return;
                foreach (var m in _shareObjects)
                {
                    if (m == null || m.inventory == null) continue;
                    foreach (var kv in sharedSnapshot)
                    {
                        int have = m.inventory.GetItemCountChanneled(kv.Key);
                        int rem = Math.Min(kv.Value, have);
                        if (rem > 0) m.inventory.RemoveItemChanneled(kv.Key, rem);
                    }
                }
                _shareObjects.Clear();
                set_isSharing_Safe(false);
            }

            void set_isSharing_Safe(bool value)
            {
                isSharing = value;
            }

            protected override void UpdateShare()
            {
                if (!NetworkServer.active || !IsOn || sharedSnapshot.Count == 0) return;
                var myBody = GetComponent<CharacterBody>();
                if (myBody == null || _teamComponent == null) return;

                float range = TinkersRevivedPlugin.Cfg.ItemDroneShareRange;
                float rangeSqr = range * range;
                bool shareMinions = TinkersRevivedPlugin.Cfg.ItemDroneShareWithMinions;
                var myPos = myBody.corePosition;
                var members = TeamComponent.GetTeamMembers(_teamComponent.teamIndex);

                desired.Clear();
                if (members != null)
                {
                    foreach (var tc in members)
                    {
                        if (tc == null || tc.body == null || tc.body == myBody) continue;
                        var m = tc.body.master;
                        if (m == null || m.inventory == null) continue;
                        bool isPlayer = m.playerCharacterMasterController != null;
                        var owner = m.minionOwnership != null ? m.minionOwnership.ownerMaster : null;
                        bool isPlayerMinion = owner != null && owner.playerCharacterMasterController != null;
                        float distSqr = (tc.body.corePosition - myPos).sqrMagnitude;
                        if (ItemDroneRules.IsEligibleShareTarget(isPlayer, isPlayerMinion, shareMinions, true, true, distSqr, rangeSqr))
                            desired.Add(m);
                    }
                }

                // Prune null/destroyed entries cleanly before computing diff.
                _shareObjects.RemoveAll(m => m == null);
                ItemDroneRules.ComputeShareDiff(_shareObjects, desired, toRemove, toAdd);

                foreach (var rem in toRemove)
                {
                    _shareObjects.Remove(rem);
                    if (rem == null || rem.inventory == null) continue;
                    foreach (var kv in sharedSnapshot)
                    {
                        int have = rem.inventory.GetItemCountChanneled(kv.Key);
                        int n = Math.Min(kv.Value, have);
                        if (n > 0) rem.inventory.RemoveItemChanneled(kv.Key, n);
                    }
                }

                foreach (var add in toAdd)
                {
                    _shareObjects.Add(add);
                    if (add == null || add.inventory == null) continue;
                    foreach (var kv in sharedSnapshot)
                        add.inventory.GiveItemChanneled(kv.Key, kv.Value);
                }

                // Stay active while items are stored so walking out of range and back resumes sharing.
                set_isSharing_Safe(sharedSnapshot.Count > 0);
            }
        }
    }
}
