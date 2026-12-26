// Mode "ideas": the Optional ideas section, all off by default. #36 Recombobulator stage price, #38 Speedispenser top-up,
// #40 Anti-Air death quotes (and the game text they add), #35 Cardboard Box preview. Each runs on the stand-ins in
// IdeaStandIns.cs; the preview's Unity work (meshes, materials, the blob light) needs the game, so the harness checks that
// it stops cleanly without it, and ties every member and asset key the four use to the real DLLs and the game's catalog.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Text.RegularExpressions;
using EntityStates.CaptainSupplyDrop;
using HarmonyLib;
using RoR2;
using ThinkInvisible.TinkersSatchel;
using TinkersSatchelUnofficialPatch;
using Cecil = Mono.Cecil;
using Cil = Mono.Cecil.Cil;

namespace PatchTest
{
    public static partial class Program
    {
        static void Ideas()
        {
            var me = typeof(Program).Assembly;
            var other = typeof(string).Assembly;
            RerollIdea(me, other);
            DispenserIdea(me, other);
            QuotesIdea(me, other);
            PreviewIdea(me, other);
            OptInIdeas(me, other);
            IdeasReal();
        }

        static bool HasPatch(MethodBase m)
        {
            var info = Harmony.GetPatchInfo(m);
            return info != null && info.Prefixes.Count + info.Postfixes.Count + info.Transpilers.Count > 0;
        }

        // ---------- #36 Recombobulator stage price ----------

        static void RerollIdea(Assembly me, Assembly other)
        {
            var h = new Harmony("patchtest.ideas.reroll");
            var reroll = typeof(Recombobulator).GetMethod("PerformEquipmentAction", Any);
            var start = typeof(MultiShopController).GetMethod("Start", Any);
            var run = new Run { difficultyCoefficient = 3f };
            Run.instance = run;
            var stage = Stage.instance = new Stage { entryDifficultyCoefficient = 2f };
            int now = run.GetDifficultyScaledCost(25, 3f), entry = run.GetDifficultyScaledCost(25, 2f);
            var rec = new Recombobulator { Spawned = new PurchaseInteraction { cost = 25 } };
            rec.Reroll();
            Check("reroll: unpatched, a reroll late in the stage is priced at the run's difficulty now, above the stage's own (the problem)",
                rec.Spawned.cost == now && now > entry);

            var one = typeof(Run).GetMethod("GetDifficultyScaledCost", new[] { typeof(int) });
            var two = typeof(Run).GetMethod("GetDifficultyScaledCost", new[] { typeof(int), typeof(float) });
            List<CodeInstruction> Code(params MethodInfo[] calls) =>
                calls.Select(c => new CodeInstruction(OpCodes.Callvirt, c)).Concat(new[] { new CodeInstruction(OpCodes.Ret) }).ToList();
            Check("reroll: a reroll with no one-parameter price call is refused (the two-parameter one doesn't count)",
                RerollStagePrice.Misfit(Code(two), out _) == "the reroll prices with GetDifficultyScaledCost 0 times, expected 1");
            Check("reroll: a reroll that prices twice is refused", RerollStagePrice.Misfit(Code(one, one), out _) == "the reroll prices with GetDifficultyScaledCost 2 times, expected 1");
            Check("reroll: one call is found where it is", RerollStagePrice.Misfit(Code(two, one), out int at) == null && at == 1);

            RerollStagePrice.Patch(h, other, me);
            Check("reroll: a TinkersSatchel without the Recombobulator gets one 'not applied' line and nothing is patched",
                CountLogged("Recombobulator stage price: Quantum Recombobulator's reroll isn't there or isn't the expected shape (TinkersSatchel changed?), not applied") == 1
                && !HasPatch(reroll) && !HasPatch(start));
            Check("reroll: a game without the price members is refused", RerollStagePrice.Resolve(other) == "the game's prices aren't the expected shape (the game changed?)");
            RerollStagePrice.Patch(h, me, other);
            Check("reroll: ...with its own line, and nothing is patched", Logged("Recombobulator stage price: the game's prices aren't the expected shape (the game changed?), not applied") && !HasPatch(reroll));
            Check("reroll: the 1.5.1-shaped members are found (both price overloads, Stage.instance and its entry difficulty, the multishop's base cost, cost and terminals, a terminal's cost)",
                RerollStagePrice.Resolve(me) == null);

            RerollStagePrice.FlagOf = (o, t) => ((MultiShopController)o).Components.TryGetValue(t, out var c) ? c : null;
            RerollStagePrice.TerminalsOf = s => ((MultiShopController)s).Terminals;
            RerollStagePrice.Patch(h, me, me);
            Check("reroll: patched on the reroll and the multishop start, with one line",
                Logged("Recombobulator stage price: a rerolled interactable or multishop is priced with the stage's entry difficulty, like the rest of the stage")
                && HasPatch(reroll) && HasPatch(start));
            rec.Spawned = new PurchaseInteraction { cost = 25 };
            rec.Reroll();
            Check("reroll: a rerolled interactable is priced at the stage's entry difficulty, like the stage's own", rec.Spawned.cost == entry);
            stage.entryDifficultyCoefficient = 0f;
            rec.Spawned = new PurchaseInteraction { cost = 25 };
            rec.Reroll();
            Check("reroll: a stage whose entry difficulty isn't set yet falls back to the current one (TinkersSatchel's price)", rec.Spawned.cost == now);
            Stage.instance = null;
            rec.Spawned = new PurchaseInteraction { cost = 25 };
            rec.Reroll();
            Check("reroll: so does no stage at all", rec.Spawned.cost == now);
            Stage.instance = stage;
            stage.entryDifficultyCoefficient = 2f;

            MultiShopController Shop()
            {
                var s = new MultiShopController();
                s.Terminals.Add(new PurchaseInteraction());
                s.Terminals.Add(new PurchaseInteraction());
                return s;
            }
            var own = Shop();
            own.Begin();
            Check("reroll: a multishop the stage spawned (no flag) keeps the game's price", own.Networkcost == now && own.Terminals.All(t => t.cost == now) && RerollStagePrice.Repriced == 0);
            var rolled = Shop();
            rec.Spawned = null;
            rec.SpawnedShop = rolled;
            rec.Reroll();
            rolled.Begin();
            Check("reroll: a rerolled multishop and both terminals get the stage's price right after the game's start",
                rolled.Networkcost == entry && rolled.Terminals.All(t => t.cost == entry) && RerollStagePrice.Repriced == 1);
            Run.instance = null;
            var early = Shop();
            rec.SpawnedShop = early;
            Run.instance = run;
            rec.Reroll();
            Run.instance = null;
            early.Begin();
            Check("reroll: with no run (the game's start returns then), nothing is priced", early.Networkcost == 0 && RerollStagePrice.Repriced == 1);
            Run.instance = run;
            RerollStagePrice.FlagOf = (o, t) => throw new InvalidOperationException("stand-in failure");
            var late = Shop();
            bool ran = NoThrow(() => late.Begin()) && NoThrow(() => Shop().Begin());
            Check("reroll: a multishop lookup that throws stops the repricing with one line; the game's own price stays",
                ran && CountLogged("Recombobulator stage price: pricing a rerolled multishop stopped: stand-in failure (said once)") == 1 && late.Networkcost == now);
            h.UnpatchSelf();
            RerollStagePrice.FlagOf = null;
            RerollStagePrice.TerminalsOf = null;
            rec.SpawnedShop = null;
            rec.Spawned = new PurchaseInteraction { cost = 25 };
            rec.Reroll();
            Check("reroll: unpatched again, the reroll is TinkersSatchel's price", rec.Spawned.cost == now);
        }

