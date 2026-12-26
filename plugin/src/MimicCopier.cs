using System;
using System.Collections.Generic;
using System.Linq;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace TinkersRevived
{
    // Host only, on any inventory holding Mimics: each Mimic stack holds one channeled copy of an item the holder owns,
    // reshuffled every ScrambleSeconds, when the Mimic count changes, or when a copied item is gone. It records what it
    // gave and only ever changes that, so other channeled sources (item sharing, later the Item Drone) are never touched.
    internal sealed class MimicCopier : MonoBehaviour
    {
        Inventory inventory;
        Xoroshiro128Plus rng;
        readonly Dictionary<int, int> given = new Dictionary<int, int>();
        float stopwatch;
        int lastMimics;
        bool dirty, busy, reportedError;

        sealed class XoroRandom : IRandomSource
        {
            readonly Xoroshiro128Plus rng;
            public XoroRandom(Xoroshiro128Plus rng) { this.rng = rng; }
            public float NextFloat() => rng.nextNormalizedFloat;
            public int NextInt(int maxExclusive) => rng.RangeInt(0, maxExclusive);
        }

        void Awake()
        {
            inventory = GetComponent<Inventory>();
            if (inventory == null || Run.instance == null)
            {
                enabled = false;
                Destroy(this);
                return;
            }
            rng = new Xoroshiro128Plus(Run.instance.stageRng.nextUlong);
            stopwatch = 0f; // the first reshuffle runs on the first tick
        }

        void OnEnable()
        {
            if (inventory != null) inventory.onInventoryChanged += OnChanged;
        }

        void OnDisable()
        {
            if (inventory != null) inventory.onInventoryChanged -= OnChanged;
        }

        // Fired for our own changes too: only note it, never change the inventory from inside the event.
        void OnChanged()
        {
            try
            {
                if (!busy) dirty = true;
            }
            catch (Exception e) { Report(e); }
        }

        void FixedUpdate()
        {
            try
            {
                if (!NetworkServer.active || inventory == null) return;
                stopwatch -= Time.fixedDeltaTime;
                int mimics = MimicItem.Def != null ? inventory.GetItemCountEffective(MimicItem.Def) : 0;
                if (!MimicItem.IsOn || mimics <= 0)
                {
                    TearDown();
                    return;
                }
                bool copiedItemGone = false;
                if (dirty)
                {
                    dirty = false;
                    foreach (var item in given.Keys)
                        if (inventory.GetItemCountPermanent((ItemIndex)item) <= 0) { copiedItemGone = true; break; }
                }
                if (!MimicRules.ShouldReshuffle(busy, stopwatch <= 0f, lastMimics, mimics, copiedItemGone)) return;
                // Set before the reshuffle, so one that fails waits for the next trigger instead of retrying every tick.
                lastMimics = mimics;
                stopwatch = TinkersRevivedPlugin.Cfg.MimicScrambleSeconds;
                Reshuffle(mimics);
            }
            catch (Exception e) { Report(e); }
        }

        void Reshuffle(int mimics)
        {
            try
            {
                busy = true;
                var exclude = MimicRules.ParseList(TinkersRevivedPlugin.Cfg.MimicExclude);
                var seen = new HashSet<ItemIndex>();
                var candidates = new List<MimicCandidate>();
                foreach (var index in inventory.itemAcquisitionOrder)
                {
                    if (!seen.Add(index)) continue;
                    var def = ItemCatalog.GetItemDef(index);
                    if (def == null) continue;
                    int tier = (int)def.tier;
                    if (MimicRules.IsEligible(inventory.GetItemCountPermanent(index), def.hidden, tier,
                        def.name.StartsWith("TKREV", StringComparison.Ordinal),
                        def.ContainsTag(ItemTag.Scrap) || def.ContainsTag(ItemTag.PriorityScrap),
                        def.ContainsTag(ItemTag.CannotCopy), def.isConsumed, exclude.Contains(def.name)))
                        candidates.Add(new MimicCandidate((int)index, MimicRules.TierOf(tier)));
                }
                var picks = MimicRules.Pick(candidates, mimics, TinkersRevivedPlugin.Cfg.MimicWeights, TinkersRevivedPlugin.Cfg.MimicSpikiness, new XoroRandom(rng));
                var diff = MimicRules.Diff(given, picks);
                if (diff.Count > 0) inventory.InventoryChangedHandler(inv => Apply(inv, diff, given));
                if (TinkersRevivedPlugin.Cfg.DebugLog)
                    TinkersRevivedPlugin.Log.LogInfo(MimicRules.ReshuffleLine(gameObject.name, picks.Count, diff.Count));
            }
            catch (Exception e) { Report(e); }
            finally { busy = false; }
        }

        // Removals first, each at most what is still there as channeled stacks; then the new copies. Each change is noted
        // in the record as it's made, so the record matches the inventory even if another mod's change handler throws
        // when the change event fires afterwards.
        static void Apply(Inventory inv, Dictionary<int, int> diff, Dictionary<int, int> given)
        {
            foreach (var kv in diff)
            {
                if (kv.Value >= 0) continue;
                int remove = MimicRules.SafeRemoveCount(-kv.Value, inv.GetItemCountChanneled((ItemIndex)kv.Key));
                if (remove > 0) inv.RemoveItemChanneled((ItemIndex)kv.Key, remove);
                MimicRules.Record(given, kv.Key, kv.Value);
            }
            foreach (var kv in diff)
            {
                if (kv.Value <= 0) continue;
                inv.GiveItemChanneled((ItemIndex)kv.Key, kv.Value);
                MimicRules.Record(given, kv.Key, kv.Value);
            }
        }

        // The last Mimic is gone (or Mimic is off): every recorded copy goes, then this component.
        void TearDown()
        {
            try
            {
                if (inventory != null && given.Count > 0)
                {
                    busy = true;
                    var removals = given.ToDictionary(kv => kv.Key, kv => -kv.Value);
                    inventory.InventoryChangedHandler(inv => Apply(inv, removals, given));
                }
            }
            catch (Exception e) { Report(e); }
            finally
            {
                busy = false;
                given.Clear();
                enabled = false;
                Destroy(this);
            }
        }

        void Report(Exception e)
        {
            if (reportedError) return;
            reportedError = true;
            TinkersRevivedPlugin.Log.LogWarning($"Mimic: reshuffle failed; shown once: {e.GetType().Name}: {e.Message}");
        }
    }
}
