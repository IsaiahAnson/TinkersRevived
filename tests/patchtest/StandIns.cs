// Stand-ins named like the real game and TinkersSatchel types, so the patch's by-name lookups find them in this
// assembly. Each keeps only the shape the patch relies on; the Cecil checks in Program.cs tie the shapes to the real DLLs.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;

namespace RoR2
{
    public static class RoR2Application
    {
        public static bool loadFinished { get; set; }
    }

    public class NetworkRuleBook { }

    public partial class Run
    {
        public static Run instance { get; set; }
        public static event Action<Run> onRunStartGlobal;
        public static void RaiseRunStart(Run r) => onRunStartGlobal?.Invoke(r);

        public NetworkRuleBook networkRuleBookComponent = new NetworkRuleBook();
        public NetworkRuleBook LastRuleBook;
        public int RuleBookUpdates, DropTables;
        void OnRuleBookUpdated(NetworkRuleBook book) { RuleBookUpdates++; LastRuleBook = book; }
        public void BuildDropTable() { DropTables++; }
    }

    public partial class HealthComponent
    {
        public bool alive { get; set; } = true;
        // Railgunner's push (GoFasterTests.cs): the hit body and the object it's on, compared with the blast's attacker.
        public CharacterBody body;
        public object gameObject { get; set; }
        /// <summary>Each DamageInfo TakeDamage got, in order (the Timelost Rum melee checks).</summary>
        public readonly List<DamageInfo> Taken = new List<DamageInfo>();
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void TakeDamage(DamageInfo damageInfo) => Taken.Add(damageInfo);
    }
    public class Inventory { }

    public partial class CharacterBody
    {
        public HealthComponent healthComponent { get; set; } = new HealthComponent();
        public Inventory inventory { get; set; }
        public int Recalcs;
        public void RecalculateStats() { Recalcs++; }
        /// <summary>Components on this body's GameObject, for RemovedHooks' ComponentOf and AddComponentTo seams.</summary>
        public readonly Dictionary<Type, object> Components = new Dictionary<Type, object>();
        /// <summary>Buffs added with AddBuff (Railgunner's fall protection, GoFasterTests.cs).</summary>
        public readonly List<BuffDef> Buffs = new List<BuffDef>();
        public bool HasBuff(BuffDef buffDef) => Buffs.Contains(buffDef);
        public void AddBuff(BuffDef buffDef) => Buffs.Add(buffDef);
        public void RemoveBuff(BuffDef buffDef) => Buffs.Remove(buffDef);

        // The game's temporary effects, as on 1.5.1 (VisualTests.cs): UpdateAllTemporaryVisualEffects runs each body's
        // UpdateSingleTemporaryVisualEffect calls; the single one makes the effect when it turns on and drops it when it turns off.
        public float radius { get; set; } = 1.5f;
        public int UpdateAlls;
        public static readonly List<string> Singles = new List<string>();
        public static bool ThrowSingle;
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public void UpdateAllTemporaryVisualEffects() { UpdateAlls++; }
        void UpdateSingleTemporaryVisualEffect(ref TemporaryVisualEffect tempEffect, UnityEngine.GameObject tempEffectPrefab, float effectRadius, bool active, string childLocatorOverride = "")
        {
            if (ThrowSingle) throw new InvalidOperationException("stand-in failure");
            Singles.Add($"{(tempEffect != null ? "had" : "none")} r={effectRadius} active={active} loc='{childLocatorOverride}'");
            if ((tempEffect != null) != active) tempEffect = active ? new TemporaryVisualEffect() : null;
        }
    }

    public class TemporaryVisualEffect
    {
        public static int Made;
        public TemporaryVisualEffect() { Made++; }
    }

    public class CharacterMaster
    {
        public static readonly List<CharacterMaster> All = new List<CharacterMaster>();
        public static ReadOnlyCollection<CharacterMaster> readOnlyInstancesList => All.AsReadOnly();
        public CharacterBody Body;
        public bool hasBody => Body != null;
        public CharacterBody GetBody() => Body;
        public float luck { get; set; }
        public uint money;

        // Game 1.5.x: the old one-parameter GiveMoney forwards to the new two-parameter one.
        public void GiveMoney(uint amount) => GiveMoney(amount, false);
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void GiveMoney(uint amount, bool fromPlayer) { money += amount; }
    }

    public struct ProcChainMask { public uint mask; }

    public class GenericSkill
    {
        public CharacterBody characterBody { get; set; }
        public float LastDt = -1f;

        // Game 1.5.x: the old one-parameter RunRecharge forwards to the new two-parameter one.
        public void RunRecharge(float dt) => RunRecharge(dt, false);
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void RunRecharge(float dt, bool ignoreRechargeRate) { LastDt = dt; }
    }

    public partial class DamageReport { public CharacterMaster attackerMaster; }

    public partial class Language
    {
        public static string currentLanguageName { get; set; } = "en";
        public static int Calls;
        public static bool LastForce;

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void SetCurrentLanguage(string newCurrentLanguageName, bool forceUnloadCurrentLanguage)
        {
            currentLanguageName = newCurrentLanguageName;
            LastForce = forceUnloadCurrentLanguage;
            Calls++;
        }
    }

    public class MapZone
    {
        public enum ZoneType { OutOfBounds, KickOutPlayers }
        public ZoneType zoneType;
        public int Starts;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public bool TryZoneStart(object other) { Starts++; return true; }   // returned void before game 1.5
    }

    public static class ItemCatalog
    {
        public static int Calls;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void SetItemRelationships(object providers) { Calls++; }
    }
}

namespace RoR2.CharacterAI
{
    public class BaseAI
    {
        public Target currentEnemy { get; } = new Target();

