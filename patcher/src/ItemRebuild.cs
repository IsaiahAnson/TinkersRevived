using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.ExceptionServices;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;
using EmitOpCodes = System.Reflection.Emit.OpCodes;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Six TinkersSatchel items (Golden Gear, Wrangler, Pack Box, Go Faster, Mug, Timelost Rum) subscribe, in Install and
    /// Uninstall, one hook whose type game 1.5.x removed. Mono can't compile those methods at all, so the item loads with
    /// none of its hooks. This reads each such method from TinkersSatchel's DLL with Cecil. When it is only the usual base
    /// call plus hook subscriptions, the same steps run through reflection: the base call, every hook that still exists
    /// (through the mod's own handler, so nothing about it changes), and, for each removed hook, the replacement in
    /// RemovedHooks. A method with any other code is left alone and logged. Both callers of Install and Uninstall come here
    /// first: the startup loop (through ItemSetupIsolation) and Module's handler for the "Enabled" setting.
    /// A hook that still exists but no longer fits (a refit, such as Timelost Rum's melee IL hook) also gets its replacement,
    /// and an IL hook that fails as it applies is skipped on its own, so the item's later hooks still go in.
    /// </summary>
    public static class ItemRebuild
    {
        public const string ModuleType = "ThinkInvisible.TinkersSatchel.Module";
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        const BindingFlags Declared = Any | BindingFlags.DeclaredOnly;
        static readonly string[] StepNames = { "Install", "Uninstall" };

        static Assembly mod;
        static IDictionary<string, Action<object, bool>> replacements;
        static Dictionary<Type, Dictionary<string, Op[]>> plans;
        static readonly Dictionary<string, MethodInfo> steps = new Dictionary<string, MethodInfo>();
        public static int Rebuilt, Replaced, ClosureCalls;
        public static readonly List<string> RebuiltNames = new List<string>();

        /// <summary>Finds a type by assembly name and full name; the harness swaps this to hide types.</summary>
        public static Func<string, string, Type> FindType = DefaultFindType;
        /// <summary>The DLL to read; the harness points this at its own build.</summary>
        public static Func<string> ModPath;

        sealed class Op
        {
            public Action<object> Base;
            public MethodInfo Subscribe;
            public Type DelegateType;
            public MethodInfo Handler;
            public bool StaticHandler;
            public string Removed;
            public bool Add;
            /// <summary>Set when the hook still exists but no longer fits (RemovedHooks.Refits), so Removed's replacement runs.</summary>
            public bool Refit;
            /// <summary>Set when the handler doesn't fit its hook's delegate on this game version: the hook is skipped.</summary>
            public string Mismatch;

            public void Run(object item)
            {
                if (Base != null)
                {
                    Base(item);
                    return;
                }
                if (Removed != null)
                {
                    replacements[Removed](item, Add);
                    return;
                }
                if (Mismatch != null)
                {
                    SkipMismatch(Mismatch);
                    return;
                }
                // The plan already checked the signature; a bind that still fails is skipped the same way, never thrown.
                var del = StaticHandler ? Delegate.CreateDelegate(DelegateType, Handler, false) : Delegate.CreateDelegate(DelegateType, item, Handler, false);
                if (del == null)
                {
                    SkipMismatch(Handler.DeclaringType?.Name + "." + Handler.Name);
                    return;
                }
                if (!IsILHook(DelegateType))
                {
                    Unwrapped(() => Subscribe.Invoke(null, new object[] { del }));
                    return;
                }
                // An IL hook whose code no longer fits the game throws as it applies (MonoMod disables it again). The item's
                // own Install stops there and the hooks after it never go in; here only that one is skipped.
                try { Unwrapped(() => Subscribe.Invoke(null, new object[] { del })); }
                catch (Exception e) { SkipFailedILHook(Handler.DeclaringType?.Name + "." + Handler.Name, e); }
            }
        }

        static bool IsILHook(Type delegateType) => delegateType?.FullName == "MonoMod.Cil.ILContext+Manipulator";

        static readonly HashSet<string> ilFailReported = new HashSet<string>();
        public static int ILHookSkips;

        static void SkipFailedILHook(string name, Exception e)
        {
            ILHookSkips++;
            if (ilFailReported.Add(name))
                Preloader.Log.LogWarning($"Removed hooks: skipped {name}, whose IL hook failed to apply on this game version (the rest of the item's setup still runs): {Preloader.Innermost(e).Message}");
        }

        static readonly HashSet<string> mismatchReported = new HashSet<string>();
        public static int MismatchSkips;

        // MonoMod refuses a hook whose handler doesn't fit ("... of hook for X doesn't match") and the hook guard skips it;
        // the rebuilt setup does the same, so the item's other hooks still go in.
        static void SkipMismatch(string name)
        {
            MismatchSkips++;
            if (mismatchReported.Add(name))
                Preloader.Log.LogWarning($"Removed hooks: skipped {name}, whose hook doesn't match this game version (the rest of the item's setup still runs)");
        }

        /// <summary>Whether <paramref name="handler"/> can be bound to <paramref name="delegateType"/>: same parameter count,
        /// each parameter the same type or (for reference types) one the handler's accepts, and a compatible return type.</summary>
        internal static bool HandlerMatches(MethodInfo handler, Type delegateType)
        {
            var invoke = delegateType?.GetMethod("Invoke");
            if (handler == null || invoke == null) return false;
            var hp = handler.GetParameters();
            var dp = invoke.GetParameters();
            if (hp.Length != dp.Length) return false;
            for (int i = 0; i < hp.Length; i++)
            {
                var want = dp[i].ParameterType;
                var have = hp[i].ParameterType;
                if (have != want && (want.IsValueType || have.IsValueType || !have.IsAssignableFrom(want))) return false;
            }
            var ret = invoke.ReturnType;
            return handler.ReturnType == ret || (!ret.IsValueType && !handler.ReturnType.IsValueType && ret.IsAssignableFrom(handler.ReturnType));
        }

        /// <summary>Which assemblies hold hook types: only a missing subscription in one of these counts as a removed hook.
        /// Anything else (a soft dependency that isn't installed) leaves the item's own setup alone. The harness widens it.</summary>
        public static Func<string, bool> IsHookScope = s => s != null && s.StartsWith("MMHOOK", StringComparison.Ordinal);

        /// <summary>Whether a hook that still exists no longer fits this game version, so its replacement runs instead of the
        /// mod's handler: (handler key, hook as Class.Event). By default, a RemovedHooks.Refits entry whose game code really moved
        /// (RemovedHooks.RefitNeeded), so on a game version the hook still fits, the mod's own handler runs. The harness widens it.</summary>
        public static Func<string, string, bool> IsRefit = (key, hook) => RemovedHooks.Refits.TryGetValue(key, out var h) && h == hook && RemovedHooks.RefitNeeded(key);

        /// <summary>The hook <paramref name="sub"/> subscribes, as Class.Event (IL.RoR2.OverlapAttack.PerformDamage).</summary>
        internal static string HookName(MethodReference sub) => sub.DeclaringType.FullName.Replace('/', '.') + "." + sub.Name.Substring(sub.Name.IndexOf('_') + 1);

        public static void Apply(Harmony h, Assembly modAsm, IDictionary<string, Action<object, bool>> replacementSet)
        {
            mod = modAsm;
            replacements = replacementSet;
            plans = null;
            var module = mod.GetType(ModuleType);
            if (module == null)
            {
                mod = null;
                Preloader.Log.LogWarning("Removed hooks: Module not found (TinkersSatchel changed?), not applied");
                return;
            }
            foreach (var s in StepNames)
                steps[s] = module.GetMethod(s, BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
            int before = ClosureCalls;
            var transpiler = new HarmonyMethod(typeof(ItemRebuild).GetMethod(nameof(ClosureTranspiler), BindingFlags.NonPublic | BindingFlags.Static));
            foreach (var m in module.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Where(x => x.Name.StartsWith("<SetupConfig>")))
                h.Patch(m, transpiler: transpiler);
            if (ClosureCalls - before < 2)
                Preloader.Log.LogWarning("Removed hooks: the Enabled setting's Install and Uninstall calls weren't found (TinkersSatchel changed?), so turning an item on mid-game uses its own setup");
            Preloader.Log.LogInfo("Removed hooks: items whose setup uses a hook this game version removed get that setup rebuilt at TinkersSatchel's first install");
        }

        static IEnumerable<CodeInstruction> ClosureTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var dispatch = typeof(ItemRebuild).GetMethod(nameof(Dispatch));
            foreach (var ins in instructions)
            {
                if ((ins.opcode == EmitOpCodes.Callvirt || ins.opcode == EmitOpCodes.Call) && ins.operand is MethodInfo mi
                    && mi.DeclaringType?.FullName == ModuleType && StepNames.Contains(mi.Name) && mi.GetParameters().Length == 0)
                {
                    // stack before: [module]  ->  ldstr step; call Dispatch(object, string). Labels stay on the reused instruction.
                    ins.opcode = EmitOpCodes.Ldstr;
                    ins.operand = mi.Name;
                    yield return ins;
                    yield return new CodeInstruction(EmitOpCodes.Call, dispatch);
                    ClosureCalls++;
                    continue;
                }
                yield return ins;
            }
        }

        /// <summary>The Enabled setting's Install or Uninstall: the rebuilt steps when there are any, otherwise the item's own.</summary>
        public static void Dispatch(object module, string step)
        {
            if (TryRun(module, step)) return;
            Unwrapped(() => steps[step].Invoke(module, null));
        }

        /// <summary>Runs the rebuilt Install or Uninstall for this item, if it has one. False means call the item's own.</summary>
        public static bool TryRun(object module, string step)
        {
            if (mod == null || module == null || !StepNames.Contains(step)) return false;
            EnsureBuilt();
            if (!plans.TryGetValue(module.GetType(), out var bySteps) || !bySteps.TryGetValue(step, out var ops)) return false;
            foreach (var op in ops) op.Run(module);
            return true;
        }

        static void Unwrapped(Action a)
        {
            try { a(); }
            catch (TargetInvocationException e) when (e.InnerException != null) { ExceptionDispatchInfo.Capture(e.InnerException).Throw(); }
        }

        // ---------- reading TinkersSatchel's Install and Uninstall ----------

        static void EnsureBuilt()
        {
            if (plans != null) return;
            plans = new Dictionary<Type, Dictionary<string, Op[]>>();
            try
            {
                var path = ModPath?.Invoke() ?? mod.Location;
                using (var md = ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(path))))
                {
                    foreach (var td in md.GetTypes())
                    {
                        if (!td.IsClass) continue;
                        // Only types with something to rebuild are loaded: a type tied to a soft dependency that isn't installed can throw.
                        Type type = null;
                        bool installRefit = false;
                        foreach (var step in StepNames)
                        {
                            var m = td.Methods.FirstOrDefault(x => x.Name == step && x.HasThis && x.Parameters.Count == 0 && x.HasBody && x.ReturnType.MetadataType == MetadataType.Void);
                            if (m == null) continue;
                            // An Uninstall is rebuilt with an Install that switches a refit on, so PairRefits can switch it off again.
                            if (CountRemoved(m) == 0 && !(step == "Uninstall" && installRefit)) continue;
                            var ops = Plan(m, step, out var why, out var replaced);
                            type = type ?? mod.GetType(td.FullName.Replace('/', '+'), false);
                            if (ops == null || type == null)
                            {
                                Preloader.Log.LogWarning($"Removed hooks: {td.Name}.{step} uses a hook this game version removed and can't be rebuilt ({why ?? "type not loaded"}), so it still can't run");
                                continue;
                            }
                            if (!plans.TryGetValue(type, out var bySteps)) plans[type] = bySteps = new Dictionary<string, Op[]>();
                            bySteps[step] = ops;
                            Rebuilt++;
                            Replaced += replaced;
                            RebuiltNames.Add(td.Name + "." + step);
                            if (step == "Install") installRefit = ops.Any(o => o.Refit);
                        }
                        if (type != null) PairRefits(type);
                    }
                }
                Preloader.Log.LogInfo(Rebuilt == 0
                    ? "Removed hooks: no item setup needed rebuilding"
                    : $"Removed hooks: rebuilt {Rebuilt} item setup steps without their removed hook, each replaced by one that fits this game version ({string.Join(", ", RebuiltNames)})");
            }
            catch (Exception e)
            {
                plans.Clear();
                Preloader.Log.LogError("Removed hooks: not applied: " + e);
            }
        }

        /// <summary>A refit the rebuilt Install switches on and the rebuilt Uninstall never mentions (Timelost Rum's own Uninstall
        /// leaves its melee IL hook in) is switched off at Uninstall too, so it doesn't keep working for an item that is off.</summary>
        static void PairRefits(Type type)
        {
            if (type == null || !plans.TryGetValue(type, out var bySteps)
                || !bySteps.TryGetValue("Install", out var install) || !bySteps.TryGetValue("Uninstall", out var uninstall)) return;
            var off = install.Where(o => o.Refit && o.Add && !uninstall.Any(u => u.Removed == o.Removed))
                .Select(o => new Op { Removed = o.Removed, Add = false, Refit = true }).ToArray();
            if (off.Length > 0) bySteps["Uninstall"] = uninstall.Concat(off).ToArray();
        }

        /// <summary>Hook subscriptions in <paramref name="m"/> whose event or delegate no longer exists, or that still exist but
        /// no longer fit (refits), so an item whose only problem is a refit is rebuilt too.</summary>
        internal static int CountRemoved(MethodDefinition m)
        {
            var ins = m.Body.Instructions;
            int n = 0;
            for (int k = 0; k < ins.Count; k++)
            {
                if (ins[k].OpCode.Code != Code.Call || !(ins[k].Operand is MethodReference mr) || mr.HasThis
                    || !(mr.Name.StartsWith("add_") || mr.Name.StartsWith("remove_")) || !IsHookScope(HandlerLookup.ScopeName(mr.DeclaringType?.Scope))) continue;
                if (Subscription(mr) == null) n++;
                // ldftn handler; newobj delegate; call add_/remove_
                else if (k >= 2 && ins[k - 2].OpCode.Code == Code.Ldftn && ins[k - 2].Operand is MethodReference h
                    && IsRefit(h.DeclaringType.Name + "." + h.Name, HookName(mr))) n++;
            }
            return n;
        }

        /// <summary>The static add_/remove_ method <paramref name="mr"/> names, matched by name and delegate type, or null when
        /// either no longer exists (a hook type renamed for an overload counts as removed too).</summary>
        static MethodInfo Subscription(MethodReference mr)
        {
            if (mr.Parameters.Count != 1) return null;
            var type = Resolve(mr.DeclaringType);
            if (type == null) return null;
            var param = mr.Parameters[0].ParameterType;
            var want = Resolve(param);
            // By name too, for a non-generic delegate type (an IL hook's ILContext.Manipulator), in case a second copy of
            // its DLL is loaded and the lookup found the other one.
            var wantName = param.IsGenericInstance ? null : param.FullName.Replace('/', '+');
            foreach (var m in type.GetMethods(Declared & ~BindingFlags.Instance))
            {
                if (m.Name != mr.Name) continue;
                try
                {
                    var ps = m.GetParameters();
                    if (ps.Length == 1 && (ps[0].ParameterType == want || (wantName != null && ps[0].ParameterType.FullName == wantName))) return m;
                }
                catch { }
            }
            return null;
        }

        static Op[] Plan(MethodDefinition m, string step, out string why, out int replaced)
        {
            why = null;
            replaced = 0;
            var ops = new List<Op>();
            var ins = m.Body.Instructions;
            if (m.Body.HasExceptionHandlers) { why = "it has exception handlers"; return null; }
            for (int i = 0; i < ins.Count;)
            {
                var a = ins[i];
                Instruction At(int k) => i + k < ins.Count ? ins[i + k] : null;
                if (a.OpCode.Code == Code.Nop) { i++; continue; }
                if (a.OpCode.Code == Code.Ret && i == ins.Count - 1) break;
                // base.Install() / base.Uninstall()
                if (IsLdarg0(a) && At(1)?.OpCode.Code == Code.Call && At(1).Operand is MethodReference bm && bm.Name == step && bm.HasThis && bm.Parameters.Count == 0)
                {
                    var op = BaseOp(bm, step, out why);
                    if (op == null) return null;
                    ops.Add(op);
                    i += 2;
                    continue;
                }
                // Some.Event += new Handler(this.Method)   (or a static method: ldnull)
                if ((IsLdarg0(a) || a.OpCode.Code == Code.Ldnull) && At(1)?.OpCode.Code == Code.Ldftn && At(2)?.OpCode.Code == Code.Newobj
                    && At(3)?.OpCode.Code == Code.Call && At(3).Operand is MethodReference sub && !sub.HasThis && sub.Parameters.Count == 1
                    && (sub.Name.StartsWith("add_") || sub.Name.StartsWith("remove_")))
                {
                    var op = HookOp((MethodReference)At(1).Operand, (MethodReference)At(2).Operand, sub, a.OpCode.Code == Code.Ldnull, out why);
                    if (op == null) return null;
                    if (op.Removed != null) replaced++;
                    ops.Add(op);
                    i += 4;
                    continue;
                }
                why = $"unexpected {a.OpCode} at IL_{a.Offset:x4}";
                return null;
            }
            return ops.ToArray();
        }

        static bool IsLdarg0(Instruction i) => i.OpCode.Code == Code.Ldarg_0 || (i.OpCode.Code == Code.Ldarg && i.Operand is ParameterDefinition p && p.Index == -1);

        static Op BaseOp(MethodReference bm, string step, out string why)
        {
            why = null;
            var declType = Resolve(bm.DeclaringType);
            var baseMethod = declType?.GetMethod(step, Declared & ~BindingFlags.Static, null, Type.EmptyTypes, null);
            if (baseMethod == null)
            {
                why = "base " + bm.DeclaringType.Name + "." + step + " not found";
                return null;
            }
            // A non-virtual call, like the compiler's own base call.
            var dm = new DynamicMethod($"{declType.Name}.{step}(base)", typeof(void), new[] { typeof(object) }, declType.Module, true);
            var il = dm.GetILGenerator();
            il.Emit(EmitOpCodes.Ldarg_0);
            il.Emit(EmitOpCodes.Castclass, declType);
            il.Emit(EmitOpCodes.Call, baseMethod);
            il.Emit(EmitOpCodes.Ret);
            return new Op { Base = (Action<object>)dm.CreateDelegate(typeof(Action<object>)) };
        }

        static Op HookOp(MethodReference handlerRef, MethodReference ctorRef, MethodReference sub, bool staticHandler, out string why)
        {
            why = null;
            var subscribe = Subscription(sub);
            var key = handlerRef.DeclaringType.Name + "." + handlerRef.Name;
            // A removed hook, or one that still exists but no longer fits (a refit): its replacement runs instead.
            if (subscribe == null || IsRefit(key, HookName(sub)))
            {
                if (replacements == null || !replacements.ContainsKey(key))
                {
                    why = "no replacement for " + key;
                    return null;
                }
                return new Op { Removed = key, Add = sub.Name.StartsWith("add_"), Refit = subscribe != null };
            }
            var delegateType = subscribe.GetParameters()[0].ParameterType;
            if (delegateType.Name != ctorRef.DeclaringType.Name)
            {
                why = $"{sub.Name} takes {delegateType.Name}, not {ctorRef.DeclaringType.Name}";
                return null;
            }
            var owner = Resolve(handlerRef.DeclaringType);
            var handler = owner == null ? null : HandlerLookup.Find(owner, handlerRef) as MethodInfo;
            if (handler == null || handler.IsStatic != staticHandler)
            {
                why = "handler " + handlerRef.Name + " not found";
                return null;
            }
            if (!HandlerMatches(handler, delegateType))
                return new Op { Mismatch = owner.Name + "." + handler.Name };
            return new Op { Subscribe = subscribe, DelegateType = delegateType, Handler = handler, StaticHandler = staticHandler };
        }

        static Type Resolve(TypeReference tr)
        {
            if (tr == null) return null;
            if (tr is GenericInstanceType git)
            {
                var open = Resolve(git.ElementType);
                var args = git.GenericArguments.Select(Resolve).ToArray();
                return open == null || args.Any(x => x == null) ? null : open.MakeGenericType(args);
            }
            if (tr.IsArray || tr.IsByReference || tr.IsPointer || tr.IsGenericParameter) return null;
            return FindType(HandlerLookup.ScopeName(tr.Scope), tr.FullName.Replace('/', '+'));
        }

        static Type DefaultFindType(string assembly, string fullName)
        {
            if (assembly == null) return null;
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                if (Preloader.NameOf(a) == assembly)
                    return a.GetType(fullName, false);
            try { return Assembly.Load(assembly).GetType(fullName, false); }
            catch { return null; }
        }
    }
}