        // ---------- #38 Speedispenser top-up ----------

        static void DispenserIdea(Assembly me, Assembly other)
        {
            var h = new Harmony("patchtest.ideas.dispenser");
            var interact = typeof(EngiUtilitySpeedispenser.DispenserMainState).GetMethod("GetInteractability");
            var buff = new BuffDef { buffIndex = (BuffIndex)42 };
            EngiUtilitySpeedispenser.instance = new EngiUtilitySpeedispenser { speedBuff = buff };
            var energy = new GenericEnergyComponent { energy = 1.5f };
            var state = new EngiUtilitySpeedispenser.DispenserMainState { Energy = energy };
            var body = new CharacterBody();
            var you = new Interactor { Body = body };
            body.AddTimedBuff(buff, 15f);
            body.Timed(buff).timer = 9f;
            Check("dispenser: unpatched, with the boost on, the dispenser refuses however much it holds (the problem)",
                state.GetInteractability(you) == Interactability.ConditionsNotMet && state.GetContextString(you) == "Can't take speed boost\n(Don't be greedy!)");

            bool Near(float a, float b) => Math.Abs(a - b) < 1e-4f;
            Check("dispenser: the price is the used part of a charge: 6 s of 15 used is 0.4", Near(SpeedispenserTopUp.CostFor(9f, 15f), 0.4f));
            Check("dispenser: nothing used costs the 0.1 minimum, all used a whole charge, and more left than the length (a longer boost) the minimum",
                Near(SpeedispenserTopUp.CostFor(15f, 15f), 0.1f) && Near(SpeedispenserTopUp.CostFor(0f, 15f), 1f) && Near(SpeedispenserTopUp.CostFor(20f, 15f), 0.1f));

            SpeedispenserTopUp.Patch(h, other, me);
            Check("dispenser: a TinkersSatchel without the Speedispenser gets one 'not applied' line and nothing is patched",
                CountLogged("Speedispenser top-up: Speedispenser's dispenser isn't there or isn't the expected shape (TinkersSatchel changed?), not applied") == 1 && !HasPatch(interact));
            EngiUtilitySpeedispenser.instance = null;
            SpeedispenserTopUp.Patch(h, me, me);
            Check("dispenser: the skill's module not set up (the skill off) gets the same line", CountLogged("Speedispenser top-up: Speedispenser's dispenser isn't there") == 2 && !HasPatch(interact));
            EngiUtilitySpeedispenser.instance = new EngiUtilitySpeedispenser { speedBuff = buff };
            SpeedispenserTopUp.Patch(h, me, other);
            Check("dispenser: a game without the buff and charge members gets its own line and nothing is patched",
                Logged("Speedispenser top-up: the game's buffs or the dispenser's charges aren't the expected shape (the game changed?), not applied") && !HasPatch(interact));

            SpeedispenserTopUp.BodyOf = a => (a as Interactor)?.Body;
            SpeedispenserTopUp.Patch(h, me, me);
            Check("dispenser: patched with one line", Logged("Speedispenser top-up: while the speed boost is on, the dispenser tops it up for the used part of a charge (at least 0.1)") && HasPatch(interact));
            energy.energy = 0.6f;
            Check("dispenser: with the boost on and 0.6 of a charge, 6 s used: the top-up is offered", state.GetInteractability(you) == Interactability.Available
                && state.GetContextString(you) == SpeedispenserTopUp.Prompt);
            state.OnInteractionBegin(you);
            Check("dispenser: the top-up takes 0.4 of a charge and starts the boost over at 15 s, as one boost",
                Near(energy.energy, 0.2f) && body.Timed(buff).timer == 15f && SpeedispenserTopUp.TopUps == 1 && body.Buffs.Count(b => b == buff) == 1);
            body.Timed(buff).timer = 3f;
            Check("dispenser: when the top-up (0.8 here) costs more than it holds, it refuses as before",
                state.GetInteractability(you) == Interactability.ConditionsNotMet && state.GetContextString(you) == "Charging");
            energy.energy = 1.5f;
            state.OnInteractionBegin(you);
            Check("dispenser: holding more than a charge, the top-up still takes only its part", Near(energy.energy, 0.7f) && SpeedispenserTopUp.TopUps == 2);

            energy.energy = 1f;
            var fresh = new CharacterBody();
            var them = new Interactor { Body = fresh };
            Check("dispenser: without the boost and a full charge, it's the dispenser's own offer", state.GetInteractability(them) == Interactability.Available
                && state.GetContextString(them) == "Take speed boost");
            state.OnInteractionBegin(them);
            Check("dispenser: ...which takes the whole charge for a new 15 s boost", Near(energy.energy, 0f) && fresh.Timed(buff)?.timer == 15f && SpeedispenserTopUp.TopUps == 2);
            energy.energy = 0.5f;
            Check("dispenser: without the boost and half a charge, still charging, as before", state.GetInteractability(new Interactor { Body = new CharacterBody() }) == Interactability.ConditionsNotMet);
            var client = new CharacterBody();
            client.AddBuff(buff);
            energy.energy = 0.15f;
            Check("dispenser: where the seconds left aren't known (another player's PC has no timed entry), the top-up is offered from the 0.1 minimum",
                Near(SpeedispenserTopUp.Cost(client, buff), 0.1f) && state.GetInteractability(new Interactor { Body = client }) == Interactability.Available);
            Check("dispenser: an interactor with no body stays disabled", state.GetInteractability(new Interactor()) == Interactability.Disabled);

            SpeedispenserTopUp.BodyOf = a => throw new InvalidOperationException("stand-in failure");
            energy.energy = 0.6f;
            body.Timed(buff).timer = 9f;
            bool ran = NoThrow(() => state.GetInteractability(you)) && NoThrow(() => state.GetContextString(you)) && NoThrow(() => state.OnInteractionBegin(you));
            Check("dispenser: a body lookup that throws stops the top-up with one line; the dispenser answers and works as before",
                ran && CountLogged("Speedispenser top-up: stopped: stand-in failure (said once); the dispenser works as before") == 1
                && state.GetInteractability(you) == Interactability.ConditionsNotMet && SpeedispenserTopUp.TopUps == 2);
            h.UnpatchSelf();
            SpeedispenserTopUp.BodyOf = null;
        }

