using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using R2API;
using RoR2;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Networking;

namespace TinkersRevived
{
    // Gup Ray (TKREVGupRay) + hidden counter (TKREVGupCounter): void red item that corrupts TinkersSatchel's Shrink Ray.
    // On hit (host), splits eligible enemies via RoR2's BodySplitter, propagates CombatSquad membership BEFORE quietly
    // removing the original (no death event / Sacrifice farm), and scales stats + model size on every PC from the synced counter.
    public static class GupRayItem
    {
        public const string NameToken = "TKREV_GUPRAY_NAME";
        public const string PickupToken = "TKREV_GUPRAY_PICKUP";
        public const string DescToken = "TKREV_GUPRAY_DESC";
        public const string CounterToken = "TKREV_GUPCOUNTER_NAME";
        public const string ShrinkRayName = "TKSATShrinkRay";

        public static ItemDef Def { get; private set; }
        public static ItemDef CounterDef { get; private set; }

        static bool steppedAside, effectLoaded;
        static bool reportedCatalogError, reportedRuleBookError, reportedSplitError, reportedRelationError, reportedStatsError;
        static GameObject splitEffect;
        static readonly Dictionary<GameObject, float> lastSplitByAttacker = new Dictionary<GameObject, float>();
        static Action<CharacterBody, float> setMaxHealth, setDamage, setAttackSpeed, setMoveSpeed;
        static AccessTools.FieldRef<BodySplitter, Dictionary<CharacterBody, Vector3>> splitterSpawned;

        sealed class ScaleBox { public Vector3 BaseScale; }
        sealed class FractionBox { public float Fraction; }
        static readonly ConditionalWeakTable<CharacterBody, ScaleBox> baseScales = new ConditionalWeakTable<CharacterBody, ScaleBox>();
        static readonly ConditionalWeakTable<CharacterBody, FractionBox> pendingCopyHealth = new ConditionalWeakTable<CharacterBody, FractionBox>();

        public static bool IsOn =>
            TinkersRevivedPlugin.Cfg.GupRayEnabled && !steppedAside && Def != null && Def.itemIndex != ItemIndex.None
            && CounterDef != null && CounterDef.itemIndex != ItemIndex.None;

        public static void Register()
        {
            var counter = ScriptableObject.CreateInstance<ItemDef>();
            counter.name = "TKREVGupCounter";
            counter.nameToken = CounterToken;
            counter.hidden = true;
            counter.canRemove = false;
            counter.tags = new[]
            {
                ItemTag.CannotSteal, ItemTag.CannotCopy, ItemTag.CannotDuplicate, ItemTag.CannotTransform,
                ItemTag.CannotDisable, ItemTag.CannotShare, ItemTag.CannotMagnify,
            };
            // NoTier is required so RoR2.BodySplitter.CopyItemFilter copies the counter onto split children.
            AccessTools.FieldRefAccess<ItemDef, ItemTier>("deprecatedTier")(counter) = ItemTier.NoTier;
            LanguageAPI.Add(CounterToken, "Gup Ray split count");
            if (ItemAPI.Add(new CustomItem(counter, new ItemDisplayRuleDict(null))))
                CounterDef = counter;
            else
                TinkersRevivedPlugin.Log.LogWarning("Gup Ray: counter item not registered (R2API refused it)");

            var def = ScriptableObject.CreateInstance<ItemDef>();
            def.name = "TKREVGupRay";
            def.nameToken = NameToken;
            def.pickupToken = PickupToken;
            def.descriptionToken = DescToken;
            def.canRemove = true;
            def.tags = new[] { ItemTag.Utility };
            AccessTools.FieldRefAccess<ItemDef, ItemTier>("deprecatedTier")(def) = ItemTier.VoidTier3;
#pragma warning disable CS0618 // the pickup reads these when the Addressables references are empty
            def.pickupIconSprite = Art.Sprite(AssetPaths.GupRayIcon);
            def.pickupModelPrefab = Art.Prefab(AssetPaths.GupRayPrefab);
#pragma warning restore CS0618
            LanguageAPI.Add(NameToken, "Gup Ray");
            LanguageAPI.Add(PickupToken, GupRayRules.Pickup);
            LanguageAPI.Add(DescToken, GupRayRules.Description(TinkersRevivedPlugin.Cfg.GupRaySplitCooldown));
            if (ItemAPI.Add(new CustomItem(def, new ItemDisplayRuleDict(null))))
            {
                Def = def;
                TinkersRevivedPlugin.Log.LogInfo($"Gup Ray: registered (Enabled = {(TinkersRevivedPlugin.Cfg.GupRayEnabled ? "true" : "false")} in this PC's config; the host's setting decides)");
            }
            else TinkersRevivedPlugin.Log.LogWarning("Gup Ray: not registered (R2API refused it)");
        }

