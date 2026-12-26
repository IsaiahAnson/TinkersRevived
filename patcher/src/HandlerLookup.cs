using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Mono.Cecil;
using MonoMod.Utils;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// To build an On.* hook, MonoMod turns the handler back into a MethodInfo by walking every method of the handler's
    /// class and comparing IDs (ReflectionHelper._ResolveReflection). Six TinkersSatchel items (Mug, Timelost Rum, Golden
    /// Gear, Wrangler, Pack Box, Go Faster) each have one handler whose hook type game 1.5.x removed. Reading that
    /// handler's parameters throws TypeLoadException, so every hook from the same class whose handler comes later in the
    /// walk fails too. In our pack this is how Timelost Rum lost its void link to Mug (round 1 log: "Could not resolve type
    /// ... orig_FireProjectile" for its SetItemRelationships hook).
    ///
    /// For a method declared in TinkersSatchel, the lookup first tries only the methods with the same name, skipping any
    /// that can't load. If none matches, or for any other assembly, MonoMod's own walk runs unchanged.
    /// </summary>
    public static class HandlerLookup
    {
        const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        static string ownerName;
        static Assembly owner;
        static readonly HashSet<string> reported = new HashSet<string>();
        public static int Found;

        public static MethodInfo Target() => typeof(ReflectionHelper).GetMethod("_ResolveReflection", BindingFlags.NonPublic | BindingFlags.Static,
            null, new[] { typeof(MemberReference), typeof(System.Reflection.Module[]) }, null);

        public static void Apply(Harmony h, Assembly mod)
        {
            owner = mod;
            ownerName = mod.GetName().Name;
            var target = Target();
            if (target == null)
            {
                Preloader.Log.LogWarning("Handler lookup: MonoMod's member lookup isn't the expected shape (MonoMod changed?), not applied");
                return;
            }
            h.Patch(target, prefix: new HarmonyMethod(typeof(HandlerLookup).GetMethod(nameof(Prefix), BindingFlags.NonPublic | BindingFlags.Static)));
            Preloader.Log.LogInfo("Handler lookup: MonoMod finds TinkersSatchel's hook handlers by name, so one method that can't load on this game version doesn't stop the other hooks in its item");
        }

        static bool Prefix(MemberReference mref, ref MemberInfo __result)
        {
            try
            {
                if (!(mref is MethodReference mr) || mr is GenericInstanceMethod || mr.DeclaringType == null || mr.DeclaringType.IsGenericInstance
                    || ScopeName(mr.DeclaringType.Scope) != ownerName)
                    return true;
                var type = owner.GetType(mr.DeclaringType.FullName.Replace('/', '+'), false);
                var found = type == null ? null : Find(type, mr);
                if (found == null) return true;
                Found++;
                __result = found;
                return false;
            }
            catch
            {
                return true;
            }
        }

        internal static string ScopeName(IMetadataScope scope)
        {
            switch (scope)
            {
                case AssemblyNameReference a: return a.Name;
                case ModuleDefinition m: return m.Assembly?.Name?.Name;
                default: return null;
            }
        }

        /// <summary>The method of <paramref name="type"/> that <paramref name="mr"/> names, looked up by name first and then
        /// matched with MonoMod's own comparer (the one its walk uses). Methods whose signature can't load are skipped and
        /// reported once each.</summary>
        internal static MethodBase Find(Type type, MethodReference mr)
        {
            foreach (var member in type.GetMember(mr.Name, MemberTypes.Method | MemberTypes.Constructor, Declared))
            {
                var m = (MethodBase)member;
                try
                {
                    if (mr.Is(m)) return m;
                }
                catch (Exception e)
                {
                    if (reported.Add(type.FullName + "." + m.Name))
                        Preloader.Log.LogInfo($"Handler lookup: skipped {type.Name}.{m.Name}, which can't load on this game version ({Preloader.Innermost(e).GetType().Name})");
                }
            }
            return null;
        }
    }
}
