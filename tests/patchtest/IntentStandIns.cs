// Stand-ins for mode "intent" (IntentTests.cs): #26 Nautilus Protocol's detonation and #27 Pinball Wizard on Phase Round,
// shaped like TinkersSatchel 6.0.1 and game 1.5.1. Where the game holds a GameObject these hold a plain object, because
// the harness can't make Unity objects; the Cecil checks in IntentTests.cs tie every name and type to the real DLLs.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RoR2;
using UnityEngine;
using UnityEngine.Events;

namespace RoR2
{
    [Flags]
    public enum DamageTypeExtended : uint { Generic = 0u, Taunt = 8u, BypassDamageCalculations = 0x40000u }

    public enum DamageColorIndex { Default, Bleed, Heal, Item }

    public struct DamageTypeCombo
    {
        public uint damageType;
        public DamageTypeExtended damageTypeExtended;
    }

    public partial class DamageInfo { public DamageTypeCombo damageType; }

    public partial class HealthComponent { public float fullCombinedHealth { get; set; } = 100f; }

    /// <summary>The OverlapAttack fields the Phase Round bullet copies (the rest of this stand-in is in RemovedHookStandIns.cs).</summary>
    public partial class OverlapAttack
    {
        public object attacker, inflictor;
        public float damage = 1f, procCoefficient = 1f;
        public bool isCrit;
        public ProcChainMask procChainMask;
        public DamageTypeCombo damageType;
        public DamageColorIndex damageColorIndex;
    }

    /// <summary>Game 1.5.1's BulletAttack: the fields Pinball's bullet hook and the game's hit callback read, and
    /// ProcessHitList, which here records each call. In the game it works through the hits it is given (none, for the
    /// Phase Round bullet), and Pinball's hook on it then bounces from endPosition.</summary>
    public class BulletAttack
    {
        public class BulletHit { }
        public enum FalloffModel { None, DefaultBullet, Buckshot }

        public object owner, weapon, hitEffectPrefab, tracerEffectPrefab;
        public float damage = 1f, procCoefficient = 1f, maxDistance = 200f;
        public bool isCrit;
        public ProcChainMask procChainMask;
        public DamageTypeCombo damageType;
        public DamageColorIndex damageColorIndex;
        public FalloffModel falloffModel = FalloffModel.DefaultBullet;
        public Vector3 origin;
        public Vector3 aimVector { get; set; }

        public static readonly List<(BulletAttack bullet, int hits, Vector3 end, int ignored)> Processed = new List<(BulletAttack, int, Vector3, int)>();
        public static bool Throw;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private GameObject ProcessHitList(List<BulletHit> hits, ref Vector3 endPosition, List<GameObject> ignoreList)
        {
            if (Throw) throw new InvalidOperationException("stand-in failure");
            Processed.Add((this, hits.Count, endPosition, ignoreList.Count));
            return null;
        }
    }
}

namespace RoR2.Projectile
{
    /// <summary>Game 1.5.1's piercing projectile: Start makes its OverlapAttack (here: takes Template), and each successful
    /// hit on the host raises onServerHit (here: Hit() runs the listeners the patch added through its Listen seam).</summary>
    public class ProjectileOverlapAttack
    {
        public object impactEffect;
        public UnityEvent onServerHit;
        private OverlapAttack attack;

        public string Name = "FMJRamping(Clone)";
        public Vector3 Position, Forward;
        public OverlapAttack Template = new OverlapAttack();
        public readonly List<Action> Listeners = new List<Action>();
        public OverlapAttack Attack => attack;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void Start() { attack = Template; }

        public void Begin() => Start();
        public void Hit() { foreach (var l in Listeners.ToList()) l(); }
    }
}

namespace ThinkInvisible.TinkersSatchel
{
    /// <summary>TinkersSatchel 6.0.1's detonation, statement for statement: half the drone's full health, a self-hit of that
    /// half x 2 with damage type 66, then the blast for half x detDamage (recorded here).</summary>
    public class NautilusTrackerComponent
    {
        public CharacterBody body;
        public float detCooldown;
        public readonly List<float> Blasts = new List<float>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Detonate()
        {
            if (detCooldown > 0f) return;
            detCooldown = 5f;
            float num = body.healthComponent.fullCombinedHealth / 2f;
            body.healthComponent.TakeDamage(new DamageInfo
            {
                damage = num * 2f,
                damageType = new DamageTypeCombo { damageType = 66u },
            });
            Blasts.Add(num * 1f);
        }
    }

    /// <summary>TinkersSatchel 6.0.1's Pinball Wizard: the melee hook's "already rolled" set, the projectile blacklist (names
    /// with "(Clone)") and the item count.</summary>
    public class Pinball : Item<Pinball>
    {
        private readonly HashSet<WeakReference<OverlapAttack>> firedAttacks = new HashSet<WeakReference<OverlapAttack>>();
        public HashSet<string> projectileNameBlacklist { get; private set; } = new HashSet<string>();
        public int Stacks;

        public int GetCountEffective(CharacterBody body) => Stacks;
        public bool Rolled(OverlapAttack a) => firedAttacks.Any(r => r.TryGetTarget(out var t) && t == a);
        public int RolledCount => firedAttacks.Count;
    }
}