        public static void Hook(Harmony harmony)
        {
            ItemCatalog.availability.CallWhenAvailable(OnCatalogReady);
            Run.onServerRunSetRuleBookGlobal += OnRuleBook;
            Run.onRunDestroyGlobal += _ => lastSplitByAttacker.Clear();
            CharacterBody.onBodyStartGlobal += OnBodyStartGlobal;
            GlobalEventManager.onServerDamageDealt += OnServerDamageDealt;

            try
            {
                var setRel = AccessTools.Method(typeof(ItemCatalog), "SetItemRelationships", new[] { typeof(ItemRelationshipProvider[]) })
                    ?? throw new MissingMethodException("ItemCatalog", "SetItemRelationships");
                splitterSpawned = AccessTools.FieldRefAccess<BodySplitter, Dictionary<CharacterBody, Vector3>>("spawnedBodyVelocity");
                harmony.Patch(setRel, prefix: new HarmonyMethod(typeof(GupRayItem), nameof(AddContagiousRelationship)));
                TinkersRevivedPlugin.Log.LogInfo("Gup Ray: Shrink Ray corruption hook applied");
            }
            catch (Exception e)
            {
                TinkersRevivedPlugin.Log.LogWarning($"Gup Ray: Shrink Ray corruption not applied ({e.GetType().Name}: {e.Message})");
            }

            try
            {
                setMaxHealth = AccessTools.MethodDelegate<Action<CharacterBody, float>>(AccessTools.PropertySetter(typeof(CharacterBody), nameof(CharacterBody.maxHealth)));
                setDamage = AccessTools.MethodDelegate<Action<CharacterBody, float>>(AccessTools.PropertySetter(typeof(CharacterBody), nameof(CharacterBody.damage)));
                setAttackSpeed = AccessTools.MethodDelegate<Action<CharacterBody, float>>(AccessTools.PropertySetter(typeof(CharacterBody), nameof(CharacterBody.attackSpeed)));
                setMoveSpeed = AccessTools.MethodDelegate<Action<CharacterBody, float>>(AccessTools.PropertySetter(typeof(CharacterBody), nameof(CharacterBody.moveSpeed)));
                var recalc = AccessTools.Method(typeof(CharacterBody), nameof(CharacterBody.RecalculateStats), Type.EmptyTypes)
                    ?? throw new MissingMethodException("CharacterBody", "RecalculateStats");
                harmony.Patch(recalc,
                    prefix: new HarmonyMethod(typeof(GupRayItem), nameof(CaptureHealthBeforeRecalc)),
                    postfix: new HarmonyMethod(typeof(GupRayItem), nameof(ApplySplitStatCuts)));
                TinkersRevivedPlugin.Log.LogInfo("Gup Ray: stat cuts applied");
            }
            catch (Exception e)
            {
                TinkersRevivedPlugin.Log.LogWarning($"Gup Ray: stat cuts not applied ({e.GetType().Name}: {e.Message})");
            }
        }

