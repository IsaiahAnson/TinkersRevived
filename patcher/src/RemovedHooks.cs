using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Cecil = Mono.Cecil;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Replacement hooks for the TinkersSatchel hooks game 1.5.x removed or changed. Each does what the mod's own handler
    /// did, on the method the game uses now, and only while its item is installed:
    /// <list type="bullet">
    /// <item>Golden Gear: CharacterMaster.GiveMoney gained a second parameter. The gold count runs after GiveMoney(uint, bool),
    /// which the one-parameter version now calls.</item>
    /// <item>Wrangler: GenericSkill.RunRecharge gained a second parameter. The recharge change runs before RunRecharge(float, bool),
    /// which the one-parameter version and RechargeFraction now call.</item>
    /// <item>Pack Box and Go Faster: the HUD icons moved their per-frame work from Update to LateUpdate. Pack Box writes the
    /// closed-box texture after the game's own icon update each frame, as its Update hook did; the game writes the open box
    /// back itself, and putting it back here is only a fallback for a HUD that doesn't.</item>
    /// <item>Mug and Timelost Rum: Rex's flower (AimFlower) no longer has its own FireProjectile; the base one in
    /// AimThrowableBase fires it, so their flower handling runs there when the state is AimFlower.</item>
    /// <item>Unstable Bomb: MapZone.TryZoneStart now returns bool, so its hook doesn't fit. A bomb in an out-of-bounds zone
    /// is skipped the same way, returning false (nothing happened).</item>
    /// <item>Timelost Rum's melee copies (a refit: the hook still exists but no longer fits). Since game 1.5.1
    /// OverlapAttack.PerformDamage hands each melee hit to PerformDamageServer, so its IL hook finds no TakeDamage call and
    /// fails as it applies. The mod's own step (its compiled lambda, which queues the delayed copies) runs in
    /// PerformDamageServer instead, right before each hit's TakeDamage, as the IL hook put it. Host only, like the original.</item>
    /// </list>
    /// Everything is found by name when an item first installs (the game is running by then), never while DLLs load.
    /// </summary>
    public static class RemovedHooks
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        public const string GoldenGearKey = "GoldenGear.CharacterMaster_GiveMoney", WranglerKey = "Wrangler.GenericSkill_RunRecharge",
            PackBoxKey = "PackBox.EquipmentIcon_Update", GoFasterKey = "GoFaster.SkillIcon_Update", MugKey = "Mug.AimFlower_FireProjectile",
            RumKey = "TimelostRum.AimFlower_FireProjectile", UnstableBombKey = "UnstableBomb.MapZone_TryZoneStart",
            RumMeleeKey = "TimelostRum.OverlapAttack_PerformDamage";
        public static readonly string[] Keys = { GoldenGearKey, WranglerKey, PackBoxKey, GoFasterKey, MugKey, RumKey, UnstableBombKey, RumMeleeKey };
        /// <summary>Hooks that still exist but no longer fit this game version: handler key, and the hook it subscribes
        /// (Class.Event). ItemRebuild switches the replacement instead of subscribing the mod's handler.</summary>
        public static readonly Dictionary<string, string> Refits = new Dictionary<string, string>
        {
            [RumMeleeKey] = "IL.RoR2.OverlapAttack.PerformDamage",
        };
        const string Ns = "ThinkInvisible.TinkersSatchel.";

        static Harmony harmony;
        static Assembly mod;
        static readonly HashSet<string> ready = new HashSet<string>(), failed = new HashSet<string>();
        static bool flowerPatched;

        /// <summary>Finds RoR2's assembly; the harness swaps in its own stand-ins.</summary>
        public static Func<Assembly> FindGame;
        /// <summary>Unity component calls; the harness swaps in stand-ins (null means Unity's own).</summary>
        public static Func<object, Type, object> ComponentOf, AddComponentTo;
        public static int Errors;

        // The installed item for each replacement (null while that item is off).
        static object goldenGear, wrangler, packBox, goFaster, mug, rum, unstableBomb, rumMelee;

        /// <summary>One switch per removed hook: (item, on). ItemRebuild and the hook guard flip them as items install.</summary>
        public static Dictionary<string, Action<object, bool>> Create(Harmony h, Assembly modAsm)
        {
            harmony = h;
            mod = modAsm;
            var d = new Dictionary<string, Action<object, bool>>();
            foreach (var k in Keys)
            {
                var key = k;
                d[key] = (item, on) => Set(key, item, on);
            }
            return d;
        }

        /// <summary>The key for a hook the guard skipped or let go: its TinkersSatchel class and handler name.</summary>
        public static string KeyOf(Delegate hook)
        {
            try { return hook?.Method?.DeclaringType?.Name + "." + hook?.Method?.Name; }
            catch { return null; }
        }

        public static object Active(string key)
        {
            switch (key)
            {
                case GoldenGearKey: return goldenGear;
                case WranglerKey: return wrangler;
                case PackBoxKey: return packBox;
                case GoFasterKey: return goFaster;
                case MugKey: return mug;
                case RumKey: return rum;
                case UnstableBombKey: return unstableBomb;
                case RumMeleeKey: return rumMelee;
                default: return null;
            }
        }

        static void Assign(string key, object item)
        {
            switch (key)
            {
                case GoldenGearKey: goldenGear = item; break;
                case WranglerKey: wrangler = item; break;
                case PackBoxKey: packBox = item; break;
                case GoFasterKey: goFaster = item; break;
                case MugKey: mug = item; break;
                case RumKey: rum = item; break;
                case UnstableBombKey: unstableBomb = item; break;
                case RumMeleeKey: rumMelee = item; break;
            }
        }

        static void Set(string key, object item, bool on)
        {
            if (!on)
            {
                if (ReferenceEquals(Active(key), item)) Assign(key, null);
                return;
            }
            if (failed.Contains(key)) return;
            if (!ready.Contains(key))
            {
                try
                {
                    var line = PatchFor(key);
                    ready.Add(key);
                    Preloader.Log.LogInfo("Removed hooks: " + line);
                }
                catch (Exception e)
                {
                    failed.Add(key);
                    Preloader.Log.LogWarning(key == RumMeleeKey
                        ? $"Removed hooks: Timelost Rum's melee step doesn't fit this game version, so melee hits don't get Rum copies ({Preloader.Innermost(e).Message})"
                        : $"Removed hooks: the replacement for {key} isn't the expected shape (the game or TinkersSatchel changed?), not applied: {Preloader.Innermost(e).Message}");
                    return;
                }
            }
            Assign(key, item);
        }

        /// <summary>After this many errors a replacement is switched off for the session, so a per-frame one that keeps
        /// failing can't build an exception every frame.</summary>
        public const int SwitchOffAfter = 10;
        static readonly Dictionary<string, int> errorCounts = new Dictionary<string, int>();

        static void Fail(string key, Exception e)
        {
            Errors++;
            errorCounts.TryGetValue(key, out var n);
            errorCounts[key] = ++n;
            if (n == 1)
                Preloader.Log.LogWarning($"Removed hooks: the replacement for {key} threw and was skipped for this call (logged once): {Preloader.Innermost(e)}");
            if (n == SwitchOffAfter)
            {
                failed.Add(key);
                Assign(key, null);
                Preloader.Log.LogWarning($"Removed hooks: the replacement for {key} threw {n} times, so it is switched off until the game restarts");
            }
        }

        // ---------- lookups ----------

        static Assembly Game() => (FindGame ?? Preloader.GameAssembly)() ?? throw new InvalidOperationException("RoR2 isn't loaded");
        static Type GameType(string name) => Game().GetType(name, false) ?? throw new MissingMemberException(name);
        static Type ModType(string name) => mod.GetType(Ns + name, false) ?? throw new MissingMemberException(Ns + name);

        static MethodInfo Method(Type t, string name, params Type[] args) =>
            t.GetMethod(name, Any, null, args, null) ?? throw new MissingMethodException(t.FullName, name);

        /// <summary>Reads a field or property by name (the publicized game DLL TinkersSatchel was built on shows some private fields).</summary>
        sealed class Member
        {
            readonly FieldInfo field;
            readonly PropertyInfo property;
            public readonly Type Type;
            public Member(Type t, string name)
            {
                for (var x = t; x != null && field == null && property == null; x = x.BaseType)
                {
                    field = x.GetField(name, Any | BindingFlags.DeclaredOnly);
                    if (field == null) property = x.GetProperty(name, Any | BindingFlags.DeclaredOnly);
                }
                if (field == null && property == null) throw new MissingMemberException(t.FullName, name);
                Type = field?.FieldType ?? property.PropertyType;
            }
            public object Get(object o) => field != null ? field.GetValue(o) : property.GetValue(o, null);
            public void Set(object o, object v)
            {
                if (field != null) field.SetValue(o, v);
                else property.SetValue(o, v, null);
            }
        }

        static bool Alive(object o) => o is UnityEngine.Object u ? u : o != null;
        static object GetComponent(object c, Type t) => ComponentOf != null ? ComponentOf(c, t) : UnityGetComponent(c, t);
        static object AddComponent(object c, Type t) => AddComponentTo != null ? AddComponentTo(c, t) : UnityAddComponent(c, t);
        // Kept apart so the callers compile without Unity's native calls (the offline harness runs them with stand-ins).
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static object UnityGetComponent(object c, Type t) => ((Component)c).GetComponent(t);
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static object UnityAddComponent(object c, Type t) => ((Component)c).gameObject.AddComponent(t);

        static void Patch(MethodBase target, string prefix = null, string postfix = null, string finalizer = null)
        {
            HarmonyMethod M(string n) => n == null ? null : new HarmonyMethod(typeof(RemovedHooks).GetMethod(n, BindingFlags.NonPublic | BindingFlags.Static));
            harmony.Patch(target, prefix: M(prefix), postfix: M(postfix), finalizer: M(finalizer));
        }

        static string PatchFor(string key)
        {
            switch (key)
            {
                case GoldenGearKey:
                {
                    var master = GameType("RoR2.CharacterMaster");
                    var target = Method(master, "GiveMoney", typeof(uint), typeof(bool));
                    ggHasBody = new Member(master, "hasBody");
                    ggGetBody = Method(master, "GetBody");
                    ggCount = Method(ModType("GoldenGear"), "GetCountEffective", master);
                    ggComponent = ModType("GoldenGearComponent");
                    ggMoney = new Member(ggComponent, "cachedMoney");
                    Patch(target, postfix: nameof(GiveMoneyPostfix));
                    return "Golden Gear counts gold from CharacterMaster.GiveMoney(uint, bool), which replaced the hooked GiveMoney(uint)";
                }
                case WranglerKey:
                {
                    var skill = GameType("RoR2.GenericSkill");
                    var target = Method(skill, "RunRecharge", typeof(float), typeof(bool));
                    wSkillBody = new Member(skill, "characterBody");
                    wReceiver = ModType("WranglerReceiverComponent");
                    wCount = new Member(wReceiver, "cachedWranglerCount");
                    var w = ModType("Wrangler");
                    wBase = new Member(w, "baseExtraSpeed");
                    wStack = new Member(w, "stackExtraSpeed");
                    Patch(target, prefix: nameof(RunRechargePrefix));
                    return "Wrangler changes skill recharge in GenericSkill.RunRecharge(float, bool), which replaced the hooked RunRecharge(float) " +
                        (WranglerBoost ? "(x1.4 at one stack, WranglerRechargeBoost)" : "(TinkersSatchel's own x0.4 at one stack)");
                }
                case PackBoxKey:
                {
                    var icon = GameType("RoR2.UI.EquipmentIcon");
                    var target = Method(icon, "LateUpdate");
                    pbImage = new Member(icon, "iconImage");
                    pbTexture = new Member(pbImage.Type, "texture");
                    pbData = new Member(icon, "currentDisplayData");
                    pbDataDef = new Member(pbData.Type, "equipmentDef");
                    pbSlot = new Member(icon, "targetEquipmentSlot");
                    pbSlotBody = new Member(GameType("RoR2.EquipmentSlot"), "characterBody");
                    pbPickupSprite = new Member(GameType("RoR2.EquipmentDef"), "pickupIconSprite");
                    var p = ModType("PackBox");
                    pbDef = new Member(p, "equipmentDef");
                    pbClosed = new Member(p, "secondaryIconResource");
                    pbTracker = ModType("PackBoxTracker");
                    pbPacked = new Member(pbTracker, "packedObject");
                    Patch(target, postfix: nameof(EquipmentIconPostfix));
                    return "Pack Box sets its closed-box icon from EquipmentIcon.LateUpdate, which replaced EquipmentIcon.Update";
                }
                case GoFasterKey:
                {
                    var icon = GameType("RoR2.UI.SkillIcon");
                    var target = Method(icon, "LateUpdate");
                    gfSlot = new Member(icon, "targetSkillSlot");
                    gfPcmc = new Member(icon, "playerCharacterMasterController");
                    gfBody = new Member(GameType("RoR2.PlayerCharacterMasterController"), "body");
                    var g = ModType("GoFaster");
                    gfCount = Method(g, "GetCountEffective", GameType("RoR2.CharacterBody"));
                    gfOverlay = new Member(g, "skillIconOverlay");
                    gfCanvas = Type.GetType("UnityEngine.Canvas, UnityEngine.UIModule", true);
                    gfImage = Type.GetType("UnityEngine.UI.Image, UnityEngine.UI", true);
                    gfSprite = new Member(gfImage, "sprite");
                    gfMaskable = new Member(gfImage, "maskable");
                    gfRaycast = new Member(gfImage, "raycastTarget");
                    gfColor = new Member(gfImage, "color");
                    Patch(target, postfix: nameof(SkillIconPostfix));
                    return "Go Faster shows its stripes on the utility skill icon from SkillIcon.LateUpdate, which replaced SkillIcon.Update";
                }
                case MugKey:
                case RumKey:
                {
                    var isMug = key == MugKey;
                    var item = ModType(isMug ? "Mug" : "TimelostRum");
                    var ignore = new Member(item, "ignoreStack");
                    if (isMug)
                    {
                        mugIgnore = ignore;
                        mugFire = Method(item, "FireCustomProjectiles", GameType("RoR2.CharacterBody"), typeof(float), GameType("RoR2.ProcChainMask"));
                    }
                    else rumIgnore = ignore;
                    if (!flowerPatched)
                    {
                        var throwable = GameType("EntityStates.AimThrowableBase");
                        var target = Method(throwable, "FireProjectile");
                        flowerState = GameType("EntityStates.Treebot.Weapon.AimFlower");
                        if (!throwable.IsAssignableFrom(flowerState)) throw new InvalidOperationException("AimFlower no longer comes from AimThrowableBase");
                        flowerBody = new Member(GameType("EntityStates.EntityState"), "characterBody");
                        flowerDamage = new Member(GameType("EntityStates.BaseState"), "damageStat");
                        procChainMask = GameType("RoR2.ProcChainMask");
                        Patch(target, prefix: nameof(FlowerPrefix), postfix: nameof(FlowerPostfix), finalizer: nameof(FlowerFinalizer));
                        flowerPatched = true;
                    }
                    return (isMug ? "Mug" : "Timelost Rum") + " handles Rex's flower in AimThrowableBase.FireProjectile, which now fires it instead of AimFlower.FireProjectile";
                }
                case UnstableBombKey:
                {
                    var zone = GameType("RoR2.MapZone");
                    var target = zone.GetMethod("TryZoneStart", Any) ?? throw new MissingMethodException(zone.FullName, "TryZoneStart");
                    if (target.ReturnType != typeof(bool) || target.GetParameters().Length != 1) throw new InvalidOperationException("TryZoneStart isn't (Collider) -> bool");
                    ubZoneType = new Member(zone, "zoneType");
                    ubExplode = ModType("ProjectileExplodeOnDeath");
                    Patch(target, prefix: nameof(TryZoneStartPrefix));
                    return "Unstable Bomb's out-of-bounds check runs on MapZone.TryZoneStart, which returns bool since game 1.5.0";
                }
                case RumMeleeKey:
                {
                    var rumType = ModType("TimelostRum");
                    var step = RumMeleeStep(rumType);
                    var ps = step.GetParameters();
                    if (ps.Length != 2 || ps.Any(p => p.ParameterType.IsValueType)) throw new InvalidOperationException("the melee step isn't (HealthComponent, DamageInfo)");
                    var overlap = GameType(OverlapType);
                    var target = overlap.GetMethod("PerformDamageServer", Any) ?? throw new MissingMethodException(overlap.FullName, "PerformDamageServer");
                    // (item, victim, damageInfo) -> the item's own step, its result dropped (the IL hook passed it on unchanged).
                    var dm = new DynamicMethod("TimelostRum.MeleeStep", typeof(void), new[] { typeof(object), typeof(object), typeof(object) }, rumType.Module, true);
                    var il = dm.GetILGenerator();
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Castclass, rumType);
                    il.Emit(OpCodes.Ldarg_1);
                    il.Emit(OpCodes.Castclass, ps[0].ParameterType);
                    il.Emit(OpCodes.Ldarg_2);
                    il.Emit(OpCodes.Castclass, ps[1].ParameterType);
                    il.Emit(OpCodes.Call, step);
                    if (step.ReturnType != typeof(void)) il.Emit(OpCodes.Pop);
                    il.Emit(OpCodes.Ret);
                    rumMeleeStep = (Action<object, object, object>)dm.CreateDelegate(typeof(Action<object, object, object>));
                    var transpiler = typeof(RemovedHooks).GetMethod(nameof(RumMeleeTranspiler), BindingFlags.NonPublic | BindingFlags.Static);
                    rumMeleeMisfit = "PerformDamageServer wasn't patched";
                    harmony.Patch(target, transpiler: new HarmonyMethod(transpiler));
                    if (rumMeleeMisfit != null)
                    {
                        // The transpiler left the method as it was; take it off again so nothing of it stays.
                        harmony.Unpatch(target, transpiler);
                        throw new InvalidOperationException(rumMeleeMisfit);
                    }
                    return "Timelost Rum queues its melee copies in OverlapAttack.PerformDamageServer, where game 1.5.1 moved the damage its PerformDamage hook looked for (host only)";
                }
                default:
                    throw new ArgumentException(key);
            }
        }

        // ---------- Golden Gear ----------

        static Member ggHasBody, ggMoney;
        static MethodInfo ggGetBody, ggCount;
        static Type ggComponent;

        static void GiveMoneyPostfix(object __instance, uint __0)
        {
            var item = goldenGear;
            if (item == null || !Alive(__instance)) return;
            try
            {
                if (!(bool)ggHasBody.Get(__instance) || (int)ggCount.Invoke(item, new[] { __instance }) == 0) return;
                var body = ggGetBody.Invoke(__instance, null);
                var c = GetComponent(body, ggComponent);
                if (!Alive(c)) c = AddComponent(body, ggComponent);
                ggMoney.Set(c, (uint)ggMoney.Get(c) + __0);
            }
            catch (Exception e) { Fail(GoldenGearKey, e); }
        }

        // ---------- Wrangler ----------

        static Member wSkillBody, wCount, wBase, wStack;
        /// <summary>WranglerRechargeBoost. True: recharge x(1 + bonus), like the attack speed bonus. False: TinkersSatchel's own x(bonus).</summary>
        public static bool WranglerBoost = true;
        static Type wReceiver;

        static void RunRechargePrefix(object __instance, ref float __0)
        {
            var item = wrangler;
            if (item == null) return;
            try
            {
                var body = wSkillBody.Get(__instance);
                if (!Alive(body)) return;
                var c = GetComponent(body, wReceiver);
                if (!Alive(c)) return;
                var n = (int)wCount.Get(c);
                if (n <= 0) return;
                var bonus = (float)wBase.Get(item) + (float)wStack.Get(item) * (n - 1);
                __0 *= WranglerBoost ? 1f + bonus : bonus;
            }
            catch (Exception e) { Fail(WranglerKey, e); }
        }

        // ---------- Pack Box ----------

        static Member pbImage, pbTexture, pbData, pbDataDef, pbSlot, pbSlotBody, pbPickupSprite, pbDef, pbClosed, pbPacked;
        static Type pbTracker;

        static void EquipmentIconPostfix(object __instance)
        {
            var item = packBox;
            if (item == null || !Alive(__instance)) return;
            try
            {
                var image = pbImage.Get(__instance);
                if (!Alive(image)) return;
                var def = pbDef.Get(item) as UnityEngine.Object;
                var shown = pbDataDef.Get(pbData.Get(__instance)) as UnityEngine.Object;
                if (!def || shown != def) return;
                var slot = pbSlot.Get(__instance);
                if (!Alive(slot)) return;
                var body = pbSlotBody.Get(slot);
                if (!Alive(body)) return;
                var tracker = GetComponent(body, pbTracker);
                var packed = Alive(tracker) && Alive(pbPacked.Get(tracker));
                var own = (pbClosed.Get(item) as Sprite)?.texture;
                if (!own) return;
                // PackBoxClosedIcon's drawing (the box over the equipment background) when it's there, else TinkersSatchel's own.
                var drawn = PackBoxClosedIcon.Shown;
                var closed = drawn ? drawn : own;
                var current = pbTexture.Get(image) as Texture;
                if (packed)
                {
                    if (current != closed) pbTexture.Set(image, closed);
                }
                else if (current == closed || current == own)
                {
                    // Fallback only: game 1.5.1's HUD writes the open box again every frame before this runs (AsyncRawImage), so
                    // this fires only on a HUD that doesn't, which would otherwise keep showing the closed box.
                    var open = (pbPickupSprite.Get(def) as Sprite)?.texture;
                    if (open) pbTexture.Set(image, open);
                }
            }
            catch (Exception e) { Fail(PackBoxKey, e); }
        }

        // ---------- Go Faster ----------

        static Member gfSlot, gfPcmc, gfBody, gfOverlay, gfSprite, gfMaskable, gfRaycast, gfColor;
        static MethodInfo gfCount;
        static Type gfCanvas, gfImage;

        static void SkillIconPostfix(object __instance)
        {
            var item = goFaster;
            if (item == null || !Alive(__instance)) return;
            try
            {
                if (Convert.ToInt32(gfSlot.Get(__instance)) != 2) return;   // SkillSlot.Utility
                var pcmc = gfPcmc.Get(__instance);
                if (!Alive(pcmc)) return;
                var icon = (Component)__instance;
                var found = icon.transform.Find("GoFasterStripesPanel");
                GameObject panel;
                if (found == null)
                {
                    // Same panel as TinkersSatchel's own handler.
                    panel = new GameObject("GoFasterStripesPanel");
                    var rect = panel.AddComponent<RectTransform>();
                    rect.SetParent(icon.transform, false);
                    rect.SetSiblingIndex(2);
                    rect.anchorMin = Vector2.zero;
                    rect.pivot = Vector2.one / 2f;
                    rect.anchorMax = Vector2.one;
                    rect.localPosition = new Vector3(-18f, 18f, 0f);
                    rect.localScale = Vector3.one * 1.1f;
                    rect.offsetMin = Vector2.zero;
                    rect.offsetMax = Vector2.zero;
                    panel.layer = 5;
                    panel.AddComponent(gfCanvas);
                    var image = panel.AddComponent(gfImage);
                    gfSprite.Set(image, gfOverlay.Get(item));
                    gfMaskable.Set(image, true);
                    gfRaycast.Set(image, false);
                    gfColor.Set(image, Color.white);
                }
                else panel = found.gameObject;
                var on = (int)gfCount.Invoke(item, new[] { gfBody.Get(pcmc) }) > 0;
                if (panel.activeSelf != on) panel.SetActive(on);
            }
            catch (Exception e) { Fail(GoFasterKey, e); }
        }

        // ---------- Mug and Timelost Rum: Rex's flower ----------

        static Member mugIgnore, rumIgnore, flowerBody, flowerDamage;
        static MethodInfo mugFire;
        static Type flowerState, procChainMask;

        /// <summary>The items whose flower handling started for this shot (their ignoreStack was raised).</summary>
        public sealed class FlowerShot { public object Mug, Rum; }

        static void FlowerPrefix(object __instance, out FlowerShot __state)
        {
            __state = null;
            var m = mug;
            var r = rum;
            if ((m == null && r == null) || __instance == null || !flowerState.IsInstanceOfType(__instance)) return;
            // Like their AimFlower handlers: projectiles fired during the shot don't count as extra ones. Each item goes into
            // the shot right after its counter goes up, so the finalizer lowers exactly what was raised.
            var shot = __state = new FlowerShot();
            if (m != null)
            {
                try { mugIgnore.Set(m, (int)mugIgnore.Get(m) + 1); shot.Mug = m; }
                catch (Exception e) { Fail(MugKey, e); }
            }
            if (r != null)
            {
                try { rumIgnore.Set(r, (int)rumIgnore.Get(r) + 1); shot.Rum = r; }
                catch (Exception e) { Fail(RumKey, e); }
            }
        }

        static void FlowerPostfix(object __instance, FlowerShot __state)
        {
            if (__state?.Mug == null) return;
            try
            {
                // Mug's AimFlower handler fired its own projectiles after the flower.
                mugFire.Invoke(__state.Mug, new[] { flowerBody.Get(__instance), flowerDamage.Get(__instance), Activator.CreateInstance(procChainMask) });
            }
            catch (Exception e) { Fail(MugKey, e); }
        }

        static void FlowerFinalizer(FlowerShot __state)
        {
            if (__state == null) return;
            if (__state.Mug != null)
            {
                try { mugIgnore.Set(__state.Mug, (int)mugIgnore.Get(__state.Mug) - 1); }
                catch (Exception e) { Fail(MugKey, e); }
            }
            if (__state.Rum != null)
            {
                try { rumIgnore.Set(__state.Rum, (int)rumIgnore.Get(__state.Rum) - 1); }
                catch (Exception e) { Fail(RumKey, e); }
            }
        }

        // ---------- Timelost Rum: melee copies ----------

        /// <summary>The game type holding PerformDamageServer; the harness points it at stand-ins that don't fit.</summary>
        internal static string OverlapType = "RoR2.OverlapAttack";
        static Action<object, object, object> rumMeleeStep;
        static string rumMeleeMisfit;
        static bool rumMeleeLostReported;

        /// <summary>Whether a hook in <see cref="Refits"/> really no longer fits, judged from the game's own code (not what
        /// other patches made of it). True when it can't tell: the replacement then checks its own fit as it switches on.</summary>
        public static bool RefitNeeded(string key)
        {
            try
            {
                switch (key)
                {
                    case RumMeleeKey:
                        // TinkersSatchel's IL hook looks for the TakeDamage call in PerformDamage, which game 1.5.1 moved out.
                        var performDamage = GameType(OverlapType).GetMethods(Any).Where(m => m.Name == "PerformDamage").ToList();
                        return performDamage.Count == 0 || !performDamage.Any(m => OriginalInstructions(m).Any(IsTakeDamage));
                }
            }
            catch { }
            return true;
        }

        /// <summary>PatchProcessor.GetOriginalInstructions(method, null), called by reflection: its ILGenerator parameter can't be
        /// named from netstandard2.1 (CS7069).</summary>
        static List<CodeInstruction> OriginalInstructions(MethodBase method)
        {
            var get = typeof(PatchProcessor).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .First(m => m.Name == "GetOriginalInstructions" && m.GetParameters().Length == 2 && !m.GetParameters()[1].ParameterType.IsByRef);
            return (List<CodeInstruction>)get.Invoke(null, new object[] { method, null });
        }

        /// <summary>TinkersSatchel's own melee step: the (HealthComponent, DamageInfo) lambda its OverlapAttack_PerformDamage IL
        /// hook puts before TakeDamage. Found through the hook's ldftn, since the compiler picks the lambda's name.</summary>
        static MethodInfo RumMeleeStep(Type rumType)
        {
            var path = ItemRebuild.ModPath?.Invoke() ?? mod.Location;
            using (var md = Cecil.ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(path))))
            {
                var td = md.GetType(rumType.FullName) ?? throw new MissingMemberException(rumType.FullName);
                var hook = td.Methods.FirstOrDefault(m => m.Name == "OverlapAttack_PerformDamage" && m.HasBody)
                    ?? throw new MissingMethodException(rumType.FullName, "OverlapAttack_PerformDamage");
                var steps = hook.Body.Instructions
                    .Where(i => i.OpCode.Code == Cecil.Cil.Code.Ldftn && i.Operand is Cecil.MethodReference r && r.HasThis
                        && r.DeclaringType.FullName == td.FullName && r.ReturnType.FullName == "RoR2.DamageInfo" && r.Parameters.Count == 2
                        && r.Parameters[0].ParameterType.FullName == "RoR2.HealthComponent" && r.Parameters[1].ParameterType.FullName == "RoR2.DamageInfo")
                    .Select(i => (Cecil.MethodReference)i.Operand)
                    .ToList();
                if (steps.Count != 1) throw new InvalidOperationException($"OverlapAttack_PerformDamage has {steps.Count} melee steps, expected 1");
                return HandlerLookup.Find(rumType, steps[0]) as MethodInfo ?? throw new MissingMethodException(rumType.FullName, steps[0].Name);
            }
        }

        static bool IsTakeDamage(CodeInstruction ci) =>
            (ci.opcode == OpCodes.Callvirt || ci.opcode == OpCodes.Call) && ci.operand is MethodInfo m && m.Name == "TakeDamage" && m.ReturnType == typeof(void)
            && m.DeclaringType?.FullName == "RoR2.HealthComponent" && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.FullName == "RoR2.DamageInfo";

        internal static bool IsLoadLocal(CodeInstruction ci) =>
            ci.opcode == OpCodes.Ldloc || ci.opcode == OpCodes.Ldloc_S || ci.opcode == OpCodes.Ldloc_0 || ci.opcode == OpCodes.Ldloc_1
            || ci.opcode == OpCodes.Ldloc_2 || ci.opcode == OpCodes.Ldloc_3;

        /// <summary>Why Timelost Rum's melee step doesn't fit <paramref name="list"/>, or null with <paramref name="take"/> at
        /// the one TakeDamage call, whose two arguments are local variables (game 1.5.1: healthComponent, damageInfo).</summary>
        internal static string MeleeMisfit(List<CodeInstruction> list, out int take)
        {
            take = -1;
            var at = new List<int>();
            for (int i = 0; i < list.Count; i++)
                if (IsTakeDamage(list[i])) at.Add(i);
            if (at.Count != 1) return $"PerformDamageServer has {at.Count} HealthComponent.TakeDamage calls, expected 1";
            if (at[0] < 2 || !IsLoadLocal(list[at[0] - 2]) || !IsLoadLocal(list[at[0] - 1]))
                return "PerformDamageServer's TakeDamage call doesn't take two local variables";
            take = at[0];
            return null;
        }

        /// <summary>Puts RumMeleeHit(victim, damageInfo) right before the one HealthComponent.TakeDamage(DamageInfo) call, where
        /// TinkersSatchel's IL hook put its step. It loads the call's two locals again ahead of the call's own loads and leaves
        /// those, and the call, as they are, so other patches looking for "ldloc; ldloc; TakeDamage" (OverlapHitGuard) still find
        /// it. Any other shape leaves the method as it is.</summary>
        static IEnumerable<CodeInstruction> RumMeleeTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var list = instructions.ToList();
            rumMeleeMisfit = MeleeMisfit(list, out int take);
            if (rumMeleeMisfit != null)
            {
                // Harmony runs this again whenever another patch lands on the method; say so if the call stopped fitting.
                if (ready.Contains(RumMeleeKey) && !rumMeleeLostReported)
                {
                    rumMeleeLostReported = true;
                    Preloader.Log.LogWarning($"Removed hooks: Timelost Rum's melee step no longer fits ({rumMeleeMisfit}), so melee hits don't get Rum copies");
                }
                return list;
            }
            var victim = list[take - 2];
            var damageInfo = list[take - 1];
            // Jumps to the victim load now land on the step's first load. Exception blocks stay where they were.
            var first = new CodeInstruction(victim.opcode, victim.operand).MoveLabelsFrom(victim);
            list.InsertRange(take - 2, new[]
            {
                first,
                new CodeInstruction(damageInfo.opcode, damageInfo.operand),
                new CodeInstruction(OpCodes.Call, typeof(RemovedHooks).GetMethod(nameof(RumMeleeHit))),
            });
            return list;
        }

        /// <summary>Called by PerformDamageServer right before each melee hit's TakeDamage: Timelost Rum's own step for the hit
        /// (it rolls and queues the delayed copies; its Run.FixedUpdate hook deals them). An error skips the step, never the hit.</summary>
        public static void RumMeleeHit(object victim, object damageInfo)
        {
            var item = rumMelee;
            if (item == null || victim == null || damageInfo == null) return;
            try { rumMeleeStep(item, victim, damageInfo); }
            catch (Exception e) { Fail(RumMeleeKey, e); }
        }

        // ---------- Unstable Bomb ----------

        static Member ubZoneType;
        static Type ubExplode;

        static bool TryZoneStartPrefix(object __instance, object __0, ref bool __result)
        {
            if (unstableBomb == null) return true;
            try
            {
                if (!Alive(__instance) || Convert.ToInt32(ubZoneType.Get(__instance)) != 0 || !Alive(__0)) return true;   // 0: ZoneType.OutOfBounds
                if (!Alive(GetComponent(__0, ubExplode))) return true;
                __result = false;
                return false;
            }
            catch (Exception e)
            {
                Fail(UnstableBombKey, e);
                return true;
            }
        }
    }
}
