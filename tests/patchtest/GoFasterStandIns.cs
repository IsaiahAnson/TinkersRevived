// Stand-ins for the "gofaster" mode (GoFasterBoosts, IceWallLaunchPad): named like the real game types, with only the
// shape the patch relies on. GoFasterTests.cs ties each shape to the real DLLs with Cecil. The GoFaster item itself is in
// GapStandIns.cs (the REX change uses it too).
using System.Collections.Generic;
using System.Linq;
using EntityStates;

namespace RoR2.Skills
{
    public class SkillDef
    {
        public string name;
        public override string ToString() => name;
    }

    /// <summary>Game 1.5.1: FindSkillIndex looks a name up in a table keyed by each SkillDef's object name.</summary>
    public static class SkillCatalog
    {
        static readonly List<SkillDef> defs = new List<SkillDef>();
        public static SkillDef Add(string name)
        {
            var d = new SkillDef { name = name };
            defs.Add(d);
            return d;
        }
        public static void Remove(string name) => defs.RemoveAll(d => d.name == name);
        public static SkillDef Named(string name) => defs.FirstOrDefault(d => d.name == name);
        public static int FindSkillIndex(string skillDefName) => defs.FindIndex(d => d.name == skillDefName);
        public static SkillDef GetSkillDef(int skillDefIndex) => skillDefIndex >= 0 && skillDefIndex < defs.Count ? defs[skillDefIndex] : null;
    }
}

namespace EntityStates.Mage.Weapon
{
    /// <summary>Artificer's Ice Wall aim state; Exits counts the game's own OnExit.</summary>
    public class PrepWall : EntityState
    {
        public static UnityEngine.GameObject projectilePrefab;
        public int Exits;
    }
}

namespace RoR2
{
    using System;
    using UnityEngine;

    public partial class BuffDef
    {
        public Sprite iconSprite;
        public Color buffColor = new Color(1f, 1f, 1f, 1f);
    }

    public static class DLC3Content
    {
        public static class Buffs
        {
            public static BuffDef DrifterFallProtection = new BuffDef();
        }
    }

    public partial class CharacterMotor
    {
        public Vector3 velocity, rootMotion;
        public bool disableAirControlUntilCollision;
    }

    public class CharacterDirection { }

    /// <summary>Game 1.5.1: FindProjectileIndex looks a prefab name up.</summary>
    public static class ProjectileCatalog
    {
        public static int FindProjectileIndex(string projectileName) => projectileName == "RailgunnerMine" ? 7 : -1;
    }

    /// <summary>Game 1.5.1's blast: HandleHits hands each hit's info (by ref) to the per-hit callback, then deals it.</summary>
    public class BlastAttack
    {
        public struct HitPoint { }

        public struct BlastAttackDamageInfo
        {
            public object attacker;
            public Vector3 force;
            public HealthComponent hitHealthComponent;
        }

        public delegate void ModifyBlastInfoCallback(ref BlastAttackDamageInfo blastInfo, HitPoint hitPoint);
        public ModifyBlastInfoCallback modifyOutgoingBlastInfoCallback;
        public object attacker;
        public System.Collections.Generic.List<HealthComponent> Targets = new System.Collections.Generic.List<HealthComponent>();
        public static readonly System.Collections.Generic.List<(HealthComponent hit, Vector3 force)> Dealt = new System.Collections.Generic.List<(HealthComponent, Vector3)>();

        public void Fire()
        {
            foreach (var t in Targets)
            {
                var info = new BlastAttackDamageInfo { attacker = attacker, hitHealthComponent = t, force = new Vector3(0f, 200f, 4000f) };
                modifyOutgoingBlastInfoCallback?.Invoke(ref info, default(HitPoint));
                Dealt.Add((t, info.force));
            }
        }
    }

    public class Rigidbody
    {
        public Vector3 velocity { get; set; }
    }

    /// <summary>Seeker's vehicles: each override calls the base, which sets the speeds and the rigidbody's velocity.</summary>
    public class SojournVehicleBase
    {
        protected float startingSpeed, trueEndSpeed, currentSpeed;
        protected Rigidbody vehicleRigidbody = new Rigidbody();
        protected CharacterBody characterBody;
        public CharacterBody Passenger;

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        protected virtual void OnPassengerEnter(object passenger)
        {
            characterBody = Passenger;
            startingSpeed = 7f + 20f;
            trueEndSpeed = 0.5f * 7f + 40f;
            currentSpeed = startingSpeed;
            vehicleRigidbody.velocity = new Vector3(0f, 0f, 1f) * currentSpeed;
        }

        public void Enter() => OnPassengerEnter(null);
        public float Start => startingSpeed;
        public float End => trueEndSpeed;
        public float Current => currentSpeed;
        public Vector3 Velocity => vehicleRigidbody.velocity;
    }

    public class SojournVehicle : SojournVehicleBase
    {
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        protected override void OnPassengerEnter(object passenger) => base.OnPassengerEnter(passenger);
    }

    public class ReprieveVehicle : SojournVehicleBase
    {
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        protected override void OnPassengerEnter(object passenger)
        {
            base.OnPassengerEnter(passenger);
            startingSpeed = 7f * 2.5f;
            currentSpeed = startingSpeed;
            vehicleRigidbody.velocity = new Vector3(0f, 0f, 1f) * currentSpeed;
        }
    }
}

namespace RoR2.Projectile
{
    using System;

    public class ProjectileController
    {
        public int catalogIndex = -1;
    }

    /// <summary>Game 1.5.1: PerformDamage builds the blast, runs OnModifyBlastAttack on it, then fires it.</summary>
    public class ProjectileExplosion
    {
        protected ProjectileController projectileController = new ProjectileController();
        public Action<BlastAttack> OnModifyBlastAttack;
        public object Owner;
        public System.Collections.Generic.List<HealthComponent> Targets = new System.Collections.Generic.List<HealthComponent>();