        // ---------- #40 Anti-Air death quotes ----------

        static void QuotesIdea(Assembly me, Assembly other)
        {
            var h = new Harmony("patchtest.ideas.quotes");
            var death = typeof(GlobalEventManager).GetMethod("OnPlayerCharacterDeath", Any);
            var send = typeof(Chat).GetMethod("SendBroadcastChat", new[] { typeof(ChatMessageBase) });
            string T = AntiAirDeathQuotes.Token;
            var tokens = AntiAirDeathQuotes.Tokens();
            Check("quotes: three lines, each with its _2P form, the one the game shows the player who died",
                tokens.Count == 6 && Enumerable.Range(0, 3).All(i => tokens[T + i] == AntiAirDeathQuotes.Lines[i] && tokens[T + i + "_2P"] == AntiAirDeathQuotes.LinesYou[i]));
            Check("quotes: the lines take the game's form ('{0} ...' for others, 'You ...' for the player), the same words in both",
                AntiAirDeathQuotes.Lines.All(l => l.StartsWith("{0} ")) && AntiAirDeathQuotes.LinesYou.All(l => l.StartsWith("You "))
                && AntiAirDeathQuotes.Lines.Select(l => l.Substring(4)).SequenceEqual(AntiAirDeathQuotes.LinesYou.Select(l => l.Substring(4))));
            Check("quotes: only the ordinary random quotes count as standard (not void, fall damage, Shaped Glass or missed parry)",
                AntiAirDeathQuotes.IsStandard("PLAYER_DEATH_QUOTE_0") && AntiAirDeathQuotes.IsStandard("PLAYER_DEATH_QUOTE_36")
                && new[] { "PLAYER_DEATH_QUOTE_VOIDDEATH", "PLAYER_DEATH_QUOTE_FALLDAMAGE_2", "PLAYER_DEATH_QUOTE_BRITTLEDEATH", "PLAYER_DEATH_QUOTE_MISSEDPARRY",
                    "PLAYER_DEATH_QUOTE_", "SOME_MOD_QUOTE_3", null }.All(t => !AntiAirDeathQuotes.IsStandard(t)));

            // ---------- the game text, on every PC ----------
            Check("text: a game without the text members is refused", GameText.Add(other, tokens) == "the game's text isn't the expected shape (the game changed?)");
            var en = new Language { Name = "en" };
            var fr = new Language { Name = "fr" };
            Language.english = Language.currentLanguage = en;
            Language.Sets = 0;
            AntiAirDeathQuotes.Text(me);
            Check("text: the lines wait for the first run start", en.Strings.Count == 0);
            Run.RaiseRunStart(new Run());
            Check("text: at the first run start they go into English, once while English is the language", en.Strings.Count == 6 && Language.Sets == 6
                && en.Strings[T + "2_2P"] == AntiAirDeathQuotes.LinesYou[2]);
            Language.currentLanguage = fr;
            en.Strings.Clear();
            Language.RaiseChanged();
            Check("text: after a language change they're added again, to English (the fallback) and to the new language", en.Strings.Count == 6 && fr.Strings.Count == 6);
            GameText.Add(me, tokens);
            Language.Sets = 0;
            Language.RaiseChanged();
            Check("text: adding again doesn't hook the language change twice", Language.Sets == 12);
            Language.english = Language.currentLanguage = null;

            // ---------- the swap, on the host ----------
            AntiAirDeathQuotes.Patch(h, other, me);
            Check("quotes: a TinkersSatchel without the artifact gets one 'not applied' line and nothing is patched",
                CountLogged("Anti-Air death quotes: Artifact of Anti-Air isn't there or isn't the expected shape (TinkersSatchel changed?), not applied") == 1 && !HasPatch(death));
            var artifact = AntiAir.instance = new AntiAir();
            Check("quotes: a game without the death members is refused", AntiAirDeathQuotes.Resolve(other, out _) == null);
            AntiAirDeathQuotes.Patch(h, me, other);
            Check("quotes: ...with its own line, and nothing is patched", Logged("Anti-Air death quotes: the game's death messages aren't the expected shape (the game changed?), not applied") && !HasPatch(death));
            Check("quotes: the 1.5.1-shaped members are found (the private death handler, the one-parameter chat send, the death message, motor, master)",
                AntiAirDeathQuotes.Resolve(me, out var found) == death && found == send);
            var pick = AntiAirDeathQuotes.Pick;
            AntiAirDeathQuotes.Pick = n => n - 2;
            AntiAirDeathQuotes.Patch(h, me, me);
            Check("quotes: patched with one line", Logged("Anti-Air death quotes: with Artifact of Suppression on, a player who dies in the air gets one of 3 quotes of its own")
                && HasPatch(death) && HasPatch(send));

            var user = new NetworkUser();
            DamageReport Fall(bool grounded) => new DamageReport { victimBody = new CharacterBody { characterMotor = new CharacterMotor { Grounded = grounded } } };
            string Said() => ((SubjectChatMessage)Chat.Sent.Last()).baseToken;
            string Final() => user.masterController.finalMessageTokenServer;
            GlobalEventManager.Picks = "PLAYER_DEATH_QUOTE_7";
            GlobalEventManager.Die(Fall(false), user);
            Check("quotes: with the artifact off, a death in the air keeps the game's quote", Said() == "PLAYER_DEATH_QUOTE_7" && Final() == "PLAYER_DEATH_QUOTE_7" && AntiAirDeathQuotes.Swaps == 0);
            artifact.On = true;
            GlobalEventManager.Die(Fall(true), user);
            Check("quotes: with it on, a death on the ground keeps the game's quote", Said() == "PLAYER_DEATH_QUOTE_7" && Final() == "PLAYER_DEATH_QUOTE_7");
            GlobalEventManager.Die(Fall(false), user);
            Check("quotes: with it on, a death in the air gets the picked line, in chat and on the game-over screen", Said() == T + "1" && Final() == T + "1" && AntiAirDeathQuotes.Swaps == 1);
            foreach (var special in new[] { "PLAYER_DEATH_QUOTE_VOIDDEATH", "PLAYER_DEATH_QUOTE_BRITTLEDEATH", "PLAYER_DEATH_QUOTE_MISSEDPARRY" })
            {
                GlobalEventManager.Picks = special;
                GlobalEventManager.Die(Fall(false), user);
            }
            Check("quotes: the game's special quotes stay, in the air too", Said() == "PLAYER_DEATH_QUOTE_MISSEDPARRY" && Final() == "PLAYER_DEATH_QUOTE_MISSEDPARRY" && AntiAirDeathQuotes.Swaps == 1);
            GlobalEventManager.Picks = "PLAYER_DEATH_QUOTE_7";
            GlobalEventManager.Die(new DamageReport { victimBody = new CharacterBody() }, user);
            GlobalEventManager.Die(new DamageReport(), user);
            Check("quotes: a body with no motor, or no body, keeps the game's quote", Said() == "PLAYER_DEATH_QUOTE_7" && Final() == "PLAYER_DEATH_QUOTE_7" && AntiAirDeathQuotes.Swaps == 1);
            Chat.SendBroadcastChat(new Chat.PlayerDeathChatMessage { baseToken = "PLAYER_DEATH_QUOTE_3" });
            Check("quotes: a death message sent outside a death isn't touched", Said() == "PLAYER_DEATH_QUOTE_3");
            CharacterMotor.ThrowGrounded = true;
            bool ran = NoThrow(() => GlobalEventManager.Die(Fall(false), user)) && NoThrow(() => GlobalEventManager.Die(Fall(false), user));
            CharacterMotor.ThrowGrounded = false;
            GlobalEventManager.Die(Fall(false), user);
            Check("quotes: a body check that throws stops the quotes with one line; deaths go out with the game's quote",
                ran && CountLogged("Anti-Air death quotes: stopped: stand-in failure (said once); deaths get the game's quotes") == 1
                && Said() == "PLAYER_DEATH_QUOTE_7" && Final() == "PLAYER_DEATH_QUOTE_7" && AntiAirDeathQuotes.Swaps == 1);
            h.UnpatchSelf();
            AntiAirDeathQuotes.Pick = pick;
            AntiAir.instance = null;
        }

