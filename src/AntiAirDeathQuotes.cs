using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Artifact of Anti-Air (called Artifact of Suppression in game, #40, off by default). Airborne players take five times
    /// the damage while it's on, and a death gets one of the game's ordinary random quotes. TinkersSatchel's author noted it
    /// should have its own. With this on, when the artifact is on and a player dies in the air, the game's ordinary random
    /// quote is swapped for one of three of this patch's lines, in chat and on the game-over screen. The game's special
    /// quotes (void death, fall damage, Shaped Glass, an attacker with its own quote, a missed parry) stay.
    /// - OnPlayerCharacterDeath prefix: the artifact is on and the victim isn't grounded, so a line is picked.
    /// - Chat.SendBroadcastChat prefix: the death message with an ordinary quote gets the picked line instead.
    /// - OnPlayerCharacterDeath postfix: the game-over screen's final message gets the same line.
    /// The quote is picked on the host; the lines themselves (Text) are added to the game's text on every PC that has this
    /// patch, whatever the setting, so each PC can show the host's quote.
    /// </summary>
    public static class AntiAirDeathQuotes
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public const string ArtifactType = "ThinkInvisible.TinkersSatchel.AntiAir", Token = "TKSATUP_DEATH_QUOTE_ANTIAIR_", Standard = "PLAYER_DEATH_QUOTE_";
        public static readonly string[] Lines =
        {
            "{0} should have stayed on the ground.",
            "{0} found out what Suppression means.",
            "{0} forgot that falling isn't flying.",
        };
        public static readonly string[] LinesYou =
        {
            "You should have stayed on the ground.",
            "You found out what Suppression means.",
            "You forgot that falling isn't flying.",
        };

        static object artifact;
        static MethodInfo isOn;
        static FieldInfo victimBody, baseToken;
        static Func<object, object> motorOf;
        static PropertyInfo grounded, masterController, finalMessage;
        static Type deathMessage;
        static string pending, swapped;
        static bool stopped;
        static readonly Random pick = new Random();
        /// <summary>Picks a line index (swapped by the offline checks).</summary>
        internal static Func<int, int> Pick = n => pick.Next(n);
        public static int Swaps;

        /// <summary>The lines as tokens: each one and its "_2P" form, which the game uses for the PC's own player.</summary>
        public static Dictionary<string, string> Tokens()
        {
            var d = new Dictionary<string, string>();
            for (int i = 0; i < Lines.Length; i++)
            {
                d[Token + i] = Lines[i];
                d[Token + i + "_2P"] = LinesYou[i];
            }
            return d;
        }

        /// <summary>Adds the lines to the game's text at the first run start, on every PC (setting or not).</summary>
        public static void Text(Assembly game) =>
            FirstRunStart.Then(game, "Anti-Air death quotes", () =>
            {
                var why = GameText.Add(game, Tokens());
                if (why != null) Preloader.Log.LogWarning($"Anti-Air death quotes: the lines weren't added to the game's text: {why}");
            });

        public static void Apply(Harmony h, Assembly mod, Assembly game) =>
            FirstRunStart.Then(game, "Anti-Air death quotes", () => Patch(h, mod, game));

        internal static void Patch(Harmony h, Assembly mod, Assembly game)
        {
            var type = mod?.GetType(ArtifactType);
            artifact = type == null ? null : BrokenDroneEffects.StaticInstance(type);
            isOn = null;
            for (var t = type; t != null && isOn == null; t = t.BaseType)
                isOn = t.GetMethod("IsActiveAndEnabled", Any | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
            if (artifact == null || isOn?.ReturnType != typeof(bool))
            {
                Preloader.Log.LogWarning("Anti-Air death quotes: Artifact of Anti-Air isn't there or isn't the expected shape (TinkersSatchel changed?), not applied");
                return;
            }
            var death = Resolve(game, out var send);
            if (death == null)
            {
                Preloader.Log.LogWarning("Anti-Air death quotes: the game's death messages aren't the expected shape (the game changed?), not applied");
                return;
            }
            stopped = false;
            h.Patch(death, prefix: new HarmonyMethod(typeof(AntiAirDeathQuotes).GetMethod(nameof(DeathPrefix), BindingFlags.NonPublic | BindingFlags.Static)),
                postfix: new HarmonyMethod(typeof(AntiAirDeathQuotes).GetMethod(nameof(DeathPostfix), BindingFlags.NonPublic | BindingFlags.Static)));
            h.Patch(send, prefix: new HarmonyMethod(typeof(AntiAirDeathQuotes).GetMethod(nameof(ChatPrefix), BindingFlags.NonPublic | BindingFlags.Static)));
            Preloader.Log.LogInfo($"Anti-Air death quotes: with Artifact of Suppression on, a player who dies in the air gets one of {Lines.Length} quotes of its own");
        }

        /// <summary>The game's OnPlayerCharacterDeath (null when the members aren't the expected shape) and the chat send.</summary>
        internal static MethodInfo Resolve(Assembly game, out MethodInfo send)
        {
            var manager = game?.GetType("RoR2.GlobalEventManager");
            var report = game?.GetType("RoR2.DamageReport");
            var user = game?.GetType("RoR2.NetworkUser");
            var chat = game?.GetType("RoR2.Chat");
            var body = game?.GetType("RoR2.CharacterBody");
            deathMessage = chat?.GetNestedType("PlayerDeathChatMessage", Any);
            var death = report == null || user == null ? null : manager?.GetMethod("OnPlayerCharacterDeath", Any | BindingFlags.DeclaredOnly, null, new[] { report, user }, null);
            send = chat?.GetMethods(BindingFlags.Public | BindingFlags.Static).FirstOrDefault(m => m.Name == "SendBroadcastChat" && m.GetParameters().Length == 1);
            victimBody = report?.GetField("victimBody", Any);
            baseToken = deathMessage?.GetField("baseToken", Any);
            var motorProperty = body?.GetProperty("characterMotor", Any);
            var motorField = body?.GetField("characterMotor", Any);
            motorOf = motorProperty != null ? (o => motorProperty.GetValue(o, null)) : motorField != null ? (Func<object, object>)(o => motorField.GetValue(o)) : null;
            var motorType = motorProperty?.PropertyType ?? motorField?.FieldType;
            grounded = motorType?.GetProperty("isGrounded", Any);
            masterController = user?.GetProperty("masterController", Any);
            finalMessage = masterController?.PropertyType.GetProperty("finalMessageTokenServer", Any);
            return death == null || send == null || !send.GetParameters()[0].ParameterType.IsAssignableFrom(deathMessage ?? typeof(void)) || victimBody?.FieldType != body
                || baseToken?.FieldType != typeof(string) || motorOf == null || grounded?.PropertyType != typeof(bool) || finalMessage?.PropertyType != typeof(string)
                || finalMessage.GetSetMethod(true) == null
                ? null : death;
        }

        /// <summary>An ordinary random quote: PLAYER_DEATH_QUOTE_ and a number.</summary>
        internal static bool IsStandard(string token) =>
            token != null && token.StartsWith(Standard, StringComparison.Ordinal) && token.Length > Standard.Length && token.Skip(Standard.Length).All(char.IsDigit);

        static void DeathPrefix(object __0)
        {
            pending = swapped = null;
            if (stopped || __0 == null) return;
            try
            {
                if (!(bool)isOn.Invoke(artifact, null)) return;
                var b = victimBody.GetValue(__0);
                var motor = b == null ? null : motorOf(b);
                if (motor == null || (bool)grounded.GetValue(motor, null)) return;
                pending = Token + Pick(Lines.Length);
            }
            catch (Exception e) { Stop(e); }
        }

        static void ChatPrefix(object __0)
        {
            if (pending == null || __0 == null || __0.GetType() != deathMessage) return;
            try
            {
                if (IsStandard(baseToken.GetValue(__0) as string))
                {
                    baseToken.SetValue(__0, pending);
                    swapped = pending;
                    Swaps++;
                }
            }
            catch (Exception e) { Stop(e); }
            finally { pending = null; }
        }

        static void DeathPostfix(object __1)
        {
            try
            {
                if (swapped == null || __1 == null) return;
                var mc = masterController.GetValue(__1, null);
                if (mc != null) finalMessage.SetValue(mc, swapped, null);
            }
            catch (Exception e) { Stop(e); }
            finally { pending = swapped = null; }
        }

        static void Stop(Exception e)
        {
            if (stopped) return;
            stopped = true;
            Preloader.Log.LogWarning($"Anti-Air death quotes: stopped: {Preloader.Innermost(e).Message} (said once); deaths get the game's quotes");
        }
    }
}
