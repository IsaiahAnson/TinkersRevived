// Stand-ins for the removed-hook work: the game and TinkersSatchel members RemovedHooks reads by name, and small items
// whose Install and Uninstall ItemRebuild reads back from this assembly with Cecil. The Cecil checks in
// RemovedHookTests.cs tie the member names to the real RoR2.dll and TinkersSatchel.dll.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using MonoMod.Cil;
using RoR2;

namespace RoR2
{
    public partial class DamageInfo { public float damage; }

    /// <summary>Game 1.5.1's shape: PerformDamage hands the hits to PerformDamageServer, which deals the damage (a void call
    /// finishing the DamageInfo, then ldloc healthComponent; ldloc damageInfo; TakeDamage per hit, then the on-hit events).</summary>
    public partial class OverlapAttack
    {
        public static int OnHits;

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void PerformDamage(float damage, List<HealthComponent> hitList) => PerformDamageServer(damage, hitList);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void PerformDamageServer(float damage, List<HealthComponent> hitList)
        {
            for (int i = 0; i < hitList.Count; i++)
            {
                var healthComponent = hitList[i];
                if (healthComponent == null) continue;
                var damageInfo = new DamageInfo { damage = damage };
                ModifyDamageInfo(damageInfo);
                healthComponent.TakeDamage(damageInfo);
                OnHits++;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void ModifyDamageInfo(DamageInfo damageInfo) { }

        public static void Hit(float damage, params HealthComponent[] hits) => PerformDamage(damage, new List<HealthComponent>(hits));
    }
}

namespace PatchTest
{
    /// <summary>A PerformDamageServer Timelost Rum's melee step doesn't fit: two TakeDamage calls.</summary>
    public static class OverlapTwoHits
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void PerformDamageServer(HealthComponent victim, DamageInfo damageInfo)
        {
            victim.TakeDamage(damageInfo);
            victim.TakeDamage(damageInfo);
        }

        public static void Hit(HealthComponent victim) => PerformDamageServer(victim, new DamageInfo { damage = 1f });
    }

    /// <summary>A PerformDamageServer whose one TakeDamage call doesn't take two local variables.</summary>
    public static class OverlapArgs
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void PerformDamageServer(HealthComponent victim, float damage) => victim.TakeDamage(new DamageInfo { damage = damage });
    }

    /// <summary>Before game 1.5.1: PerformDamage dealt the damage itself, so TinkersSatchel's own IL hook fits there.</summary>
    public static class OverlapOld
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void PerformDamage(HealthComponent victim, DamageInfo damageInfo) => victim.TakeDamage(damageInfo);
    }
}

namespace EntityStates
{
    public class EntityState
    {
        protected CharacterBody characterBody { get; set; }
        public void SetBody(CharacterBody b) => characterBody = b;
        // Go Faster survivor boosts (GoFasterTests.cs): the game's protected motor, direction and authority properties.
        protected CharacterMotor characterMotor { get; set; }
        protected CharacterDirection characterDirection { get; set; }
        protected bool isAuthority { get; set; } = true;
        public void SetMotor(CharacterMotor m, CharacterDirection d = null) { characterMotor = m; characterDirection = d ?? new CharacterDirection(); }
        public void SetAuthority(bool a) => isAuthority = a;
    }

    public class BaseState : EntityState
    {
        protected float damageStat;
        protected float moveSpeedStat = 7f;
        public void SetDamage(float d) => damageStat = d;
        public float MoveSpeed => moveSpeedStat;
    }

    public class AimThrowableBase : BaseState
    {
        public static Action<AimThrowableBase> During;
        public static bool ThrowNext;
        public int Fired;

        [MethodImpl(MethodImplOptions.NoInlining)]
        protected virtual void FireProjectile()
        {
            Fired++;
            During?.Invoke(this);
            if (ThrowNext) { ThrowNext = false; throw new InvalidOperationException("stand-in failure while firing"); }
        }

        public void Fire() => FireProjectile();
    }
}

namespace EntityStates.Treebot.Weapon
{
    /// <summary>Game 1.5.x: no FireProjectile of its own, the base one fires the flower.</summary>
    public class AimFlower : AimThrowableBase { }
}

namespace EntityStates.Mage.Weapon
{
    public class AimSomethingElse : AimThrowableBase { }
}

namespace ThinkInvisible.TinkersSatchel
{
    public class GoldenGear
    {
        public int Count;
        public int GetCountEffective(CharacterMaster master) => master == null ? 0 : Count;
    }

    public class GoldenGearComponent { public uint cachedMoney; }

    public class Wrangler
    {
        public float baseExtraSpeed { get; private set; } = 0.4f;
        public float stackExtraSpeed { get; private set; } = 0.4f;
    }

    public class WranglerReceiverComponent { public int cachedWranglerCount { get; set; } }

    public class Mug
    {
        public int ignoreStack;
        public readonly List<string> Fires = new List<string>();
        void FireCustomProjectiles(CharacterBody body, float damage, ProcChainMask mask) => Fires.Add($"damage={damage} ignoreStack={ignoreStack}");
    }

    /// <summary>Like TinkersSatchel's: its IL hook on OverlapAttack.PerformDamage puts a step (a lambda on this class, which
    /// RemovedHooks finds through the ldftn) before each melee hit's TakeDamage. The step queues a copy unless ignoreStack is up.</summary>
    public class TimelostRum
    {
        public int ignoreStack;
        public static bool ThrowNext;
        public readonly List<(HealthComponent victim, DamageInfo damageInfo, int takenBefore)> Queued = new List<(HealthComponent, DamageInfo, int)>();