        // Links TKSATShrinkRay -> TKREVGupRay as a Void corruption when both are available and Gup Ray is enabled.
        // Parameter must be named "newProviders" to match RoR2.ItemCatalog.SetItemRelationships.
        static void AddContagiousRelationship(ref ItemRelationshipProvider[] newProviders)
        {
            try
            {
                if (!TinkersRevivedPlugin.Cfg.GupRayEnabled || steppedAside || Def == null || Def.itemIndex == ItemIndex.None) return;
                if (DLC1Content.ItemRelationshipTypes.ContagiousItem == null) return;
                var shrinkDef = ItemCatalog.allItemDefs.FirstOrDefault(d => d != null && d.name == ShrinkRayName);
                if (shrinkDef == null)
                {
                    TinkersRevivedPlugin.Log.LogInfo("Gup Ray: Shrink Ray not found; corruption skipped");
                    return;
                }
                var provider = ScriptableObject.CreateInstance<ItemRelationshipProvider>();
                provider.relationshipType = DLC1Content.ItemRelationshipTypes.ContagiousItem;
                provider.relationships = new[] { new ItemDef.Pair { itemDef1 = shrinkDef, itemDef2 = Def } };
                var list = newProviders != null ? new List<ItemRelationshipProvider>(newProviders) : new List<ItemRelationshipProvider>();
                list.Add(provider);
                newProviders = list.ToArray();
                TinkersRevivedPlugin.Log.LogInfo("Gup Ray: corrupts Shrink Ray");
            }
            catch (Exception e) { ReportOnce(ref reportedRelationError, "corruption link", e); }
        }

        static void OnCatalogReady()
        {
            try
            {
                if (ItemCatalog.FindItemIndex(StepAside.OriginalGupRayName) == ItemIndex.None) return;
                steppedAside = true;
                TinkersRevivedPlugin.Log.LogWarning("Gup Ray: TinkersSatchel's own version is back; ours stays off");
            }
            catch (Exception e) { ReportOnce(ref reportedCatalogError, "catalog check", e); }
        }

        static void OnRuleBook(Run run, RuleBook ruleBook)
        {
            try
            {
                if (IsOn || run == null || run.availableItems == null || Def == null || Def.itemIndex == ItemIndex.None) return;
                run.availableItems.Remove(Def.itemIndex);
                if (TinkersRevivedPlugin.Cfg.DebugLog) TinkersRevivedPlugin.Log.LogInfo("Gup Ray: off, kept out of this run's drops");
            }
            catch (Exception e) { ReportOnce(ref reportedRuleBookError, "drop removal", e); }
        }

