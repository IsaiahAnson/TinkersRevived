// Stand-ins for the removed-hook work: the game and TinkersSatchel members RemovedHooks reads by name, and small items
// whose Install and Uninstall ItemRebuild reads back from this assembly with Cecil. The Cecil checks in
// RemovedHookTests.cs tie the member names to the real RoR2.dll and TinkersSatchel.dll.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RoR2;

namespace EntityStates
{
    public class EntityState
    {
        protected CharacterBody characterBody { get; set; }
        public void SetBody(CharacterBody b) => characterBody = b;
    }

    public class BaseState : EntityState
    {
        protected float damageStat;
        public void SetDamage(float d) => damageStat = d;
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

    public class TimelostRum { public int ignoreStack; }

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
