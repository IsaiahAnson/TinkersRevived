using System;
using System.Linq;
using HarmonyLib;
using R2API;
using RoR2;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace TinkersRevived
{
    // Artifact of Reconfiguration on game 1.5 systems: extra equipment slots at run start (the hidden ExtraSlots item),
    // a player's equipment used up when it's used, and extra equipment barrels each stage. All of it runs on the host.
    public static class Reconfiguration
    {
        public const string NameToken = "TKREV_ARTIFACT_RECONFIG_NAME";
        public const string DescToken = "TKREV_ARTIFACT_RECONFIG_DESC";

        public static ArtifactDef Def { get; private set; }
        static bool steppedAside;
        static AccessTools.FieldRef<EquipmentSlot, EquipmentSlot.FireEquipmentResult> fireEquipmentResult;
        static bool reportedUseError, reportedSlotError;
        static InteractableSpawnCard barrelCard, multishopCard;
        static bool cardsLoaded, reportedSpawnError, reportedBudgetError;
        static bool stageHasInteractables; // set before the scene director spends its budget, read after
        const int SpawnTries = 10;

        public static bool IsActive =>
            !steppedAside && Def != null && Def.artifactIndex != ArtifactIndex.None
            && Run.instance != null && RunArtifactManager.instance != null && RunArtifactManager.instance.IsArtifactEnabled(Def);

        public static void Register()
        {
            var def = ScriptableObject.CreateInstance<ArtifactDef>();
            def.cachedName = "TKREVArtifactReconfig";
            def.nameToken = NameToken;
            def.descriptionToken = DescToken;
#pragma warning disable CS0618 // the lobby reads these Sprite fields when the Addressables references are empty
            def.smallIconSelectedSprite = Art.Sprite(AssetPaths.ArtifactOn);
            def.smallIconDeselectedSprite = Art.Sprite(AssetPaths.ArtifactOff);
#pragma warning restore CS0618
            LanguageAPI.Add(NameToken, "Artifact of Reconfiguration");
            LanguageAPI.Add(DescToken, Rules.Description(TinkersRevivedPlugin.Cfg.ExtraSlots));
            if (ContentAddition.AddArtifactDef(def))
            {
                Def = def;
                TinkersRevivedPlugin.Log.LogInfo("Artifact of Reconfiguration: registered (the lobby's artifact toggle turns it on)");
            }
            else TinkersRevivedPlugin.Log.LogWarning("Artifact of Reconfiguration: not registered (R2API refused it)");
        }

        public static void Hook()
        {
            if (Def == null) return;
            ArtifactCatalog.availability.CallWhenAvailable(CheckStepAside);
            Run.onPlayerFirstCreatedServer += OnPlayerFirstCreated;
            SceneDirector.onPrePopulateSceneServer += OnScenePrePopulate;
            SceneDirector.onPostPopulateSceneServer += OnScenePopulated;
            try
            {
                fireEquipmentResult = AccessTools.FieldRefAccess<EquipmentSlot, EquipmentSlot.FireEquipmentResult>("fireEquipmentResult");
            }
            catch (Exception e)
            {
                TinkersRevivedPlugin.Log.LogWarning($"Artifact of Reconfiguration: used-up equipment not applied ({e.GetType().Name}: {e.Message})");
                return;
            }
            EquipmentSlot.onServerEquipmentActivatedDetailed += OnEquipmentUsed;
        }

        static void CheckStepAside()
        {
            var tokens = Enumerable.Range(0, ArtifactCatalog.artifactCount)
                .Select(i => ArtifactCatalog.GetArtifactDef((ArtifactIndex)i))
                .Where(d => d != null && d != Def)
                .Select(d => d.nameToken);
            if (!StepAside.IsBack(tokens, StepAside.OriginalArtifactToken)) return;
            steppedAside = true;
            TinkersRevivedPlugin.Log.LogWarning("Artifact of Reconfiguration: TinkersSatchel's own version is back; ours stays off");
        }

        // Host. Covers players who join mid-run too. Runs inside the game's run start, so nothing escapes.
        static void OnPlayerFirstCreated(Run run, PlayerCharacterMasterController player)
        {
            try
            {
                if (!IsActive || player == null) return;
                var master = player.master;
                if (master == null || master.inventory == null) return;
                int extra = TinkersRevivedPlugin.Cfg.ExtraSlots;
                ExtraSlots.Grant(master.inventory, extra);
                if (TinkersRevivedPlugin.Cfg.DebugLog) TinkersRevivedPlugin.Log.LogInfo($"Reconfiguration: gave {extra} extra slots to a player");
            }
            catch (Exception e)
            {
                if (reportedSlotError) return;
                reportedSlotError = true;
                TinkersRevivedPlugin.Log.LogError($"Reconfiguration: giving extra slots failed; shown once: {e}");
            }
        }

        // Host, after the scene director has worked out its interactable budget and before it spends it. Hub and
        // special stages (the Bazaar, for one) get no budget, and get no extra barrels either.
        static void OnScenePrePopulate(SceneDirector director)
        {
            stageHasInteractables = false;
            try
            {
                stageHasInteractables = director != null && director.interactableCredit > 0;
            }
            catch (Exception e)
            {
                if (reportedBudgetError) return;
                reportedBudgetError = true;
                TinkersRevivedPlugin.Log.LogError($"Reconfiguration: reading this stage's interactable budget failed; shown once: {e}");
            }
        }

        // Host, after the scene director has placed the stage's interactables.
        static void OnScenePopulated(SceneDirector director)
        {
            try
            {
                var sceneInfo = SceneInfo.instance;
                if (!Rules.ShouldSpawnExtras(IsActive, DirectorCore.instance != null, sceneInfo != null && sceneInfo.groundNodes != null,
                        stageHasInteractables)) return;
                if (!LoadCards()) return;

                var run = Run.instance;
                var rng = new Xoroshiro128Plus(run.stageRng.nextUlong); // SceneDirector.rng is private in 1.5
                int wanted = Rules.ExtraSpawnCount(run.participatingPlayerCount, TinkersRevivedPlugin.Cfg.ExtraEquipmentSpawns);
                // The game refuses a card flagged for Sacrifice while Sacrifice is on (other mods may clear the flag for
                // cards they keep). Checking first turns a refused multishop into a barrel and wastes no spawn tries.
                bool sacrifice = RunArtifactManager.instance.IsArtifactEnabled(RoR2Content.Artifacts.Sacrifice);
                bool multishopAllowed = !(sacrifice && multishopCard.skipSpawnWhenSacrificeArtifactEnabled);
                bool barrelAllowed = !(sacrifice && barrelCard.skipSpawnWhenSacrificeArtifactEnabled);
                int made = 0, swapped = 0, skipped = 0;
                for (int n = 0; n < wanted; n++)
                {
                    bool rolledMultishop = Rules.IsMultishop(rng.nextNormalizedFloat, TinkersRevivedPlugin.Cfg.MultishopChance);
                    var pick = Rules.PickExtra(rolledMultishop, multishopAllowed, barrelAllowed);
                    if (pick == Rules.ExtraPick.None) { skipped++; continue; }
                    if (rolledMultishop && pick == Rules.ExtraPick.Barrel) swapped++;
                    var card = pick == Rules.ExtraPick.Multishop ? multishopCard : barrelCard;
                    var placement = new DirectorPlacementRule { placementMode = DirectorPlacementRule.PlacementMode.Random };
                    GameObject spawned = null;
                    for (int tries = 0; tries < SpawnTries && spawned == null; tries++)
                        spawned = DirectorCore.instance.TrySpawnObject(new DirectorSpawnRequest(card, placement, rng));
                    if (spawned == null) continue;
                    made++;
                    var purchase = spawned.GetComponent<PurchaseInteraction>();
                    if (purchase != null && Rules.NeedsManualScale(purchase.costType == CostTypeIndex.Money, purchase.automaticallyScaleCostWithDifficulty))
                        purchase.Networkcost = run.GetDifficultyScaledCost(purchase.cost);
                }
                if (TinkersRevivedPlugin.Cfg.DebugLog)
                    TinkersRevivedPlugin.Log.LogInfo(Rules.SpawnSummary(made, wanted, swapped, skipped));
            }
            catch (Exception e)
            {
                if (reportedSpawnError) return;
                reportedSpawnError = true;
                TinkersRevivedPlugin.Log.LogError($"Reconfiguration: extra barrels failed this stage; shown once: {e}");
            }
        }

        // Loads both spawn cards once. False (and one log line) when either is missing.
        static bool LoadCards()
        {
            if (cardsLoaded) return barrelCard != null && multishopCard != null;
            cardsLoaded = true;
            barrelCard = Addressables.LoadAssetAsync<InteractableSpawnCard>(AssetPaths.EquipmentBarrelCard).WaitForCompletion();
            multishopCard = Addressables.LoadAssetAsync<InteractableSpawnCard>(AssetPaths.EquipmentMultishopCard).WaitForCompletion();
            if (barrelCard != null && multishopCard != null) return true;
            TinkersRevivedPlugin.Log.LogWarning("Reconfiguration: extra barrels not applied (spawn card missing)");
            return false;
        }

        // Host. Runs inside EquipmentSlot.OnEquipmentExecuted, after the charge is spent and before the game's own
        // transform and cooldown steps: a throw here would skip those for this use, so nothing escapes.
        static void OnEquipmentUsed(EquipmentSlot slot, EquipmentIndex index, in EquipmentLocation location)
        {
            try
            {
                if (!IsActive || slot == null) return;
                var body = slot.characterBody;
                var master = body != null ? body.master : null;
                bool isPlayer = master != null && master.playerCharacterMasterController != null;
                var result = fireEquipmentResult(slot);
                bool transforms = result.equipmentIndexToTransformInto.HasValue;
                bool notARealUse = result.dontActivateOnEquipmentUseEffects; // the Totem of Sacrifice's first press
                var inventory = body != null ? body.inventory : null; // the slot's own inventory field is private; it copies this one
                if (inventory == null || !Rules.ShouldEmpty(IsActive, isPlayer, transforms, notARealUse)) return;
                inventory.SetEquipment(in EquipmentState.empty, in location);
                if (TinkersRevivedPlugin.Cfg.DebugLog)
                {
                    var used = EquipmentCatalog.GetEquipmentDef(index);
                    TinkersRevivedPlugin.Log.LogInfo($"Reconfiguration: used up equipment {(used != null ? used.name : index.ToString())}");
                }
            }
            catch (Exception e)
            {
                if (reportedUseError) return;
                reportedUseError = true;
                TinkersRevivedPlugin.Log.LogError($"Reconfiguration: emptying used equipment failed; shown once: {e}");
            }
        }
    }
}