        public class Target
        {
            public object gameObject { get; set; }
            public int Resets;
            public void Reset() { gameObject = null; Resets++; }
        }
    }
}

namespace ThinkInvisible.TinkersSatchel
{
    using RoR2;
    using RoR2.CharacterAI;

    public abstract class Module
    {
        public static readonly List<Module> allModules = new List<Module>();
        public static readonly List<string> Calls = new List<string>();

        public bool enabled { get; set; } = true;
        public bool languageInstalled { get; set; }

        /// <summary>The "Enabled" setting's handler, a lambda on Module like TinkersSatchel's (compiled as Module.&lt;SetupConfig&gt;b__...).</summary>
        public Action<bool> EnabledChanged;
        public virtual void SetupConfig()
        {
            Calls.Add("Module.SetupConfig");
            EnabledChanged = on => { if (on) Install(); else Uninstall(); };
        }
        public virtual void SetupAttributes() => Calls.Add("Module.SetupAttributes");
        public virtual void SetupBehavior() => Calls.Add("Module.SetupBehavior");
        public virtual void SetupLate() => Calls.Add("Module.SetupLate");
        public virtual void Install() => Calls.Add("Module.Install");
        public virtual void Uninstall() => Calls.Add("Module.Uninstall");
        public virtual void RefreshPermanentLanguage() => Calls.Add("Module.RefreshPermanentLanguage");
        public virtual void InstallLanguage() { Calls.Add("Module.InstallLanguage"); languageInstalled = true; }
        public virtual void UninstallLanguage() { Calls.Add("Module.UninstallLanguage"); languageInstalled = false; }

        // Same loops as TinkersSatchel 6.0.1's Module.
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void SetupAll_PluginAwake(IEnumerable<Module> modulesToSetup)
        {
            foreach (var m in modulesToSetup) m.SetupConfig();
            foreach (var m in modulesToSetup) m.SetupAttributes();
            foreach (var m in modulesToSetup) m.SetupBehavior();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void SetupAll_PluginStart(IEnumerable<Module> modulesToSetup, bool installUnmanaged = false)
        {
            foreach (var m in modulesToSetup) m.SetupLate();
            foreach (var m in modulesToSetup)
                if (installUnmanaged || m.enabled)
                    m.Install();
        }
    }

    /// <summary>An item that records each step under its own class name and throws in the step named by ThrowIn.</summary>
    public abstract class TestItem : Module
    {
        public static string ThrowIn;
        public static Action<string> During;
        void Step(string step)
        {
            Calls.Add(GetType().Name + "." + step);
            During?.Invoke(GetType().Name + "." + step);
            if (this is Broken && ThrowIn == step) throw new InvalidOperationException("stand-in failure in " + step);
        }
        public override void SetupConfig() => Step("SetupConfig");
        public override void SetupAttributes() => Step("SetupAttributes");
        public override void SetupBehavior() => Step("SetupBehavior");
        public override void SetupLate() => Step("SetupLate");
        public override void Install() => Step("Install");
        public override void RefreshPermanentLanguage() => Step("RefreshPermanentLanguage");
        public override void InstallLanguage() { Step("InstallLanguage"); languageInstalled = true; }
        public override void UninstallLanguage() { Step("UninstallLanguage"); languageInstalled = false; }
    }
    public sealed class Alpha : TestItem { }
    public sealed class Broken : TestItem { }
    public sealed class Gamma : TestItem { }
    public sealed class Delta : TestItem { }
    public sealed class Epsilon : TestItem { }

    public static class AutoConfigModule
    {
        internal static bool globalStatsDirty, globalDropsDirty, globalLanguageDirty;
    }

    public partial class TinkersSatchelPlugin
    {
        public static int OriginalRan;
        [MethodImpl(MethodImplOptions.NoInlining)]
        void Update() { OriginalRan++; }
        public void Tick() => Update();
    }

    public class TauntDebuffController
    {
        BaseAI ai;
        readonly Dictionary<CharacterBody, float> tauntTimers = new Dictionary<CharacterBody, float>();
        public bool Taunted;
        public bool isTaunted => Taunted;
        public int Ticks;
        public TauntDebuffController(BaseAI ai) { this.ai = ai; }

        // The shape of the real tick: while taunted, the target's body is looked up and checked against the taunt list.
        [MethodImpl(MethodImplOptions.NoInlining)]
        void FixedUpdate()
        {
            if (ai == null) return;
            Ticks++;
            if (isTaunted && ai.currentEnemy.gameObject != null
                && !tauntTimers.ContainsKey(((PatchTest.FakeGameObject)ai.currentEnemy.gameObject).Body))
                ai.currentEnemy.Reset();
        }
        public void Tick() => FixedUpdate();
    }

    public class IcarusTracker
    {
        public float LastLuck = -1f;
        [MethodImpl(MethodImplOptions.NoInlining)]
        void GlobalEventManager_onServerDamageDealt(DamageReport report) { LastLuck = report.attackerMaster.luck; }
        public void Hit(DamageReport report) => GlobalEventManager_onServerDamageDealt(report);
    }

    public delegate void orig_FixedUpdate(CharacterBody self);

    public class Headset
    {
        public int ItemWork;
        [MethodImpl(MethodImplOptions.NoInlining)]
        void CharacterBody_FixedUpdate(orig_FixedUpdate orig, CharacterBody self) { orig(self); ItemWork++; }
        public void Tick(orig_FixedUpdate orig, CharacterBody self) => CharacterBody_FixedUpdate(orig, self);
    }
}

namespace PatchTest
{
    /// <summary>Stands in for a GameObject: the taunt check reads its body through TauntStaleTarget.FindBody.</summary>
    public sealed class FakeGameObject { public RoR2.CharacterBody Body; }
}
