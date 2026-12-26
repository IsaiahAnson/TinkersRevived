// Stand-ins for the "gaps" mode (GoFasterRexLaunch, DefibHealSources, ClawPurchaseEvent): named like the real game and
// TinkersSatchel types, with only the shape the patch relies on. GapTests.cs ties each shape to the real DLLs with Cecil.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using EntityStates;
using PatchTest;

namespace EntityStates.Treebot.Weapon
{
    public class FireSonicBoom : EntityState
    {
        public float airKnockbackDistance = 8f, groundKnockbackDistance = 0f;
    }

    public class FirePlantSonicBoom : FireSonicBoom { }
}

namespace EntityStates.Drone.Command
{
    public class CommandHealNovaPulse : EntityState
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void FixedUpdate() => HealSpy.Heal("nova");
    }
}

namespace RoR2
{
    public class MinionHealOwnerOnDamageDealt
    {
        private CharacterBody characterBody;
        public MinionHealOwnerOnDamageDealt(CharacterBody body) { characterBody = body; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void HealMasterServer(float healFraction) => HealSpy.Heal("minion");
    }

    public class NamelessHealthBarController
    {
        private CharacterBody characterBody;
        public NamelessHealthBarController(CharacterBody body) { characterBody = body; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void ProcessDeathServer(DamageReport damageReport) => HealSpy.Heal("nameless");
        public void Death() => ProcessDeathServer(new DamageReport());
    }

    public class Interactor { public CharacterBody Body; }

    public class VendingMachineBehavior
    {
        public readonly List<CharacterBody> Nearby = new List<CharacterBody>();

        // Game 1.5.1: one soda to the buyer, then one to each of the nearby bodies picked, each sent through OrbManager.AddOrb.
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Vend(Interactor activator)
        {
            Orbs.OrbManager.AddOrb(new Orbs.VendingMachineOrb { Target = activator.Body });
            foreach (var b in Nearby) Orbs.OrbManager.AddOrb(new Orbs.VendingMachineOrb { Target = b });
        }
    }

    public class CostTypeDef
    {
        public class PayCostContext { public int cost; public Interactor activator; }
        public class PayCostResults { public int taken; }
    }

    public class PurchaseEvent
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Invoke(Interactor activator) => PurchaseLog.Calls.Add("purchase");
    }

    public class DetailedPurchaseEvent
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Invoke(CostTypeDef.PayCostContext context, CostTypeDef.PayCostResults results)
        {
            PurchaseLog.Calls.Add("chest");
            PurchaseLog.ChestContext = context;
            PurchaseLog.ChestResults = results;
        }
    }

    public partial class PurchaseInteraction
    {
        public int cost = 25;
        public PurchaseEvent onPurchase = new PurchaseEvent();
        public DetailedPurchaseEvent onDetailedPurchaseServer = new DetailedPurchaseEvent();
        public Interactor lastActivator;
        public static event Action<CostTypeDef.PayCostContext, CostTypeDef.PayCostResults> onPurchaseGlobalServer;
        public static void ClearGlobal() => onPurchaseGlobalServer = null;

        // Game 1.5.1's own purchase, for the comparison: the global event runs right after the chest's two.
        public void OnInteractionBegin(Interactor activator)
        {
            var context = new CostTypeDef.PayCostContext();
            context.cost = cost;
            context.activator = activator;
            var results = new CostTypeDef.PayCostResults();
            results.taken = context.cost;
            onPurchase.Invoke(activator);
            onDetailedPurchaseServer.Invoke(context, results);
            onPurchaseGlobalServer?.Invoke(context, results);
            lastActivator = activator;
        }
    }

    public partial class EquipmentSlot
    {
        public Interactor Activator;
        public PurchaseInteraction Target;
    }
}

namespace RoR2.Orbs
{
    public class Orb
    {
        public virtual void Begin() { }
        public virtual void OnArrival() { }
    }

    public class VendingMachineOrb : Orb
    {
        public CharacterBody Target;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void Begin() => HealSpy.Begun++;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void OnArrival() => HealSpy.Heal("soda");
    }

    public static class OrbManager
    {
        public static readonly List<Orb> Traveling = new List<Orb>();
        // Game 1.5.1: AddOrb -> AddOrbWork, which calls orb.Begin() before the orb travels.
        public static void AddOrb(Orb orb) { orb.Begin(); Traveling.Add(orb); }
        public static void ArriveAll()
        {
            var all = Traveling.ToArray();
            Traveling.Clear();
            foreach (var o in all) o.OnArrival();
        }
    }
}