        void OverlapAttack_PerformDamage(ILContext il)
        {
            Func<HealthComponent, DamageInfo, DamageInfo> step = (victim, di) =>
            {
                if (ThrowNext) { ThrowNext = false; throw new InvalidOperationException("stand-in failure in the melee step"); }
                if (ignoreStack == 0) Queued.Add((victim, di, victim.Taken.Count));
                return di;
            };
            GC.KeepAlive(step);
        }
    }

    public class ProjectileExplodeOnDeath { }

    /// <summary>Holds the zone hook in its pre-1.5 shape (void), which the hook guard skips.</summary>
    public class UnstableBomb
    {
        public void MapZone_TryZoneStart(PatchTest.Program.OrigZoneOld orig, MapZone self, object other) => orig(self, other);
    }
}

namespace PatchTest
{
    /// <summary>Stands in for a Collider: its components for RemovedHooks' ComponentOf seam.</summary>
    public sealed class FakeCollider { public readonly Dictionary<Type, object> Components = new Dictionary<Type, object>(); }
}

namespace PatchTest.Hooks
{
    /// <summary>Plays an MMHOOK class that still exists.</summary>
    public static class LiveHooks
    {
        public static event Action<int> OnThing;
        public static event Action OnStatic;
        public static int Count => OnThing?.GetInvocationList().Length ?? 0;
        public static int StaticCount => OnStatic?.GetInvocationList().Length ?? 0;
        public static void Raise(int x) => OnThing?.Invoke(x);
    }

    /// <summary>Plays IL.* hooks: one whose handler no longer fits the game (a refit), and one that fails as it applies.</summary>
    public static class ILHooks
    {
        public static event ILContext.Manipulator Melee;
        public static int MeleeCount => Melee?.GetInvocationList().Length ?? 0;
        public static event ILContext.Manipulator Broken
        {
            add => throw new InvalidOperationException("ILHook failed to apply and was disabled.");
            remove { }
        }
    }

    /// <summary>Plays an MMHOOK class game 1.5.x removed: the rebuild checks hide it from ItemRebuild.FindType.</summary>
    public static class GoneHooks
    {
        public static event Action<int> OnGone;
        public static int Count => OnGone?.GetInvocationList().Length ?? 0;
    }
}

namespace ThinkInvisible.TinkersSatchel
{
    using PatchTest.Hooks;

    /// <summary>Base call plus one live hook and one removed hook, like Golden Gear's Install.</summary>
    public sealed class Rebuildable : Module
    {
        public readonly List<int> Seen = new List<int>();
        public override void Install()
        {
            base.Install();
            LiveHooks.OnThing += LiveHooks_OnThing;
            GoneHooks.OnGone += GoneHooks_OnGone;
        }
        public override void Uninstall()
        {
            base.Uninstall();
            LiveHooks.OnThing -= LiveHooks_OnThing;
            GoneHooks.OnGone -= GoneHooks_OnGone;
        }
        void LiveHooks_OnThing(int x) => Seen.Add(x);
        void GoneHooks_OnGone(int x) { }
    }

    /// <summary>Static handlers (ldnull instead of this) and no base call.</summary>
    public sealed class StaticRebuildable : Module
    {
        public override void Install()
        {
            LiveHooks.OnStatic += StaticLive;
            GoneHooks.OnGone += StaticGone;
        }
        static void StaticLive() { }
        static void StaticGone(int x) { }
    }

    /// <summary>Other code next to the removed hook: left alone.</summary>
    public sealed class NotRebuildable : Module
    {
        public static int Counter;
        public override void Install()
        {
            Counter++;
            GoneHooks.OnGone += Handler;
        }
        void Handler(int x) { }
    }

    /// <summary>A removed hook with no replacement: left alone.</summary>
    public sealed class NoReplacement : Module
    {
        public override void Install() => GoneHooks.OnGone += Other;
        void Other(int x) { }
    }

    /// <summary>Like Timelost Rum's Install on game 1.5.1: a removed hook, an IL hook that still exists but no longer fits (a
    /// refit), one that fails as it applies, then a live hook. Its Uninstall leaves the refit IL hook in, like Rum's.</summary>
    public sealed class RumLike : Module
    {
        public readonly List<int> Seen = new List<int>();
        public override void Install()
        {
            base.Install();
            GoneHooks.OnGone += Gone;
            ILHooks.Melee += Melee_IL;
            ILHooks.Broken += Broken_IL;
            LiveHooks.OnThing += After;
        }
        public override void Uninstall()
        {
            base.Uninstall();
            GoneHooks.OnGone -= Gone;
            LiveHooks.OnThing -= After;
        }
        void Gone(int x) { }
        void Melee_IL(ILContext il) { }
        void Broken_IL(ILContext il) { }
        void After(int x) => Seen.Add(x);
    }

    /// <summary>An item whose only problem is a refit (all its hooks still exist): it is rebuilt too, and its Uninstall,
    /// which has nothing removed, is rebuilt with it so the refit switches off.</summary>
    public sealed class RefitOnly : Module
    {
        public readonly List<int> Seen = new List<int>();
        public override void Install()
        {
            base.Install();
            ILHooks.Melee += Melee_IL;
            LiveHooks.OnThing += After;
        }
        public override void Uninstall()
        {
            base.Uninstall();
            LiveHooks.OnThing -= After;
        }
        void Melee_IL(ILContext il) { }
        void After(int x) => Seen.Add(x);
    }

    /// <summary>Only live hooks: not rebuilt, its own Install runs.</summary>
    public sealed class Untouched : Module
    {
        public int OwnInstalls;
        public override void Install()
        {
            OwnInstalls++;
            LiveHooks.OnThing += Handler;
        }
        void Handler(int x) { }
    }
}
