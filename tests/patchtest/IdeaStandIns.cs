// Stand-ins for the "ideas" mode (IdeaTests.cs): the Optional ideas section. The game's types are shaped like 1.5.1 and
// TinkersSatchel's like 6.0.1, keeping only what the four changes read; the Cecil checks in IdeaTests.cs tie them to the
// real DLLs. Unity objects can't be made without the game, so the fields that hold GameObjects or Transforms there hold
// plain objects here, compared by reference the same way.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace RoR2
{
    // ---------- #36 Recombobulator stage price ----------

    public partial class Run
    {
        public float difficultyCoefficient = 1f;
        // Game 1.5.1: the one-parameter price uses the current difficulty; the two-parameter one is (int)(base x coef^1.25).
        public int GetDifficultyScaledCost(int baseCost) => GetDifficultyScaledCost(baseCost, difficultyCoefficient);
        public int GetDifficultyScaledCost(int baseCost, float difficultyCoefficient) => (int)(baseCost * (float)Math.Pow(difficultyCoefficient, 1.25));
    }

    public class Stage
    {
        public static Stage instance { get; set; }
        /// <summary>Set from the run's difficulty when the stage starts (0 before that).</summary>
        public float entryDifficultyCoefficient { get; set; }
    }

    public partial class PurchaseInteraction
    {
        public int Networkcost { get => cost; set => cost = value; }
    }

    public class MultiShopController
    {
        public int baseCost = 25;
#pragma warning disable CS0414
        UnityEngine.GameObject[] terminalGameObjects = new UnityEngine.GameObject[0];
#pragma warning restore CS0414
        /// <summary>The terminals' purchase components (what the TerminalsOf seam hands back here).</summary>
        public readonly List<PurchaseInteraction> Terminals = new List<PurchaseInteraction>();
        /// <summary>Components on the multishop's GameObject (the FlagOf seam reads it).</summary>
        public readonly Dictionary<Type, object> Components = new Dictionary<Type, object>();
        public int Networkcost { get; set; }

        // Game 1.5.1 (host): the multishop and each terminal get the base cost at the run's current difficulty.
        [MethodImpl(MethodImplOptions.NoInlining)]
        void Start()
        {
            if (Run.instance == null) return;
            Networkcost = Run.instance.GetDifficultyScaledCost(baseCost);
            foreach (var t in Terminals) t.Networkcost = Networkcost;
        }

        public void Begin() => Start();
    }

    // ---------- #38 Speedispenser top-up ----------

    public enum Interactability { Disabled, ConditionsNotMet, Available }

    public enum BuffIndex { None = -1 }

    public partial class BuffDef
    {
        public BuffIndex buffIndex { get; set; } = BuffIndex.None;
    }

    public partial class CharacterBody
    {
        public class TimedBuff
        {
            public BuffIndex buffIndex;
            public float timer, totalDuration;
        }

        // Host only in the game: another player's PC has the list but nothing in it.
        readonly List<TimedBuff> timedBuffs = new List<TimedBuff>();
        public int TimedAdds;

        /// <summary>Game 1.5.1 for a buff that doesn't stack: a new timed entry, or the timer raised to the duration if lower.</summary>
        public void AddTimedBuff(BuffDef buffDef, float duration)
        {
            TimedAdds++;
            var had = Timed(buffDef);
            if (had != null)
            {
                if (had.timer < duration) had.timer = had.totalDuration = duration;
                return;
            }
            timedBuffs.Add(new TimedBuff { buffIndex = buffDef.buffIndex, timer = duration, totalDuration = duration });
            AddBuff(buffDef);
        }

        public TimedBuff Timed(BuffDef buffDef) => timedBuffs.Find(t => t.buffIndex == buffDef.buffIndex);
        public void ForgetTimed() => timedBuffs.Clear();

        // #40 and #35.
        public CharacterMotor characterMotor { get; set; }
        public UnityEngine.Vector3 corePosition { get; set; }
        public UnityEngine.Vector3 footPosition { get; set; }
    }

    public class GenericEnergyComponent
    {
        public float energy { get; set; }
        public bool TakeEnergy(float amount)
        {
            if (energy < amount) return false;
            energy -= amount;
            return true;
        }
    }

    // ---------- #40 Anti-Air death quotes ----------

    public partial class DamageReport { public CharacterBody victimBody; }

    public partial class CharacterMotor
    {
        public bool Grounded;
        public static bool ThrowGrounded;
        public bool isGrounded => ThrowGrounded ? throw new InvalidOperationException("stand-in failure") : Grounded;
    }

    public class PlayerCharacterMasterController
    {
        public string finalMessageTokenServer { get; set; }
    }

    public class NetworkUser
    {
        public PlayerCharacterMasterController masterController { get; set; } = new PlayerCharacterMasterController();
    }

    public abstract class ChatMessageBase { }

    public class SubjectChatMessage : ChatMessageBase { public string baseToken; }

    public static class Chat
    {
        public class SubjectFormatChatMessage : SubjectChatMessage { }
        public class PlayerDeathChatMessage : SubjectFormatChatMessage { }
        public class OtherMessage : SubjectChatMessage { }

        public static readonly List<ChatMessageBase> Sent = new List<ChatMessageBase>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void SendBroadcastChat(ChatMessageBase message) => Sent.Add(message);

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void SendBroadcastChat(ChatMessageBase message, int channelIndex) => Sent.Add(message);
    }

    public class GlobalEventManager
    {
        /// <summary>The quote the game picks for the next death (it picks a random PLAYER_DEATH_QUOTE_n or a special one).</summary>
        public static string Picks = "PLAYER_DEATH_QUOTE_7";

        // Game 1.5.1: pick the quote, put it on the game-over screen, then announce it.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void OnPlayerCharacterDeath(DamageReport damageReport, NetworkUser victimNetworkUser)
        {
            var token = Picks;
            victimNetworkUser.masterController.finalMessageTokenServer = token;
            Chat.SendBroadcastChat(new Chat.PlayerDeathChatMessage { baseToken = token });
        }

        public static void Die(DamageReport report, NetworkUser user) => OnPlayerCharacterDeath(report, user);
    }

    public partial class Language
    {
        public string Name;
        public readonly Dictionary<string, string> Strings = new Dictionary<string, string>();
        public static int Sets;
        public static Language english { get; set; }
        public static Language currentLanguage { get; set; }
        public static event Action onCurrentLanguageChanged;
        public static void RaiseChanged() => onCurrentLanguageChanged?.Invoke();
        public void SetStringByToken(string token, string localizedString)
        {
            Sets++;
            Strings[token] = localizedString;
        }
    }

    // ---------- #35 Cardboard Box preview ----------

    public partial class EquipmentSlot
    {
#pragma warning disable CS0649
        bool hasEffectiveAuthority;
#pragma warning restore CS0649
        readonly Indicator targetIndicator = new Indicator();
        public CharacterBody characterBody { get; set; }
        public bool Authority { set => hasEffectiveAuthority = value; }
        public Indicator TheIndicator => targetIndicator;
    }

    public class Indicator
    {
        public object targetTransform;
        public bool active { get; set; }
        public object visualizerPrefab { get; set; }
    }

    public class ModelLocator
    {
        public object modelTransform { get; set; }
    }
}

