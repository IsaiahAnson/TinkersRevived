using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// TinkersSatchel's language hook (Module.Language_SetCurrentLanguage) sets every item's name and description text
    /// after the game changes language. On game 1.5.x that hook can't attach, so the text stays as raw
    /// TINKERSSATCHEL_..._RENDERED tokens. When the hook guard sees the hook can't fit, this adds the same work as a
    /// postfix on the game's current Language.SetCurrentLanguage(string, bool): for every module, refresh its fixed text,
    /// then, if it is enabled, reinstall its language entries, and clear the language flag.
    /// </summary>
    public static class ItemTextRefresh
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        static bool applied, running;
        static FieldInfo allModules, langDirty;
        static MethodInfo refreshPermanent, getEnabled, getLanguageInstalled, uninstallLanguage, installLanguage;
        static readonly HashSet<string> failed = new HashSet<string>();
        public static int Refreshes;

        /// <summary>Called once by the hook guard, inside TinkersSatchel's Awake (the game is running by then).</summary>
        public static void OnLanguageHookRejected(Harmony h, Assembly mod)
        {
            if (applied) return;
            applied = true;
            var target = Preloader.GameAssembly()?.GetType("RoR2.Language")?.GetMethod("SetCurrentLanguage", Any, null,
                new[] { typeof(string), typeof(bool) }, null);
            if (target == null || !Init(mod))
            {
                Preloader.Log.LogWarning("Item text: the members it needs weren't found (TinkersSatchel or the game changed?), not applied");
                return;
            }
            PatchTarget(h, target);
            Preloader.Log.LogInfo("Item text: TinkersSatchel's language hook can't attach to this game version, so item names and descriptions are set after each language change instead");
        }

        public static bool Init(Assembly mod)
        {
            var module = mod.GetType(ItemSetupIsolation.ModuleType);
            var autoCfg = mod.GetType(AutoConfigUpdate.ConfigType);
            if (module == null || autoCfg == null) return false;
            allModules = module.GetField("allModules", Any);
            langDirty = autoCfg.GetField("globalLanguageDirty", Any);
            refreshPermanent = module.GetMethod("RefreshPermanentLanguage", Any, null, Type.EmptyTypes, null);
            getEnabled = module.GetProperty("enabled", Any)?.GetGetMethod(true);
            getLanguageInstalled = module.GetProperty("languageInstalled", Any)?.GetGetMethod(true);
            uninstallLanguage = module.GetMethod("UninstallLanguage", Any, null, Type.EmptyTypes, null);
            installLanguage = module.GetMethod("InstallLanguage", Any, null, Type.EmptyTypes, null);
            return allModules != null && langDirty != null && refreshPermanent != null && getEnabled != null
                && getLanguageInstalled != null && uninstallLanguage != null && installLanguage != null;
        }

        public static void PatchTarget(Harmony h, MethodBase target) =>
            h.Patch(target, postfix: new HarmonyMethod(typeof(ItemTextRefresh).GetMethod(nameof(Postfix), BindingFlags.NonPublic | BindingFlags.Static)));

        static void Postfix()
        {
            if (running) return;   // a module's refresh could change the language again; don't loop
            running = true;
            try
            {
                var modules = ((IEnumerable)allModules.GetValue(null))?.Cast<object>().ToList() ?? new List<object>();
                foreach (var m in modules)
                {
                    try
                    {
                        refreshPermanent.Invoke(m, null);
                        if ((bool)getEnabled.Invoke(m, null))
                        {
                            if ((bool)getLanguageInstalled.Invoke(m, null))
                                uninstallLanguage.Invoke(m, null);
                            installLanguage.Invoke(m, null);
                        }
                    }
                    catch (Exception e)
                    {
                        var name = m.GetType().Name;
                        if (failed.Add(name))
                        {
                            var inner = Preloader.Innermost(e);
                            Preloader.Log.LogWarning($"Item text: {name}'s text refresh threw and was skipped ({inner.GetType().Name}: {inner.Message})");
                        }
                    }
                }
                langDirty.SetValue(null, false);
                Refreshes++;
            }
            catch (Exception e)
            {
                if (failed.Add("<all>"))
                    Preloader.Log.LogError("Item text: the refresh failed (logged once): " + e);
            }
            finally
            {
                running = false;
            }
        }

        internal static void ResetForTest() { applied = running = false; failed.Clear(); Refreshes = 0; }
    }
}