        public void SetIndex(int index) => projectileController.catalogIndex = index;

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        protected virtual void PerformDamage()
        {
            var blast = new BlastAttack { attacker = Owner, Targets = Targets };
            OnModifyBlastAttack?.Invoke(blast);
            blast.Fire();
        }

        public void Detonate() => PerformDamage();
    }
}

namespace EntityStates
{
    public class BasicMeleeAttack : BaseState
    {
        protected float hitPauseTimer;
        protected bool authorityInHitPause => hitPauseTimer > 0f;
        public void SetHitPause(float t) => hitPauseTimer = t;
    }
}

// The skills' states: each keeps the game's own lines for the value the boost changes (decompiled from 1.5.1).
namespace EntityStates.VoidSurvivor
{
    using System.Runtime.CompilerServices;
    using UnityEngine;

    public class VoidBlinkBase : BaseState
    {
        public class VoidBlinkUp : VoidBlinkBase { }
        public class VoidBlinkDown : VoidBlinkBase { }

        public float speedCoefficient = 25f;
        [MethodImpl(MethodImplOptions.NoInlining)] public void OnEnter() { }
        // GetVelocity: (direction) x speedCoefficient x moveSpeedStat, set each tick on the player's own PC.
        public Vector3 GetVelocity() => new Vector3(0f, 0.2f, 1f) * speedCoefficient * moveSpeedStat;
    }
}

namespace EntityStates.Chef
{
    using System.Runtime.CompilerServices;
    using UnityEngine;

    public class RolyPoly : BaseState
    {
        public float speedMultiplier = 1f, speedMultiplierLvlUp = 0.33f;
        public int Gear;
        private float speedMultiplierTemp;
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void StartRolyPoly()
        {
            speedMultiplierTemp = speedMultiplier;
            speedMultiplierTemp += speedMultiplierLvlUp * (float)(Gear + 1);
        }
        public void Start() => StartRolyPoly();
        public float Speed => moveSpeedStat * speedMultiplierTemp;
    }

    public class OilSpillBase : BaseState
    {
        public static float upwardVelocity = 20f, extraUpwardVelocity = 30f, forwardVelocity = 4.5f, forwardVelocityBoost = 3f;
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void PerformBounce(Vector3 aimVector, bool executedSuperJump = true)
        {
            if (isAuthority && characterMotor != null)
            {
                characterMotor.velocity = Vector3.zero;
                float up = executedSuperJump ? extraUpwardVelocity : upwardVelocity;
                characterMotor.velocity = Vector3.up * up + new Vector3(0.6f, 0f, 0.8f) * (executedSuperJump ? forwardVelocityBoost : forwardVelocity) * moveSpeedStat;
            }
        }
        public void Bounce(bool super) => PerformBounce(Vector3.forward, super);
    }
}

namespace EntityStates.FalseSon
{
    using System.Runtime.CompilerServices;
    using UnityEngine;

    public class StepBrothers : BaseState
    {
        public static float speedCoefficient = 15f;
        [MethodImpl(MethodImplOptions.NoInlining)] public void OnEnter() { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void FixedUpdate() => characterMotor.rootMotion += new Vector3(1f, 0f, 0f) * moveSpeedStat * speedCoefficient * 0.02f;
    }

    public class MeridiansWillAim : BaseState
    {
        public float maxDistanceForIndicator = 35f, speedModifier = 2.5f;
        public float Range;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void OnEnter()
        {
            maxDistanceForIndicator += speedModifier * moveSpeedStat;
            Range = maxDistanceForIndicator;
        }
    }
}

namespace EntityStates.Drifter
{
    using System.Runtime.CompilerServices;
    using UnityEngine;

    public class Repossess : BaseState
    {
        public static float aimVelocity = 5.5f, upwardVelocity = 2f, forwardVelocity = 5.5f;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void OnEnter()
        {
            if (isAuthority) characterMotor.velocity = new Vector3(0.6f, 0f, 0.8f) * aimVelocity * moveSpeedStat + Vector3.up * upwardVelocity;
        }
    }

    public class TornadoSlam : BasicMeleeAttack
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void FixedUpdate()
        {
            if (isAuthority && !authorityInHitPause && characterDirection != null && characterMotor != null && !characterMotor.disableAirControlUntilCollision)
                characterMotor.rootMotion = new Vector3(1f, 0f, 0f) * (moveSpeedStat + 7.5f) * 0.02f;
        }
    }
}

namespace EntityStates.DroneTech
{
    using System.Runtime.CompilerServices;
    using UnityEngine;

    public class DroneLeap : BaseState
    {
        public float aimVelocity = 2f, upwardVelocity = 9f, forwardVelocity = 9f;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void OnEnter()
        {
            if (isAuthority) characterMotor.velocity = new Vector3(0f, 0f, 1f) * aimVelocity * moveSpeedStat + Vector3.up * upwardVelocity + new Vector3(0f, 0f, 1f) * forwardVelocity;
        }
    }

    /// <summary>Only overrides BeginCarryAuthority in the game, so it runs DroneLeap's OnEnter.</summary>
    public class DroneLeapRepeat : DroneLeap { }

    public class DroneCarry : BaseState
    {
        public float movementSpeedMultiplier = 1.7f;
        public float WalkSpeedPenalty;
        [MethodImpl(MethodImplOptions.NoInlining)] public void OnEnter() => WalkSpeedPenalty = movementSpeedMultiplier;
    }

    public class DroneCarryRepeat : DroneCarry { }
}