        // ---------- #35 Cardboard Box preview ----------

        static void PreviewIdea(Assembly me, Assembly other)
        {
            var h = new Harmony("patchtest.ideas.preview");
            var handler = typeof(PackBox).GetMethod("EquipmentSlot_UpdateTargets", Any);
            PackBox.instance = null;
            Check("preview: no Cardboard Box instance (the box off) is refused", PackBoxGhost.Resolve(me, me) == null);
            PackBoxGhost.Patch(h, me, me);
            Check("preview: ...with one 'not applied' line, and nothing is patched",
                CountLogged("Cardboard Box preview: Cardboard Box's placing or the game's equipment targets aren't the expected shape (TinkersSatchel or the game changed?), not applied") == 1
                && !HasPatch(handler));
            var box = new PackBox();
            PackBox.instance = box;
            Check("preview: a game without the equipment-target members is refused", PackBoxGhost.Resolve(me, other) == null);
            Check("preview: TinkersSatchel's target update and the 1.5.1-shaped members are found", PackBoxGhost.Resolve(me, me) == handler);
            PackBoxGhost.Patch(h, me, me);
            Check("preview: with the game's assets not loadable (as here), one line names the blueprint materials and nothing is patched",
                Logged("Cardboard Box preview: the game's Engineer blueprint materials didn't load (the game changed?), not applied") && !HasPatch(handler));

            var seen = new List<(string what, object packed, object spot)>();
            PackBoxGhost.ComponentOf = (o, t) => ((CharacterBody)o).Components.TryGetValue(t, out var c) ? c : null;
            PackBoxGhost.Show = (slot, packed, spot, ok) => seen.Add((ok ? "ok" : "bad", packed, spot));
            PackBoxGhost.Hide = slot => seen.Add(("hide", null, null));
            PackBoxGhost.Install(h, handler);
            Check("preview: the hook goes on TinkersSatchel's own target update", HasPatch(handler));
            var body = new CharacterBody();
            var slotOf = new EquipmentSlot { characterBody = body, Authority = true };
            PackBox.Nearest = new object();
            box.UpdateTargets(slotOf);
            Check("preview: with nothing boxed (aiming at what to pack), no preview", seen.Count == 1 && seen[0].what == "hide");
            var tracker = (PackBoxTracker)body.Components[typeof(PackBoxTracker)];
            var turret = new object();
            tracker.packedObject = turret;
            seen.Clear();
            box.UpdateTargets(slotOf);
            Check("preview: holding something with the aim on good ground, the preview shows it at the ground target, in the 'ok' look",
                seen.Count == 1 && seen[0].what == "ok" && ReferenceEquals(seen[0].packed, turret) && ReferenceEquals(seen[0].spot, tracker.groundTarget));
            PackBox.CanPlace = false;
            box.UpdateTargets(slotOf);
            Check("preview: on ground it can't be placed on, the 'invalid' look", seen.Last().what == "bad" && ReferenceEquals(seen.Last().spot, tracker.groundTarget));
            PackBox.HitGround = false;
            box.UpdateTargets(slotOf);
            Check("preview: with the aim off the ground (no arrow), no preview", seen.Last().what == "hide" && !slotOf.TheIndicator.active);
            PackBox.CanPlace = PackBox.HitGround = true;
            slotOf.Authority = false;
            seen.Clear();
            box.UpdateTargets(slotOf);
            Check("preview: another player's slot on this PC (no authority) gets nothing, shown or hidden", seen.Count == 0 && slotOf.TheIndicator.active);
            slotOf.Authority = true;
            PackBoxGhost.ComponentOf = (o, t) => throw new InvalidOperationException("stand-in failure");
            bool ran = NoThrow(() => box.UpdateTargets(slotOf)) && NoThrow(() => box.UpdateTargets(slotOf));
            Check("preview: a lookup that throws stops the preview with one line; the box's own targeting still runs",
                ran && CountLogged("Cardboard Box preview: stopped: stand-in failure (said once)") == 1 && seen.Count == 0 && slotOf.TheIndicator.active
                && ReferenceEquals(slotOf.TheIndicator.targetTransform, tracker.groundTarget));
            h.UnpatchSelf();
            PackBoxGhost.ComponentOf = null;
            PackBoxGhost.Show = null;
            PackBoxGhost.Hide = null;

            var ours = ReadDll(typeof(PackBoxGhost).Assembly.Location);
            var ghost = ours.GetType("TinkersSatchelUnofficialPatch.PackBoxGhost");
            Check("preview: it only reads the box's state and changes nothing about the placing (no field or property writes outside its own preview)",
                ghost.Methods.Where(x => x.Name == "UpdatePostfix").SelectMany(Body).All(i => i.OpCode.Code != Cil.Code.Stfld
                    && !(i.Operand is Cecil.MethodReference r && (r.Name == "SetValue" || r.Name.StartsWith("set_")))));
            var preview = ghost.NestedTypes.FirstOrDefault(t => t.Name == "Preview");
            Check("preview: the preview object removes itself when nothing shows it for a few frames, and frees the meshes it baked",
                preview?.BaseType?.FullName == "UnityEngine.MonoBehaviour" && Calls(Method(preview, "LateUpdate")).Any(c => c.Name == "Destroy")
                && Calls(Method(preview, "OnDestroy")).Any(c => c.Name == "Destroy"));
            Check("preview: its parts cast no shadows and use the blueprint material only", Calls(Method(ghost, "AddParts")).Any(c => c.Name == "set_shadowCastingMode")
                && Calls(Method(preview, "Paint")).Any(c => c.Name == "set_sharedMaterials"));
        }

