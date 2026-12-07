using System;
using System.Linq;
using HarmonyLib;
using R2API;
using RoR2;
using UnityEngine;

namespace TinkersRevived
{
    // Artifact of Reconfiguration on game 1.5 systems: extra equipment slots at run start (the hidden ExtraSlots item),
    // and a player's equipment used up when it's used. All of it runs on the host.
    public static class Reconfiguration
    {
        public const string NameToken = "TKREV_ARTIFACT_RECONFIG_NAME";
        public const string DescToken = "TKREV_ARTIFACT_RECONFIG_DESC";

        public static ArtifactDef Def { get; private set; }
        static bool steppedAside;
        static AccessTools.FieldRef<EquipmentSlot, EquipmentSlot.FireEquipmentResult> fireEquipmentResult;
        static bool reportedUseError;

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

        // Host. Covers players who join mid-run too.
        static void OnPlayerFirstCreated(Run run, PlayerCharacterMasterController player)
        {
            if (!IsActive || player == null) return;
            var master = player.master;
            if (master == null || master.inventory == null) return;
            int extra = TinkersRevivedPlugin.Cfg.ExtraSlots;
            ExtraSlots.Grant(master.inventory, extra);
            if (TinkersRevivedPlugin.Cfg.DebugLog) TinkersRevivedPlugin.Log.LogInfo($"Reconfiguration: gave {extra} extra slots to a player");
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
                bool transforms = fireEquipmentResult(slot).equipmentIndexToTransformInto.HasValue;
                var inventory = body != null ? body.inventory : null; // the slot's own inventory field is private; it copies this one
                if (inventory == null || !Rules.ShouldEmpty(IsActive, isPlayer, transforms)) return;
                inventory.SetEquipment(in EquipmentState.empty, in location);
                if (TinkersRevivedPlugin.Cfg.DebugLog) TinkersRevivedPlugin.Log.LogInfo($"Reconfiguration: used up equipment {index}");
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