        // Host only. Splits eligible enemies via BodySplitter and removes the original quietly (no death event / Sacrifice farm).
        static void OnServerDamageDealt(DamageReport report)
        {
            try
            {
                if (!NetworkServer.active || !IsOn || report == null || report.damageInfo == null || report.damageInfo.rejected) return;
                var attackerBody = report.attackerBody;
                var victimBody = report.victimBody;
                if (attackerBody == null || victimBody == null || attackerBody.inventory == null) return;

                int attackerStacks = attackerBody.inventory.GetItemCountEffective(Def);
                if (attackerStacks <= 0) return;

                var victimMaster = report.victimMaster ?? victimBody.master;
                var victimInv = victimMaster != null ? victimMaster.inventory : null;
                bool isSelf = victimBody == attackerBody || (report.attackerMaster != null && report.attackerMaster == victimMaster);
                int victimCounter = victimInv != null ? victimInv.GetItemCountEffective(CounterDef) : 0;
                int livingMonsters = TeamComponent.GetTeamMembers(TeamIndex.Monster)?.Count ?? 0;

                float now = Time.fixedTime;
                float lastAt = lastSplitByAttacker.TryGetValue(attackerBody.gameObject, out float prev) ? prev : float.NaN;
                if (!GupRayRules.CanSplit(true, attackerStacks, victimMaster != null, victimInv != null, isSelf,
                        victimBody.name, victimCounter, now, lastAt, TinkersRevivedPlugin.Cfg.GupRaySplitCooldown,
                        livingMonsters, TinkersRevivedPlugin.Cfg.GupRaySplitLimit)) return;

                if (!victimMaster.masterIndex.isValid) return;
                var masterPrefab = MasterCatalog.GetMasterPrefab(victimMaster.masterIndex);
                if (masterPrefab == null) return;

                // Prune destroyed attackers occasionally so the dictionary never grows unbounded.
                if (lastSplitByAttacker.Count > 32)
                {
                    foreach (var dead in lastSplitByAttacker.Keys.Where(k => k == null).ToList())
                        lastSplitByAttacker.Remove(dead);
                }

                float origFraction = victimBody.healthComponent != null ? victimBody.healthComponent.healthFraction : 1f;
                var squads = UnityEngine.Object.FindObjectsOfType<CombatSquad>().Where(s => s != null && s.ContainsMember(victimMaster)).ToList();

                victimInv.GiveItemPermanent(CounterDef.itemIndex, 1);
                PlaySplitEffect(victimBody.corePosition);

                var splitter = new BodySplitter
                {
                    body = victimBody,
                    count = 2,
                    splinterInitialVelocityLocal = new Vector3(0f, 20f, 10f),
                    minSpawnCircleRadius = 3f,
                    moneyMultiplier = 0.5f,
                };
                splitter.masterSummon.masterPrefab = masterPrefab;
                splitter.masterSummon.ignoreTeamMemberLimit = true;
                splitter.masterSummon.teamIndexOverride = victimMaster.teamIndex;
                splitter.Perform();

                // BodySplitter records each spawned copy synchronously in spawnedBodyVelocity (CharacterMaster.onStartGlobal
                // runs later on Unity's Start frame, so it would still be empty here).
                var spawned = new List<CharacterMaster>();
                var map = splitterSpawned != null ? splitterSpawned(splitter) : null;
                if (map != null)
                {
                    foreach (var cb in map.Keys)
                        if (cb != null && cb.master != null && cb.master != victimMaster)
                            spawned.Add(cb.master);
                }

                int copiesInAllSquads = 0;
                foreach (var copy in spawned)
                {
                    bool inAll = true;
                    foreach (var squad in squads)
                    {
                        if (!squad.ContainsMember(copy)) squad.AddMember(copy);
                        if (!squad.ContainsMember(copy)) inAll = false;
                    }
                    if (inAll) copiesInAllSquads++;
                }

                if (!GupRayRules.SafeToRemoveOriginal(spawned.Count, squads.Count > 0, copiesInAllSquads))
                {
                    // Roll back the counter if no copies spawned or a boss squad didn't accept them.
                    victimInv.RemoveItemPermanent(CounterDef.itemIndex, 1);
                    return;
                }

                lastSplitByAttacker[attackerBody.gameObject] = now;

                foreach (var copy in spawned)
                {
                    // Detach from the soon-to-be-destroyed original master (preserve any higher-level owner).
                    if (copy.minionOwnership != null && copy.minionOwnership.ownerMaster == victimMaster)
                        copy.minionOwnership.SetOwner(victimMaster.minionOwnership != null ? victimMaster.minionOwnership.ownerMaster : null);
                    var cb = copy.GetBody();
                    if (cb == null) continue;
                    cb.RecalculateStats();
                    if (cb.healthComponent != null)
                        cb.healthComponent.Networkhealth = GupRayRules.CopyHealth(origFraction, cb.maxHealth);
                    // CharacterBody.Start() overwrites Networkhealth with maxHealth on the next frame, before firing onBodyStartGlobal.
                    pendingCopyHealth.Remove(cb);
                    pendingCopyHealth.Add(cb, new FractionBox { Fraction = origFraction });
                }

                if (TinkersRevivedPlugin.Cfg.DebugLog)
                    TinkersRevivedPlugin.Log.LogInfo(GupRayRules.SplitLine(victimBody.name, victimCounter + 1, spawned.Count));

                // Quiet removal: no death event, so no duplicate kill credit, XP, on-kill procs, or Sacrifice drops.
                victimMaster.DestroyBody();
                NetworkServer.Destroy(victimMaster.gameObject);
            }
            catch (Exception e) { ReportRuntimeOnce(ref reportedSplitError, "split", e); }
        }