        // ---------- the real DLLs ----------

        static void IdeasReal()
        {
            Real("ideas real: TinkersSatchel", Plugin("TinkersSatchel.dll"), m =>
            {
                var rec = m.GetType(RerollStagePrice.ItemType);
                var act = Method(rec, RerollStagePrice.Action);
                Check("reroll real: PerformEquipmentAction prices with Run.GetDifficultyScaledCost(int) exactly once (what the patch swaps)",
                    Calls(act).Count(c => c.Name == RerollStagePrice.Scaled && c.DeclaringType.FullName == "RoR2.Run" && Params(c) == "System.Int32") == 1
                    && !Calls(act).Any(c => c.Name == RerollStagePrice.Scaled && c.Parameters.Count == 2));
                Check("reroll real: it flags the new object and a multishop's terminals (RecombobulatorFlag), read from terminalGameObjects",
                    m.GetType(RerollStagePrice.FlagType) != null
                    && Calls(act).Count(c => c is Cecil.GenericInstanceMethod g && g.Name == "AddComponent" && g.GenericArguments[0].FullName == RerollStagePrice.FlagType) >= 2
                    && Body(act).Any(i => i.Operand is Cecil.FieldReference f && f.Name == "terminalGameObjects"));

                var disp = m.GetType("ThinkInvisible.TinkersSatchel.EngiUtilitySpeedispenser");
                var st = disp?.NestedTypes.FirstOrDefault(t => t.Name == "DispenserMainState");
                var gi = Method(st, "GetInteractability");
                Check("dispenser real: GetInteractability(Interactor) returns RoR2.Interactability, refusing on less than a charge or the boost already on",
                    gi?.ReturnType.FullName == "RoR2.Interactability" && Params(gi) == "RoR2.Interactor" && Calls(gi).Any(c => c.Name == "HasBuff") && Calls(gi).Any(c => c.Name == "get_energy")
                    && Body(gi).Any(i => i.OpCode.Code == Cil.Code.Ldc_R4 && (float)i.Operand == 1f));
                var begin = Method(st, "OnInteractionBegin");
                Check("dispenser real: OnInteractionBegin takes 1 charge and gives the buff for 15 s (the numbers the top-up uses)",
                    Calls(begin).Any(c => c.Name == "TakeEnergy") && Calls(begin).Any(c => c.Name == "AddTimedBuff" && Params(c) == "RoR2.BuffDef,System.Single")
                    && Body(begin).Any(i => i.OpCode.Code == Cil.Code.Ldc_R4 && (float)i.Operand == SpeedispenserTopUp.Duration));
                var ctx = Method(st, "GetContextString");
                Check("dispenser real: GetContextString asks GetInteractability, so the offered top-up gets the normal prompt, which the patch then replaces",
                    ctx?.ReturnType.FullName == "System.String" && Calls(ctx).Any(c => c.Name == "GetInteractability"));
                var setup = disp?.Methods.FirstOrDefault(x => Body(x).Any(i => i.OpCode.Code == Cil.Code.Ldstr && (string)i.Operand == "TKSATEngiSpeedispenserBuff"));
                Check("dispenser real: speedBuff is a BuffDef property, made not to stack (so AddTimedBuff restarts its timer)",
                    disp?.Properties.Any(p => p.Name == SpeedispenserTopUp.BuffProperty && p.PropertyType.FullName == "RoR2.BuffDef") == true
                    && Body(setup).Any(i => i.OpCode.Code == Cil.Code.Callvirt && ((Cecil.MethodReference)i.Operand).Name == "set_canStack" || i.OpCode.Code == Cil.Code.Stfld && ((Cecil.FieldReference)i.Operand).Name == "canStack"));
                var stBase = st?.BaseType?.FullName;
                Check("dispenser real: the dispenser's state is the game's Captain supply drop main state", stBase == "EntityStates.CaptainSupplyDrop.BaseMainState");

                var anti = m.GetType(AntiAirDeathQuotes.ArtifactType);
                Check("quotes real: AntiAir is a TILER2 artifact whose damage boost counts a player as in the air when the motor isn't grounded (the patch's test too)",
                    anti?.BaseType?.Name == "Artifact`1" && anti.Methods.Any(x => Calls(x).Any(c => c.Name == "get_isGrounded")));

                var box = m.GetType(PackBoxGhost.ItemType);
                var upd = Method(box, PackBoxGhost.Handler);
                Check("preview real: EquipmentSlot_UpdateTargets(orig, EquipmentSlot, EquipmentIndex, bool) is there",
                    upd != null && upd.Parameters.Count == 4 && upd.Parameters[1].ParameterType.FullName == "RoR2.EquipmentSlot");
                Check("preview real: while placing it points the indicator at the ground target, with the ok or bad arrow, and turns it on when there's a target",
                    Body(upd).Any(i => i.OpCode.Code == Cil.Code.Ldfld && ((Cecil.FieldReference)i.Operand).Name == "groundTarget")
                    && Body(upd).Any(i => i.OpCode.Code == Cil.Code.Stfld && ((Cecil.FieldReference)i.Operand).Name == "targetTransform")
                    && Body(upd).Any(i => i.OpCode.Code == Cil.Code.Ldfld && ((Cecil.FieldReference)i.Operand).Name == "placeIndicatorPrefab")
                    && Body(upd).Any(i => i.OpCode.Code == Cil.Code.Ldfld && ((Cecil.FieldReference)i.Operand).Name == "placeIndicatorBadPrefab")
                    && Calls(upd).Any(c => c.Name == "set_visualizerPrefab") && Calls(upd).Any(c => c.Name == "set_active"));
                Check("preview real: the box hooks the game's UpdateTargets with it", box?.Methods.Any(x => Calls(x).Any(c => c.Name == "add_UpdateTargets")) == true);
                var tracker = m.GetType(PackBoxGhost.TrackerType);
                var handlerT = m.GetType(PackBoxGhost.HandlerType);
                string FieldType(Cecil.TypeDefinition t, string n) => t?.Fields.FirstOrDefault(f => f.Name == n)?.FieldType.FullName;
                Check("preview real: the tracker's packedObject is a GameObject and groundTarget a Transform; the indicator prefabs are GameObjects",
                    FieldType(tracker, "packedObject") == "UnityEngine.GameObject" && FieldType(tracker, "groundTarget") == "UnityEngine.Transform"
                    && FieldType(box, "placeIndicatorPrefab") == "UnityEngine.GameObject");
                Check("preview real: what was packed with it is in PackBoxHandler.auxiliaryPackedObjects, a GameObject dictionary",
                    FieldType(handlerT, "auxiliaryPackedObjects")?.StartsWith("System.Collections.Generic.Dictionary`2<UnityEngine.GameObject,") == true);
                var pack = Method(handlerT, "LateUpdate");
                Check("preview real: packing turns off the object, each object packed with it and the first model under each (what the preview counts as shown)",
                    Calls(pack).Count(c => c.Name == "SetActive") >= 3 && Calls(pack).Any(c => c.Name == "get_modelTransform")
                    && Calls(pack).Any(c => c.Name == "GetComponentInChildren") && !Calls(pack).Any(c => c.Name == "set_enabled"));
                Check("preview real: placing puts a body's core above the ground by its core-to-foot height and anything else at the spot (the preview's offset)",
                    handlerT?.Methods.Any(x => Calls(x).Any(c => c.Name == "get_corePosition") && Calls(x).Any(c => c.Name == "get_footPosition")
                        && Calls(x).Any(c => c.Name == "CalculateSafeGroundPosition")) == true);
                var ours = ReadDll(typeof(PackBoxGhost).Assembly.Location).GetType("TinkersSatchelUnofficialPatch.PackBoxGhost");
                Check("preview real: the preview's part check skips the top and its model (both turned off by packing) and still drops parts that were off before",
                    Method(ours, "Shown")?.Parameters.Count == 3 && Calls(Method(ours, "AddParts")).Any(c => c.Name == "Shown") && Calls(Method(ours, "Build")).Count(c => c.Name == "ModelOf") == 2
                    && Calls(Method(ours, "AddParts")).Any(c => c.Name == "get_enabled"));
            });

            Real("ideas real: the game's members", GameDll("RoR2.dll"), gm =>
            {
                Cecil.TypeDefinition T(string n) => gm.GetType(n);
                Cecil.TypeDefinition Up(Cecil.TypeReference r) => r?.Resolve();
                string Prop(string type, string n) => T(type)?.Properties.FirstOrDefault(p => p.Name == n)?.PropertyType.FullName;
                string Fld(string type, string n) => T(type)?.Fields.FirstOrDefault(f => f.Name == n)?.FieldType.FullName;
                bool Has(string type, string name, string ps, string ret = null) =>
                    T(type)?.Methods.Any(x => x.Name == name && Params(x) == ps && (ret == null || x.ReturnType.FullName == ret)) == true;

                Check("reroll real: Run.GetDifficultyScaledCost(int) and (int, float) both return int", Has("RoR2.Run", "GetDifficultyScaledCost", "System.Int32", "System.Int32")
                    && Has("RoR2.Run", "GetDifficultyScaledCost", "System.Int32,System.Single", "System.Int32"));
                Check("reroll real: Stage.instance and the float entryDifficultyCoefficient, set from the run's difficulty when the stage starts",
                    Prop("RoR2.Stage", "instance") == "RoR2.Stage" && Prop("RoR2.Stage", "entryDifficultyCoefficient") == "System.Single"
                    // Start is a coroutine, so its code is in a nested state machine.
                    && (T("RoR2.Stage")?.NestedTypes.Where(n => n.Name.Contains("Start")).SelectMany(n => n.Methods) ?? Enumerable.Empty<Cecil.MethodDefinition>())
                        .Any(x => Calls(x).Any(c => c.Name == "set_entryDifficultyCoefficient")
                            && Body(x).Any(i => i.Operand is Cecil.MemberReference r && (r.Name == "difficultyCoefficient" || r.Name == "get_difficultyCoefficient"))));
                var shop = T("RoR2.MultiShopController");
                Check("reroll real: the multishop's int baseCost, GameObject[] terminalGameObjects and int Networkcost; PurchaseInteraction.Networkcost is an int",
                    Fld("RoR2.MultiShopController", "baseCost") == "System.Int32" && Fld("RoR2.MultiShopController", "terminalGameObjects") == "UnityEngine.GameObject[]"
                    && Prop("RoR2.MultiShopController", "Networkcost") == "System.Int32" && Prop("RoR2.PurchaseInteraction", "Networkcost") == "System.Int32");
                Check("reroll real: its Start prices it at the current difficulty and copies the price to the terminals, which Awake already made",
                    Calls(Method(shop, "Start")).Any(c => c.Name == "GetDifficultyScaledCost" && c.Parameters.Count == 1)
                    && Calls(Method(shop, "Start")).Count(c => c.Name == "set_Networkcost") >= 2 && Calls(Method(shop, "Awake")).Any(c => c.Name == "CreateTerminals"));

                var flags = T("RoR2.Interactability");
                long V(string n) => Convert.ToInt64(flags?.Fields.FirstOrDefault(f => f.Name == n)?.Constant ?? -1);
                Check("dispenser real: Interactability is ConditionsNotMet = 1, Available = 2", V("ConditionsNotMet") == 1 && V("Available") == 2);
                var timed = T("RoR2.CharacterBody")?.NestedTypes.FirstOrDefault(t => t.Name == "TimedBuff");
                Check("dispenser real: CharacterBody.timedBuffs is a List<TimedBuff>, each with buffIndex, timer and totalDuration",
                    Fld("RoR2.CharacterBody", "timedBuffs") == "System.Collections.Generic.List`1<RoR2.CharacterBody/TimedBuff>"
                    && timed?.Fields.Any(f => f.Name == "buffIndex" && f.FieldType.FullName == "RoR2.BuffIndex") == true
                    && timed.Fields.Any(f => f.Name == "timer" && f.FieldType.FullName == "System.Single") && timed.Fields.Any(f => f.Name == "totalDuration" && f.FieldType.FullName == "System.Single"));
                Check("dispenser real: AddTimedBuff(BuffDef, float), HasBuff(BuffDef) and the BuffDef.buffIndex property",
                    Has("RoR2.CharacterBody", "AddTimedBuff", "RoR2.BuffDef,System.Single") && Has("RoR2.CharacterBody", "HasBuff", "RoR2.BuffDef", "System.Boolean")
                    && Prop("RoR2.BuffDef", "buffIndex") == "RoR2.BuffIndex");
                Check("dispenser real: GenericEnergyComponent's float energy and bool TakeEnergy(float); the supply drop state's energyComponent",
                    Prop("RoR2.GenericEnergyComponent", "energy") == "System.Single" && Has("RoR2.GenericEnergyComponent", "TakeEnergy", "System.Single", "System.Boolean")
                    && Fld("EntityStates.CaptainSupplyDrop.BaseCaptainSupplyDropState", "energyComponent") == "RoR2.GenericEnergyComponent"
                    && Up(T("EntityStates.CaptainSupplyDrop.BaseMainState")?.BaseType)?.FullName == "EntityStates.CaptainSupplyDrop.BaseCaptainSupplyDropState");

                var gem = T("RoR2.GlobalEventManager");
                var death = gem?.Methods.FirstOrDefault(x => x.Name == "OnPlayerCharacterDeath" && Params(x) == "RoR2.DamageReport,RoR2.NetworkUser");
                var code = Body(death).ToList();
                int final = code.FindIndex(i => i.Operand is Cecil.MethodReference r && r.Name == "set_finalMessageTokenServer");
                int chat = code.FindIndex(i => i.Operand is Cecil.MethodReference r && r.Name == "SendBroadcastChat");
                Check("quotes real: OnPlayerCharacterDeath(DamageReport, NetworkUser) sets the game-over message, then sends one PlayerDeathChatMessage with the one-parameter send",
                    death != null && final >= 0 && chat > final && code.Count(i => i.Operand is Cecil.MethodReference r && r.Name == "SendBroadcastChat") == 1
                    && Params((Cecil.MethodReference)code[chat].Operand) == "RoR2.ChatMessageBase"
                    && code.Any(i => i.OpCode.Code == Cil.Code.Newobj && ((Cecil.MethodReference)i.Operand).DeclaringType.Name == "PlayerDeathChatMessage")
                    && code.Any(i => i.OpCode.Code == Cil.Code.Stfld && ((Cecil.FieldReference)i.Operand).Name == "baseToken"));
                Check("quotes real: the ordinary quotes are PLAYER_DEATH_QUOTE_ and a number; fall damage has its own PLAYER_DEATH_QUOTE_FALLDAMAGE_ set",
                    // The lists are built in lambdas of the static setup, so the strings are in the nested closure class.
                    gem.Methods.Concat(gem.NestedTypes.SelectMany(n => n.Methods)).SelectMany(Body).Any(i => i.OpCode.Code == Cil.Code.Ldstr && (string)i.Operand == "PLAYER_DEATH_QUOTE_")
                    && gem.Methods.Concat(gem.NestedTypes.SelectMany(n => n.Methods)).SelectMany(Body).Any(i => i.OpCode.Code == Cil.Code.Ldstr && (string)i.Operand == "PLAYER_DEATH_QUOTE_FALLDAMAGE_"));
                var subject = T("RoR2.SubjectChatMessage");
                Check("quotes real: baseToken is a string on SubjectChatMessage, whose resolved token adds _2P for the PC's own player",
                    subject?.Fields.Any(f => f.Name == "baseToken" && f.IsPublic && f.FieldType.FullName == "System.String") == true
                    && subject.Methods.SelectMany(Body).Any(i => i.OpCode.Code == Cil.Code.Ldstr && (string)i.Operand == "_2P"));
                Check("quotes real: NetworkUser.masterController and its settable finalMessageTokenServer string",
                    Prop("RoR2.NetworkUser", "masterController") == "RoR2.PlayerCharacterMasterController"
                    && T("RoR2.PlayerCharacterMasterController")?.Properties.Any(p => p.Name == "finalMessageTokenServer" && p.PropertyType.FullName == "System.String" && p.SetMethod != null) == true);
                Check("quotes real: DamageReport.victimBody, CharacterBody.characterMotor and CharacterMotor.isGrounded",
                    Fld("RoR2.DamageReport", "victimBody") == "RoR2.CharacterBody"
                    && (Prop("RoR2.CharacterBody", "characterMotor") ?? Fld("RoR2.CharacterBody", "characterMotor")) == "RoR2.CharacterMotor"
                    && Prop("RoR2.CharacterMotor", "isGrounded") == "System.Boolean");
                var lang = T("RoR2.Language");
                Check("text real: Language.english and currentLanguage, SetStringByToken(string, string) and the onCurrentLanguageChanged Action",
                    Prop("RoR2.Language", "english") == "RoR2.Language" && Prop("RoR2.Language", "currentLanguage") == "RoR2.Language"
                    && Has("RoR2.Language", "SetStringByToken", "System.String,System.String") && lang?.Events.Any(e => e.Name == "onCurrentLanguageChanged" && e.EventType.FullName == "System.Action") == true);

                var slot = T("RoR2.EquipmentSlot");
                Check("preview real: EquipmentSlot's bool hasEffectiveAuthority, its Indicator targetIndicator and characterBody; Update runs UpdateTargets",
                    Fld("RoR2.EquipmentSlot", "hasEffectiveAuthority") == "System.Boolean" && Fld("RoR2.EquipmentSlot", "targetIndicator") == "RoR2.Indicator"
                    && Prop("RoR2.EquipmentSlot", "characterBody") == "RoR2.CharacterBody" && Calls(Method(slot, "Update")).Any(c => c.Name == "UpdateTargets"));
                Check("preview real: Indicator's Transform targetTransform, bool active and GameObject visualizerPrefab",
                    Fld("RoR2.Indicator", "targetTransform") == "UnityEngine.Transform" && Prop("RoR2.Indicator", "active") == "System.Boolean"
                    && Prop("RoR2.Indicator", "visualizerPrefab") == "UnityEngine.GameObject");
                Check("preview real: ModelLocator.modelTransform and CharacterBody's corePosition and footPosition",
                    Prop("RoR2.ModelLocator", "modelTransform") == "UnityEngine.Transform" && Prop("RoR2.CharacterBody", "corePosition") == "UnityEngine.Vector3"
                    && Prop("RoR2.CharacterBody", "footPosition") == "UnityEngine.Vector3");
            });

            var catalog = managed == null ? null : Path.GetFullPath(Path.Combine(managed, @"..\StreamingAssets\aa\catalog.json"));
            if (catalog == null || !File.Exists(catalog)) Skip("ideas real: the game's asset catalog: file not found");
            else
            {
                var text = File.ReadAllText(catalog);
                var keyData = Regex.Match(text, "\"m_KeyDataString\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
                var keys = keyData.Length == 0 ? "" : Encoding.ASCII.GetString(Convert.FromBase64String(keyData));
                var missing = new[] { PackBoxGhost.OkKey, PackBoxGhost.BadKey, PackBoxGhost.BlueprintKey }.Where(k => !keys.Contains(k)).ToList();
                foreach (var k in missing) Console.WriteLine("      not an Addressables key: " + k);
                Check("preview real: the Engineer blueprint's two materials and its prefab are Addressables keys in the game's catalog", keys.Length > 0 && missing.Count == 0);
            }
        }
    }
}
