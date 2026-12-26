using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// TinkersSatchel 6.0.1's AutoConfigModule.Update calls Language.SetCurrentLanguage(string). Game 1.5.x replaced it with
    /// SetCurrentLanguage(string, bool), so the method can't be compiled and the plugin's Update throws every frame once the
    /// game has loaded. A method that can't compile can't be patched either, so this takes over its only caller,
    /// TinkersSatchelPlugin.Update, and does the same work through reflection:
    ///   no active run   -> clear the stats and drops flags
    ///   stats flag      -> RecalculateStats on every living body
    ///   drops flag      -> Run.OnRuleBookUpdated, then Run.BuildDropTable
    ///   language flag   -> Language.SetCurrentLanguage(current, true), what the one-argument call did
    /// </summary>
    public static class AutoConfigUpdate
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public const string PluginType = "ThinkInvisible.TinkersSatchel.TinkersSatchelPlugin", ConfigType = "ThinkInvisible.TinkersSatchel.AutoConfigModule";

        /// <summary>Every game member the replacement uses: "Type kind name(parameters)". The harness checks each one
        /// against the real RoR2.dll, and Resolve looks them up from this same list.</summary>
        public static readonly string[] GameMembers =
        {
            "RoR2.RoR2Application property loadFinished",
            "RoR2.Run property instance",
            "RoR2.Run field networkRuleBookComponent",
            "RoR2.Run method OnRuleBookUpdated(RoR2.NetworkRuleBook)",
            "RoR2.Run method BuildDropTable()",
            "RoR2.CharacterMaster property readOnlyInstancesList",
            "RoR2.CharacterMaster property hasBody",
            "RoR2.CharacterMaster method GetBody()",
            "RoR2.CharacterBody property healthComponent",
            "RoR2.CharacterBody method RecalculateStats()",
            "RoR2.HealthComponent property alive",
            "RoR2.Language property currentLanguageName",
            "RoR2.Language method SetCurrentLanguage(System.String,System.Boolean)",
        };

        /// <summary>Where the game's types come from; the harness points this at its stand-ins.</summary>
        public static Func<Assembly> FindGame = Preloader.GameAssembly;
        /// <summary>Whether Run.instance is live and enabled; the harness swaps this, since Unity objects need the engine.</summary>
        public static Func<object, bool> RunActive;

        static FieldInfo statsDirty, dropsDirty, langDirty;
        static MemberInfo[] game;
        static bool reported;

        public static void Apply(Harmony h, Assembly mod)
        {
            var update = mod.GetType(PluginType)?.GetMethod("Update", Any);
            var autoCfg = mod.GetType(ConfigType);
            statsDirty = autoCfg?.GetField("globalStatsDirty", Any);
            dropsDirty = autoCfg?.GetField("globalDropsDirty", Any);
            langDirty = autoCfg?.GetField("globalLanguageDirty", Any);
            if (update == null || statsDirty == null || dropsDirty == null || langDirty == null)
            {
                Preloader.Log.LogWarning("Config update: TinkersSatchel's update members not found (TinkersSatchel changed?), not applied");
                return;
            }
            h.Patch(update, prefix: new HarmonyMethod(typeof(AutoConfigUpdate).GetMethod(nameof(Prefix), BindingFlags.NonPublic | BindingFlags.Static)));
            Preloader.Log.LogInfo("Config update: TinkersSatchel's per-frame config update now uses the game's two-argument language call");
        }

        static bool Prefix()
        {
            try
            {
                Tick();
            }
            catch (Exception e)
            {
                if (!reported)
                {
                    reported = true;
                    Preloader.Log.LogError("Config update: the replacement failed (logged once): " + e);
                }
            }
            return false;   // never run the original: it can't compile on this game version
        }

        static object Get(int i, object on) => game[i] is PropertyInfo p ? p.GetValue(on, null) : ((FieldInfo)game[i]).GetValue(on);
        static object Call(int i, object on, params object[] args) => ((MethodInfo)game[i]).Invoke(on, args);

        public static void Tick()
        {
            bool stats = (bool)statsDirty.GetValue(null), drops = (bool)dropsDirty.GetValue(null), lang = (bool)langDirty.GetValue(null);
            if (!stats && !drops && !lang)
                return;   // nothing to do, same as the original
            Resolve();
            if (!(bool)Get(0, null))
                return;   // TinkersSatchelPlugin.Update only calls AutoConfigModule.Update after loading finishes

            var run = Get(1, null);
            if (!(RunActive ?? DefaultRunActive)(run))
            {
                statsDirty.SetValue(null, false);
                dropsDirty.SetValue(null, false);
            }
            else
            {
                if (stats)
                {
                    statsDirty.SetValue(null, false);
                    var masters = ((IEnumerable)Get(5, null)).Cast<object>().ToList();   // copy first, like the original's ToList()
                    foreach (var m in masters)
                    {
                        if (!(bool)Get(6, m)) continue;
                        var body = Call(7, m);
                        var health = body == null ? null : Get(8, body);
                        if (health != null && (bool)Get(10, health))
                            Call(9, body);
                    }
                }
                if (drops)
                {
                    dropsDirty.SetValue(null, false);
                    Call(3, run, Get(2, run));
                    Call(4, run);
                }
            }
            if (lang)
            {
                langDirty.SetValue(null, false);
                Call(12, null, (string)Get(11, null), true);
            }
        }

        static bool DefaultRunActive(object run) =>
            run is UnityEngine.Behaviour b && b && b.isActiveAndEnabled;

        static void Resolve()
        {
            if (game != null) return;
            var asm = FindGame() ?? throw new InvalidOperationException("the RoR2 assembly isn't loaded");
            game = GameMembers.Select(spec => Find(asm, spec) ?? throw new MissingMemberException("game member not found: " + spec)).ToArray();
        }

        /// <summary>Finds "Type kind name(parameters)" in an assembly by reflection.</summary>
        public static MemberInfo Find(Assembly asm, string spec)
        {
            var parts = spec.Split(new[] { ' ' }, 3);
            var type = asm.GetType(parts[0]);
            if (type == null) return null;
            switch (parts[1])
            {
                case "property": return type.GetProperty(parts[2], Any);
                case "field": return type.GetField(parts[2], Any);
                case "method":
                    var name = parts[2].Substring(0, parts[2].IndexOf('('));
                    var args = parts[2].Substring(name.Length + 1).TrimEnd(')');
                    var wanted = args.Length == 0 ? new string[0] : args.Split(',');
                    return type.GetMethods(Any).FirstOrDefault(m => m.Name == name
                        && m.GetParameters().Select(p => p.ParameterType.FullName).SequenceEqual(wanted));
                default: return null;
            }
        }

        internal static void ResetForTest() { game = null; reported = false; }
    }
}