namespace EntityStates.CaptainSupplyDrop
{
    using RoR2;

    public class BaseCaptainSupplyDropState
    {
        protected GenericEnergyComponent energyComponent;
    }

    public class BaseMainState : BaseCaptainSupplyDropState
    {
        public virtual Interactability GetInteractability(Interactor activator) => Interactability.Disabled;
        public virtual string GetContextString(Interactor activator) => "";
        public virtual void OnInteractionBegin(Interactor activator) { }
    }
}

namespace ThinkInvisible.TinkersSatchel
{
    using EntityStates.CaptainSupplyDrop;
    using RoR2;

    // ---------- #36 ----------

    public class RecombobulatorFlag { }

    public class Recombobulator
    {
        public PurchaseInteraction Spawned;
        public MultiShopController SpawnedShop;

        // 6.0.1, after the reroll spawns the new interactable: a money one is priced at the run's current difficulty, and
        // the new object (a multishop's terminals too) gets the flag. The multishop itself is priced later, in its Start.
        [MethodImpl(MethodImplOptions.NoInlining)]
        protected bool PerformEquipmentAction(EquipmentSlot slot)
        {
            if (Spawned != null) Spawned.Networkcost = Run.instance.GetDifficultyScaledCost(Spawned.cost);
            if (SpawnedShop != null) SpawnedShop.Components[typeof(RecombobulatorFlag)] = new RecombobulatorFlag();
            return true;
        }

