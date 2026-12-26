using System;
using System.Collections.Generic;
using System.Reflection;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// This patch's own lines of game text (language tokens). They're added to the game's English text and to the current
    /// language, and again after every language change (a change can clear a language's text). A token is text every PC
    /// looks up for itself, so a line the host sends (a death quote) shows on every PC that has this patch.
    /// </summary>
    internal static class GameText
    {
        static readonly Dictionary<string, string> lines = new Dictionary<string, string>();
        static PropertyInfo current, english;
        static MethodInfo set;
        static bool hooked;

        /// <summary>Adds the lines; null when done, else why not.</summary>
        internal static string Add(Assembly game, IDictionary<string, string> tokens)
        {
            var language = game?.GetType("RoR2.Language");
            current = language?.GetProperty("currentLanguage", BindingFlags.Public | BindingFlags.Static);
            english = language?.GetProperty("english", BindingFlags.Public | BindingFlags.Static);
            set = language?.GetMethod("SetStringByToken", new[] { typeof(string), typeof(string) });
            var changed = language?.GetEvent("onCurrentLanguageChanged", BindingFlags.Public | BindingFlags.Static);
            if (current == null || english == null || set == null || changed?.EventHandlerType != typeof(Action))
                return "the game's text isn't the expected shape (the game changed?)";
            foreach (var t in tokens) lines[t.Key] = t.Value;
            if (!hooked)
            {
                changed.AddEventHandler(null, (Action)Write);
                hooked = true;
            }
            Write();
            return null;
        }

        static void Write()
        {
            try
            {
                var en = english.GetValue(null, null);
                var now = current.GetValue(null, null);
                foreach (var language in new[] { en, now == en ? null : now })
                {
                    if (language == null) continue;
                    foreach (var line in lines) set.Invoke(language, new object[] { line.Key, line.Value });
                }
            }
            catch (Exception e) { Preloader.Log.LogWarning($"Game text: adding this patch's lines failed: {Preloader.Innermost(e).Message}"); }
        }
    }
}
