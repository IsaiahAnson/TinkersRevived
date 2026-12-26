using System;
using System.Linq;
using TinkersRevived;
using Cecil = Mono.Cecil;

namespace ReviveTest
{
    public static partial class Program
    {
        static void GupRayMode()
        {
            Check("IsExcludedBody skips Brother, VoidRaidCrab, ScavLunar",
                GupRayRules.IsExcludedBody("BrotherBody(Clone)")
                && GupRayRules.IsExcludedBody("VoidRaidCrabBody")
                && GupRayRules.IsExcludedBody("ScavLunar1Body"));
            Check("IsExcludedBody allows normal enemies and null/empty is excluded",
                !GupRayRules.IsExcludedBody("LemurianBody(Clone)")
                && !GupRayRules.IsExcludedBody("GolemBody(Clone)")
                && GupRayRules.IsExcludedBody(null)
                && GupRayRules.IsExcludedBody(""));

            Check("CanSplit allows eligible hit",
                GupRayRules.CanSplit(true, 1, true, true, false, "LemurianBody", 0, 10f, float.NaN, 5f, 3, 20));
            Check("CanSplit blocks when off, 0 stacks, missing master/inv, or self",
                !GupRayRules.CanSplit(false, 1, true, true, false, "LemurianBody", 0, 10f, float.NaN, 5f, 3, 20)
                && !GupRayRules.CanSplit(true, 0, true, true, false, "LemurianBody", 0, 10f, float.NaN, 5f, 3, 20)
                && !GupRayRules.CanSplit(true, 1, false, true, false, "LemurianBody", 0, 10f, float.NaN, 5f, 3, 20)
                && !GupRayRules.CanSplit(true, 1, true, false, false, "LemurianBody", 0, 10f, float.NaN, 5f, 3, 20)
                && !GupRayRules.CanSplit(true, 1, true, true, true, "LemurianBody", 0, 10f, float.NaN, 5f, 3, 20));
            Check("CanSplit enforces stack cap, excluded boss, cooldown, and monster limit",
                !GupRayRules.CanSplit(true, 1, true, true, false, "LemurianBody", 1, 10f, float.NaN, 5f, 3, 20)
                && GupRayRules.CanSplit(true, 2, true, true, false, "LemurianBody", 1, 10f, float.NaN, 5f, 3, 20)
                && !GupRayRules.CanSplit(true, 2, true, true, false, "BrotherBody", 0, 10f, float.NaN, 5f, 3, 20)
                && !GupRayRules.CanSplit(true, 2, true, true, false, "LemurianBody", 0, 12f, 10f, 5f, 3, 20)
                && GupRayRules.CanSplit(true, 2, true, true, false, "LemurianBody", 0, 15f, 10f, 5f, 3, 20)
                && !GupRayRules.CanSplit(true, 2, true, true, false, "LemurianBody", 0, 10f, float.NaN, 5f, 20, 20));

            Check("HealthDamageMultiplier: 0 -> 1, 1 -> 0.25, 2 -> 0.0625",
                Math.Abs(GupRayRules.HealthDamageMultiplier(0) - 1f) < 1e-6f
                && Math.Abs(GupRayRules.HealthDamageMultiplier(1) - 0.25f) < 1e-6f
                && Math.Abs(GupRayRules.HealthDamageMultiplier(2) - 0.0625f) < 1e-6f);
            Check("SpeedScaleMultiplier: 0 -> 1, 1 -> 0.5, 2 -> 0.25",
                Math.Abs(GupRayRules.SpeedScaleMultiplier(0) - 1f) < 1e-6f
                && Math.Abs(GupRayRules.SpeedScaleMultiplier(1) - 0.5f) < 1e-6f
                && Math.Abs(GupRayRules.SpeedScaleMultiplier(2) - 0.25f) < 1e-6f);
            Check("CopyHealth scales and clamps to [1, maxHealth]",
                Math.Abs(GupRayRules.CopyHealth(0.5f, 40f) - 20f) < 1e-5f
                && Math.Abs(GupRayRules.CopyHealth(0f, 40f) - 1f) < 1e-5f
                && Math.Abs(GupRayRules.CopyHealth(2f, 40f) - 40f) < 1e-5f);
            Check("SafeToRemoveOriginal requires copies and full CombatSquad propagation",
                !GupRayRules.SafeToRemoveOriginal(0, false, 0)
                && GupRayRules.SafeToRemoveOriginal(2, false, 0)
                && !GupRayRules.SafeToRemoveOriginal(2, true, 1)
                && GupRayRules.SafeToRemoveOriginal(2, true, 2));
            Check("OriginalGupRayName is TKSATGupRay", StepAside.OriginalGupRayName == "TKSATGupRay");
            Check("GupRay Description mentions 25%, 50%, cooldown, and Shrink Rays",
                GupRayRules.Description(5f).Contains("25% health and damage")
                && GupRayRules.Description(5f).Contains("50% size and speed")
                && GupRayRules.Description(5f).Contains("5s")
                && GupRayRules.Description(5f).Contains("Shrink Rays"));

            var gup = System.IO.File.Exists(ShippedDll) ? Read(ShippedDll).MainModule.GetType("TinkersRevived.GupRayItem") : null;
            Check("built plugin has TinkersRevived.GupRayItem", gup != null);
            foreach (var h in new[] { "OnCatalogReady", "OnRuleBook", "OnServerDamageDealt", "OnBodyStartGlobal", "AddContagiousRelationship", "ApplySplitStatCuts" })
                Check($"GupRayItem.{h} catches its own errors", gup?.Methods.FirstOrDefault(m => m.Name == h)?.Body.HasExceptionHandlers == true);
            Check("GupRayItem reapplies copy health in CharacterBody.onBodyStartGlobal",
                gup?.Methods.FirstOrDefault(m => m.Name == "Hook")?.Body.Instructions
                    .Any(i => i.Operand is Cecil.MemberReference mr && mr.Name == "add_onBodyStartGlobal") == true);
            Check("GupRayItem never calls TrueKill", gup?.Methods.Where(m => m.HasBody)
                .SelectMany(m => m.Body.Instructions).All(i => CalledName(i) != "TrueKill") == true);
            Check("GupRayItem detaches copies via MinionOwnership.SetOwner before destroying original",
                gup?.Methods.FirstOrDefault(m => m.Name == "OnServerDamageDealt")?.Body.Instructions
                    .Any(i => CalledName(i) == "SetOwner") == true);
            Check("GupRayItem clamps health after RecalculateStats via CaptureHealthBeforeRecalc prefix",
                gup?.Methods.Any(m => m.Name == "CaptureHealthBeforeRecalc") == true
                && gup?.Methods.FirstOrDefault(m => m.Name == "ApplySplitStatCuts")?.Body.Instructions
                    .Any(i => CalledName(i) == "set_Networkhealth") == true);

            if (!System.IO.File.Exists(RoR2Dll)) { Skip("RoR2.dll not found"); return; }
            var bs = FindType(RoR2Dll, "RoR2.BodySplitter");
            Check("BodySplitter has Perform, count, moneyMultiplier, masterSummon, spawnedBodyVelocity, and CopyItemFilter",
                bs?.Methods.Any(m => m.Name == "Perform") == true
                && bs.Methods.Any(m => m.Name == "CopyItemFilter")
                && bs.Properties.Any(p => p.Name == "count")
                && bs.Fields.Any(f => f.Name == "moneyMultiplier")
                && bs.Fields.Any(f => f.Name == "masterSummon")
                && bs.Fields.Any(f => f.Name == "spawnedBodyVelocity"));
            var cif = bs?.Methods.FirstOrDefault(m => m.Name == "CopyItemFilter");
            Check("BodySplitter.CopyItemFilter checks ItemTier.NoTier (5)",
                cif?.Body.Instructions.Any(i => i.OpCode == Mono.Cecil.Cil.OpCodes.Ldc_I4_5) == true);

            var cs = FindType(RoR2Dll, "RoR2.CombatSquad");
            Check("CombatSquad has ContainsMember and AddMember",
                cs?.Methods.Any(m => m.Name == "ContainsMember") == true
                && cs.Methods.Any(m => m.Name == "AddMember") == true);

            var ic = FindType(RoR2Dll, "RoR2.ItemCatalog");
            var setRel = ic?.Methods.FirstOrDefault(m => m.Name == "SetItemRelationships" && m.Parameters.Count == 1
                && m.Parameters[0].ParameterType.FullName == "RoR2.ItemRelationshipProvider[]");
            Check("ItemCatalog.SetItemRelationships(ItemRelationshipProvider[] newProviders) exists",
                setRel != null && setRel.Parameters[0].Name == "newProviders");
            Check("GlobalEventManager.onServerDamageDealt exists",
                FindType(RoR2Dll, "RoR2.GlobalEventManager")?.Events.Any(e => e.Name == "onServerDamageDealt") == true);
            Check("CharacterMaster.DestroyBody and onStartGlobal exist",
                FindType(RoR2Dll, "RoR2.CharacterMaster")?.Methods.Any(m => m.Name == "DestroyBody") == true
                && FindType(RoR2Dll, "RoR2.CharacterMaster")?.Events.Any(e => e.Name == "onStartGlobal") == true);
            Check("CharacterBody.RecalculateStats and onBodyStartGlobal exist",
                FindType(RoR2Dll, "RoR2.CharacterBody")?.Methods.Any(m => m.Name == "RecalculateStats" && !m.HasParameters) == true
                && FindType(RoR2Dll, "RoR2.CharacterBody")?.Events.Any(e => e.Name == "onBodyStartGlobal") == true);
            Check("DLC1Content.ItemRelationshipTypes.ContagiousItem exists",
                FindType(RoR2Dll, "RoR2.DLC1Content")?.NestedTypes.FirstOrDefault(t => t.Name == "ItemRelationshipTypes")
                    ?.Fields.Any(f => f.Name == "ContagiousItem") == true);
            Check("ItemTier.VoidTier3 is 8", Convert.ToInt32(ConstOf(FindType(RoR2Dll, "RoR2.ItemTier"), "VoidTier3")) == 8);
        }
    }
}