        public bool Reroll() => PerformEquipmentAction(null);
    }

    // ---------- #38 ----------

    public class EngiUtilitySpeedispenser : Module<EngiUtilitySpeedispenser>
    {
        public BuffDef speedBuff { get; set; }

        /// <summary>6.0.1's dispenser, statement for statement (the body comes from the interactor's GameObject there).</summary>
        public class DispenserMainState : BaseMainState
        {
            public GenericEnergyComponent Energy { get => energyComponent; set => energyComponent = value; }

            [MethodImpl(MethodImplOptions.NoInlining)]
            public override string GetContextString(Interactor activator)
            {
                if (GetInteractability(activator) == Interactability.ConditionsNotMet)
                {
                    if (energyComponent.energy < 1f) return "Charging";
                    return "Can't take speed boost\n(Don't be greedy!)";
                }
                return "Take speed boost";
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            public override Interactability GetInteractability(Interactor activator)
            {
                var component = activator?.Body;
                if (component != null)
                {
                    if (!(energyComponent.energy < 1f) && !component.HasBuff(Module<EngiUtilitySpeedispenser>.instance.speedBuff))
                        return Interactability.Available;
                    return Interactability.ConditionsNotMet;
                }
                return Interactability.Disabled;
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            public override void OnInteractionBegin(Interactor activator)
            {
                var component = activator?.Body;
                if (component != null)
                {
                    energyComponent.TakeEnergy(1f);
                    component.AddTimedBuff(Module<EngiUtilitySpeedispenser>.instance.speedBuff, 15f);
                }
            }
        }
    }

    // ---------- #40 ----------

    public class AntiAir : PatchTest.Artifact<AntiAir> { }

    // ---------- #35 ----------

    public partial class PackBox
    {
        // GameObjects in TinkersSatchel; plain objects here, compared by reference as the patch compares them.
        readonly object placeIndicatorPrefab = new object(), placeIndicatorBadPrefab = new object(), packIndicatorPrefab = new object();
        public static bool CanPlace = true, HitGround = true;
        public static object Nearest;
        public object Good => placeIndicatorPrefab;
        public object Bad => placeIndicatorBadPrefab;

        // 6.0.1 while the box can be used: the game's own target update isn't called. Holding something, the indicator
        // follows the ground target (ok or bad arrow) when the aim hits ground; empty, it points at the nearest boxable.
        [MethodImpl(MethodImplOptions.NoInlining)]
        void EquipmentSlot_UpdateTargets(object orig, EquipmentSlot self, int targetingEquipmentIndex, bool userShouldAnticipateTarget)
        {
            var indicator = self.TheIndicator;
            indicator.targetTransform = null;
            var tracker = self.characterBody.Components.TryGetValue(typeof(PackBoxTracker), out var t) ? (PackBoxTracker)t : null;
            if (tracker == null) self.characterBody.Components[typeof(PackBoxTracker)] = tracker = new PackBoxTracker();
            if (tracker.packedObject != null)
            {
                if (CanPlace || HitGround)
                {
                    indicator.visualizerPrefab = CanPlace ? placeIndicatorPrefab : placeIndicatorBadPrefab;
                    indicator.targetTransform = tracker.groundTarget;
                }
            }
            else
            {
                indicator.visualizerPrefab = packIndicatorPrefab;
                indicator.targetTransform = Nearest;
                tracker.targetObject = Nearest;
            }
            indicator.active = indicator.targetTransform != null;
        }

        public void UpdateTargets(EquipmentSlot slot) => EquipmentSlot_UpdateTargets(null, slot, 0, false);
    }

    public class PackBoxTracker
    {
        public object packedObject, groundTarget = new object(), targetObject;
    }

    public class PackBoxHandler
    {
        public Dictionary<object, object> auxiliaryPackedObjects = new Dictionary<object, object>();
    }
}

namespace PatchTest
{
    /// <summary>TILER2's Artifact base: IsActiveAndEnabled is on the non-generic base, instance on Artifact&lt;T&gt;.</summary>
    public abstract class ArtifactBase
    {
        public bool On;
        public bool IsActiveAndEnabled() => On;
    }

    public abstract class Artifact<T> : ArtifactBase where T : Artifact<T>
    {
        public static T instance { get; set; }
    }
}