        // Runs after CharacterBody.Start() finishes resetting Networkhealth = maxHealth so split copies keep the original's HP fraction.
        static void OnBodyStartGlobal(CharacterBody body)
        {
            try
            {
                if (!NetworkServer.active || body == null || body.healthComponent == null) return;
                if (!pendingCopyHealth.TryGetValue(body, out var box)) return;
                pendingCopyHealth.Remove(body);
                body.healthComponent.Networkhealth = GupRayRules.CopyHealth(box.Fraction, body.maxHealth);
            }
            catch (Exception e) { ReportRuntimeOnce(ref reportedSplitError, "copy health", e); }
        }

        // Captures health before RecalculateStats so we can undo RoR2's automatic Heal(newMax - oldMax) when a split
        // enemy's cut maxHealth is temporarily restored to full baseMaxHealth inside RecalculateStats.
        static void CaptureHealthBeforeRecalc(CharacterBody __instance, out float __state)
        {
            __state = -1f;
            if (!NetworkServer.active || __instance == null || __instance.healthComponent == null || CounterDef == null || CounterDef.itemIndex == ItemIndex.None) return;
            var inv = __instance.inventory;
            if (inv != null && inv.GetItemCountEffective(CounterDef) > 0)
                __state = __instance.healthComponent.health;
        }

        // Every PC: runs after CharacterBody.RecalculateStats so game updates can't overwrite the stat or scale cuts.
        static void ApplySplitStatCuts(CharacterBody __instance, float __state)
        {
            try
            {
                if (__instance == null || CounterDef == null || CounterDef.itemIndex == ItemIndex.None) return;
                var inv = __instance.inventory;
                int counter = inv != null ? inv.GetItemCountEffective(CounterDef) : 0;
                if (counter > 0)
                {
                    float hd = GupRayRules.HealthDamageMultiplier(counter);
                    float ss = GupRayRules.SpeedScaleMultiplier(counter);
                    setMaxHealth(__instance, __instance.maxHealth * hd);
                    setDamage(__instance, __instance.damage * hd);
                    setAttackSpeed(__instance, __instance.attackSpeed * ss);
                    setMoveSpeed(__instance, __instance.moveSpeed * ss);
                    if (NetworkServer.active && __instance.healthComponent != null)
                    {
                        float cap = __state >= 0f ? Math.Min(__state, __instance.maxHealth) : __instance.maxHealth;
                        if (__instance.healthComponent.health > cap)
                            __instance.healthComponent.Networkhealth = cap;
                    }
                }

                var modelTransform = __instance.modelLocator != null ? __instance.modelLocator.modelTransform : null;
                if (modelTransform != null)
                {
                    if (!baseScales.TryGetValue(__instance, out var box))
                    {
                        if (counter <= 0) return;
                        box = new ScaleBox { BaseScale = modelTransform.localScale };
                        baseScales.Add(__instance, box);
                    }
                    float scale = GupRayRules.SpeedScaleMultiplier(counter);
                    modelTransform.localScale = box.BaseScale * scale;
                }
            }
            catch (Exception e) { ReportRuntimeOnce(ref reportedStatsError, "stat cuts", e); }
        }

        static void PlaySplitEffect(Vector3 position)
        {
            if (!effectLoaded)
            {
                effectLoaded = true;
                try { splitEffect = Addressables.LoadAssetAsync<GameObject>(AssetPaths.GupSplitEffect).WaitForCompletion(); }
                catch (Exception e) { TinkersRevivedPlugin.Log.LogWarning($"Gup Ray: split effect failed to load ({e.Message})"); }
            }
            if (splitEffect == null) return;
            EffectManager.SpawnEffect(splitEffect, new EffectData { origin = position, scale = 1f }, true);
        }

        static void ReportOnce(ref bool reported, string what, Exception e)
        {
            if (reported) return;
            reported = true;
            TinkersRevivedPlugin.Log.LogWarning($"Gup Ray: {what} failed; shown once: {e.GetType().Name}: {e.Message}");
        }

        static void ReportRuntimeOnce(ref bool reported, string what, Exception e)
        {
            if (reported) return;
            reported = true;
            TinkersRevivedPlugin.Log.LogWarning($"Gup Ray: {what} failed; shown once: {e.GetType().Name}: {e.Message}");
        }
    }
}