namespace ThinkInvisible.TinkersSatchel
{
    using EntityStates.Treebot.Weapon;
    using RoR2;

    public abstract class Item<T> where T : Item<T>
    {
        public static T instance { get; set; }
    }

    public class Defib : Item<Defib>
    {
        public Stack<CharacterBody> healingSourceStack = new Stack<CharacterBody>();
    }

    public abstract class Module<T> where T : Module<T>
    {
        public static T instance { get; set; }
    }

    /// <summary>TinkersSatchel's Bulwark Drone module with its broken prefab not set, as when the drone is off.</summary>
    public class BulwarkDrone : Module<BulwarkDrone>
    {
        public UnityEngine.GameObject bulwarkDroneInteractablePrefab { get; private set; }
    }

    /// <summary>TinkersSatchel 6.0.1's Go-Faster Stripes: the REX hook (same statements as FireSonicBoom_OnEnter), the
    /// handled-skill list, and the Ice Wall hook (orig, then the teleport, counted here).</summary>
    public class GoFaster : Item<GoFaster>
    {
        public delegate void orig_OnEnter(FireSonicBoom self);
        public delegate void orig_OnExit(EntityStates.Mage.Weapon.PrepWall self);
        public List<RoR2.Skills.SkillDef> handledSkillDefs = new List<RoR2.Skills.SkillDef>();
        public int Teleports;
        public float buffFrac { get; set; } = 1f;
        public float treebotSonicBoomFrac { get; set; } = 1f;
        public float treebotSonicBoom2Frac { get; set; } = 1f;
        public int Stacks;

        public int GetCountEffective(CharacterBody body) => Stacks;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void FireSonicBoom_OnEnter(orig_OnEnter orig, FireSonicBoom self)
        {
            int countEffective = GetCountEffective(null);
            if (countEffective > 0)
            {
                float num = 1f + buffFrac * ((self is FirePlantSonicBoom) ? treebotSonicBoom2Frac : treebotSonicBoomFrac) * (float)countEffective;
                self.airKnockbackDistance *= num;
                self.groundKnockbackDistance *= num;
            }
            orig(self);
        }

        public void Enter(FireSonicBoom state) => FireSonicBoom_OnEnter(s => { }, state);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void PrepWall_OnExit(orig_OnExit orig, EntityStates.Mage.Weapon.PrepWall self)
        {
            orig(self);
            if (GetCountEffective(null) > 0) Teleports++;
        }

        public void Exit(EntityStates.Mage.Weapon.PrepWall state) => PrepWall_OnExit(s => s.Exits++, state);
    }

    /// <summary>TinkersSatchel 6.0.1's Lemurian's Claw purchase (MonkeysPaw.PerformEquipmentAction), same event calls.</summary>
    public class MonkeysPaw
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public bool PerformEquipmentAction(EquipmentSlot slot)
        {
            var purch = slot.Target;
            var context = new CostTypeDef.PayCostContext();
            context.cost = purch.cost / 2;
            context.activator = slot.Activator;
            var results = new CostTypeDef.PayCostResults();
            results.taken = context.cost;
            purch.onPurchase.Invoke(slot.Activator);
            purch.onDetailedPurchaseServer.Invoke(context, results);
            purch.lastActivator = slot.Activator;
            PurchaseLog.Calls.Add("opened");
            return true;
        }
    }
}

namespace PatchTest
{
    using RoR2;
    using ThinkInvisible.TinkersSatchel;

    /// <summary>Methods for the Defib site rollback check: a site patches one, then a later step fails.</summary>
    public class SiteTarget
    {
        [MethodImpl(MethodImplOptions.NoInlining)] public void First() { }
        [MethodImpl(MethodImplOptions.NoInlining)] public void Second() { }
        public static bool Fail() => throw new InvalidOperationException("site step failed");
    }

    /// <summary>Stands in for HealthComponent.Heal: records the body on top of Defib's stack when a heal lands.</summary>
    public static class HealSpy
    {
        public static readonly List<(string what, CharacterBody source)> Heals = new List<(string, CharacterBody)>();
        public static Action During;
        public static bool ThrowNext;
        public static int Begun;

        public static void Heal(string what)
        {
            var s = Defib.instance?.healingSourceStack;
            Heals.Add((what, s != null && s.Count > 0 ? s.Peek() : null));
            During?.Invoke();
            if (ThrowNext) { ThrowNext = false; throw new InvalidOperationException("stand-in failure inside a heal"); }
        }
    }

    public static class PurchaseLog
    {
        public static readonly List<string> Calls = new List<string>();
        public static object ChestContext, ChestResults;
    }
}
