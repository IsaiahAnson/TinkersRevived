using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;

namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// The patch's settings file, BepInEx\config\Mentalize.TinkersSatchelUnofficialPatch.cfg. Sections are numbered because
    /// BepInEx sorts them by name. Every PC in a multiplayer game needs the patch, because TinkersSatchel's items must load
    /// the same way on each one; the notes below say where each change matters.
    /// </summary>
    public sealed class Settings
    {
        public const string FileName = "Mentalize.TinkersSatchelUnofficialPatch.cfg";
        public const string Loading = "1. Loading", Text = "2. Item text and config", Stale = "3. Missing targets", Removed = "4. Removed hooks",
            Gaps = "5. Unfinished item parts", GoFaster = "6. Go Faster", Visuals = "7. Missing visuals", Ideas = "8. Optional ideas";

        public bool SkipOutdatedHooks = true, ItemSetupIsolation = true, ItemTextRefresh = true, AutoConfigUpdate = true,
            TauntStaleTarget = true, IcarusMissingMaster = true, HeadsetNoInventory = false, HandlerLookup = true, RemovedHookReplacements = true,
            WranglerRechargeBoost = true, GoFasterRexLaunch = true, DefibHealSources = true, ClawPurchaseEvent = true,
            BrokenDroneEffects = true, NautilusExactSelfHit = true, PinballPhaseRound = true, GoFasterHuntressBlink = true, GoFasterSurvivorBoosts = true, GoFasterIceWallLaunchPad = false,
            TauntVisuals = true, ChestplateMaterial = true, PackBoxClosedIcon = true, NewSurvivorDisplays = true,
            RecombobulatorStagePrice = false, SpeedispenserTopUp = false, AntiAirDeathQuotes = false, PackBoxGhost = false,
            PinballVelocityLead = false, WranglerAimAssist = false;

        /// <summary>The Go Faster numbers, by key (see Numbers).</summary>
        public readonly Dictionary<string, float> Fracs = Numbers.ToDictionary(n => n.key, n => n.value);

        public static Settings Defaults() => new Settings();

        /// <summary>Every setting: section, key, default, description. The harness checks the file against this list.</summary>
        public static readonly (string section, string key, bool value, string description)[] All =
        {
            (Loading, "SkipOutdatedHooks", true,
                "When one of TinkersSatchel's hooks doesn't match game 1.5.x (its language hook, Timelost Rum's item link and Unstable Bomb's " +
                "zone hook in our pack), skip that one hook and log it, instead of letting the error stop TinkersSatchel's setup. " +
                "Removing a hook that was skipped is ignored the same way. Every PC."),
            (Loading, "ItemSetupIsolation", true,
                "Run each item's setup steps on their own, so an item whose setup throws is logged and skipped and the items after it still load. Every PC."),
            (Loading, "HandlerLookup", true,
                "When MonoMod looks up one of TinkersSatchel's hook handlers, find it by name, so one method that can't load on game 1.5.x doesn't " +
                "stop the other hooks in the same item. In our pack this brings back Timelost Rum's void link to Mug. Every PC."),
            (Text, "ItemTextRefresh", true,
                "Set TinkersSatchel's item names and descriptions again after each language change, the step its skipped language hook used to do, " +
                "so they show as text instead of TINKERSSATCHEL_..._RENDERED tokens. Every PC."),
            (Text, "AutoConfigUpdate", true,
                "Replace TinkersSatchel's per-frame config update, which calls a language method game 1.5.x no longer has, with one that does the " +
                "same work through the new method. Without it, that update throws an error every frame once the game has loaded. Every PC."),
            (Stale, "TauntStaleTarget", true,
                "When a taunted enemy's current target has no body left, clear that target before TinkersSatchel's taunt tick reads it. " +
                "Matters on the host, where enemy AI runs."),
            (Stale, "IcarusMissingMaster", true,
                "When a hit's attacker has no master, read its luck as zero in the Icarus ignite roll instead of throwing. Host only: damage events run there."),
            (Stale, "HeadsetNoInventory", false,
                "Skip the Headset item's per-tick work on bodies with no inventory. Off by default: the saving hasn't been measured. Every PC."),
            (Removed, "RemovedHookReplacements", true,
                "Give the items that use a hook game 1.5.x removed or changed a replacement on the method the game uses now: Golden Gear, Wrangler, " +
                "Pack Box, Go Faster, Mug and Timelost Rum (their install is rebuilt without the removed hook) and Unstable Bomb. The items still " +
                "have to be turned on in TinkersSatchel's own config. Needs ItemSetupIsolation and HandlerLookup. Every PC."),
            (Removed, "WranglerRechargeBoost", true,
                "How Wrangler's replacement changes the skill recharge of the turrets and drones it reaches. On: recharge runs 1.4 times as fast " +
                "at one stack (+0.4 per extra stack), the same bonus the item gives their attack speed. Off: TinkersSatchel 6.0.1's own numbers, " +
                "which multiply recharge by 0.4 at one stack and so slow it down. Only used with RemovedHookReplacements. Every PC."),
            (Gaps, "GoFasterRexLaunch", true,
                "Go-Faster Stripes on REX: TinkersSatchel's boost raised the launch speed of DIRECTIVE: Disperse and Bramble Volley by only the " +
                "square root of the boost (1.41 times at one stack). On: the launch speed rises by the whole boost, as the item's config text " +
                "gives it (2 times at one stack with the default numbers). Only REX's own launch in the air changes: the game gives no launch " +
                "from the ground, and the push on enemies is untouched. Every PC: each REX's launch runs on its player's PC."),
            (Gaps, "DefibHealSources", true,
                "Defibrillator: four heal sources had none of its hooks around them, so they never crit or rolled with the wrong body. On: each " +
                "rolls for the body that caused the heal: a Drone command's healing nova (the drone), a minion that heals its owner by hitting " +
                "(the minion), Remote Caffeinator sodas (the body that bought them) and the Nameless boss health bar healing itself. Host only: heals run there."),
            (Gaps, "ClawPurchaseEvent", true,
                "Lemurian's Claw: run the game's global purchase event when the Claw buys a chest, as a normal purchase does, so anything that " +
                "reacts to every purchase sees the Claw's too. Host only: the Claw's purchase runs there."),
            (Gaps, "BrokenDroneEffects", true,
                "Broken Bulwark Drone: TinkersSatchel's broken drone has no smoke or sparks. On: it gets a copy of the game's own broken-drone " +
                "smoke and sparks, taken from the broken Gunner Drone. Visuals only. Every PC: each PC spawns its own copy of the drone."),
            (Gaps, "NautilusExactSelfHit", true,
                "Nautilus Protocol: a detonation should cost the pinged drone 50% of its maximum health, as the item's text says, but the self-hit " +
                "also went through the drone's own damage items and debuffs (Crowbar, Focus Crystal, Delicate Watch, Death Mark and others), so a " +
                "drone holding items (Engineer's turrets copy his) lost more. On: the self-hit skips the game's damage sum and takes exactly 50% " +
                "of the drone's full health (health plus shield). The blast on enemies is unchanged. Host only: detonations run there."),
            (Gaps, "PinballPhaseRound", true,
                "Pinball Wizard on Commando's Phase Round: the round never bounced; it only got Pinball's melee roll, a ball fired from Commando. " +
                "On: the first enemy each round passes through starts Pinball's bullet bounces, the same as a bullet's hit (with TinkersSatchel's " +
                "numbers: up to 3 bounces, +2 per stack, each needing a 15% roll and dealing half the round's damage to another enemy in sight " +
                "within 200 m), and the melee ball no longer rolls for it. Host only: the round's hits run there."),
            (GoFaster, "GoFasterHuntressBlink", true,
                "Go-Faster Stripes on Huntress: TinkersSatchel looks up Blink and Phase Blink by names game 1.5.x no longer uses, so both got " +
                "their own Go-Faster boost and the generic speed buff on top. On: both count as handled, so they get only their own boost. " +
                "Matters on the host, where the generic buff is given."),
            (GoFaster, "GoFasterSurvivorBoosts", true,
                "Go-Faster Stripes on Railgunner, Void Fiend, Seeker, CHEF, False Son, Drifter and Operator: TinkersSatchel gives their utility " +
                "skills only its generic speed buff. On: each listed skill moves its user further or faster by 1 + BuffFrac x its number below x " +
                "stacks, and no longer gets the generic buff. Movement only: no extra damage or push on enemies. Every PC: each player's skill " +
                "moves them on their own PC; Railgunner's push and fall-damage protection come from the host."),
            (GoFaster, "GoFasterIceWallLaunchPad", false,
                "Go-Faster Stripes on Artificer: instead of teleporting her onto her Ice Wall, each pillar becomes a launch pad while it lasts. " +
                "Any player who runs into it is thrown up and forward along their heading (25 m/s up and 15 m/s forward at one stack), with air " +
                "control and no fall damage, at most once every 0.75 s. Enemies aren't launched. Only walls whose Artificer holds Go-Faster " +
                "Stripes get pads. Off by default: the teleport stays. Every PC: each PC launches its own player; the host gives the fall-damage protection."),
            (Visuals, "TauntVisuals", true,
                "Taunt (from Macho Moustache, Engineer's Chaff and the Bulwark Drone): TinkersSatchel shows it with the game's plain white " +
                "crossed-swords icon and no marker. On: the debuff shows the game's War Cry face in the taunt colour, and each taunted enemy " +
                "gets a copy of Merc's Expose ring in that colour while the debuff lasts. Visuals only. Every PC: each PC shows it from the debuff the host syncs."),
            (Visuals, "ChestplateMaterial", true,
                "Chestplate: TinkersSatchel gives its plate the game's small-chest material, which forces shiny spots onto it. On: the plate " +
                "gets a copy of that material with the forced shine off. Visuals only. Every PC."),
            (Visuals, "PackBoxClosedIcon", true,
                "Cardboard Box: while it holds something, the equipment slot shows a closed-box picture with no background. On: the picture " +
                "is drawn over the game's equipment background, like the open-box icon. The boxed ally's card keeps its picture. Needs " +
                "RemovedHookReplacements, which shows it. Visuals only. Every PC."),
            (Visuals, "NewSurvivorDisplays", true,
                "Item displays on newer survivors: TinkersSatchel shows its items on the 13 survivors it knew, and on none of the ones added " +
                "since. On: Seeker shows each TinkersSatchel item it holds, placed by hand in game. Set up as TinkersSatchel sets up its " +
                "items. Visuals only. Every PC: each PC builds its own displays."),
            (Ideas, "RecombobulatorStagePrice", false,
                "Quantum Recombobulator: a rerolled interactable is priced with the run's difficulty at the moment of the reroll, so late in a " +
                "stage it costs more than the stage's own chests. On: it gets the price the rest of the stage has (the difficulty when the " +
                "stage began), and so do a rerolled multishop's terminals. Off by default: it changes prices. Host only: prices are set there."),
            (Ideas, "SpeedispenserTopUp", false,
                "Engineer's Speedispenser: while you have its speed boost, the dispenser won't give another. On: it tops the boost back up to " +
                "15 s for the part of a charge you used, at least 0.1 of a charge. Off by default: it changes balance. The host works out the " +
                "price and gives the boost; each PC's own setting decides whether its player sees the top-up prompt."),
            (Ideas, "AntiAirDeathQuotes", false,
                "Artifact of Suppression: a player who dies in the air gets one of the game's ordinary death quotes. On: with the artifact on, " +
                "such a death gets one of three quotes of its own, in chat and on the game-over screen. The game's special quotes stay. " +
                "Off by default. The host picks the quote; every PC with this patch can show it, whatever its setting."),
            (Ideas, "PackBoxGhost", false,
                "Cardboard Box: while placing, only a floating arrow shows where the boxed object will land. On: a see-through copy of it " +
                "stands at the landing spot in the game's Engineer blueprint look (red when it can't be placed). Off by default. Needs " +
                "RemovedHookReplacements, which loads the box. Visuals only, for the PC's own player. Every PC."),
            (Ideas, "PinballVelocityLead", false,
                "Pinball Wizard: bouncing projectiles aim straight at where a target is now. On: bounces lead moving targets using the " +
                "target's velocity (capped at 2 s ahead) at the projectile's original speed. Off by default. Every PC."),
            (Ideas, "WranglerAimAssist", false,
                "RC Controller: boosted drones and turrets aim strictly under your crosshair. On: when an enemy is within 8 degrees of " +
                "your aim ray (up to 200 m, in line of sight), boosted drones track that enemy instead. Off by default. Every PC."),
        };

        /// <summary>The Go Faster numbers: section, key, default, description. Each is a frac in 1 + BuffFrac x frac x stacks.</summary>
        public static readonly (string section, string key, float value, string description)[] Numbers =
        {
            (GoFaster, "RailgunnerConcussionFrac", 0.5f, "Railgunner's Concussion Device: how much her own push from the mine grows per stack. Host."),
            (GoFaster, "VoidFiendTrespassFrac", 0.5f, "Void Fiend's Trespass (both forms): how much the blink speed grows per stack, same duration, so it goes further. Every PC."),
            (GoFaster, "SeekerSojournFrac", 0.35f, "Seeker's Sojourn: how much the vehicle's speed grows per stack. Every PC."),
            (GoFaster, "SeekerReprieveFrac", 0.35f, "Seeker's Reprieve: how much the vehicle's speed grows per stack. Every PC."),
            (GoFaster, "ChefRollFrac", 0.5f, "CHEF's Roll (all three states): how much the roll speed grows per stack. Every PC."),
            (GoFaster, "ChefOilSpillFrac", 0.5f, "CHEF's Oil Spill: how much the bounce distance grows per stack, same height. Every PC."),
            (GoFaster, "FalseSonStepFrac", 0.5f, "False Son's Step of the Brothers: how much the dash distance grows per stack. Every PC."),
            (GoFaster, "FalseSonMeridiansWillFrac", 0.25f, "False Son's Meridian's Will: how much the teleport range grows per stack. Every PC."),
            (GoFaster, "DrifterRepossessFrac", 0.5f, "Drifter's Repossess: how much the leap distance grows per stack. Every PC."),
            (GoFaster, "DrifterTornadoSlamFrac", 0.5f, "Drifter's Tornado Slam: how much the spin travel grows per stack. Every PC."),
            (GoFaster, "OperatorAscentFrac", 0.5f, "Operator's Ascent Protocol (and its repeat): how much the leap and sideways glide grow per stack. Every PC."),
            (GoFaster, "IceWallLaunchFrac", 0.5f, "Ice Wall launch pad: how much the launch grows per stack after the first (capped at double). Only with GoFasterIceWallLaunchPad. Every PC."),
        };

        public static Settings Load(string path)
        {
            var file = new ConfigFile(path, true);
            var s = new Settings();
            var values = All.ToDictionary(e => e.key, e => file.Bind(e.section, e.key, e.value, e.description).Value);
            s.SkipOutdatedHooks = values["SkipOutdatedHooks"];
            s.ItemSetupIsolation = values["ItemSetupIsolation"];
            s.ItemTextRefresh = values["ItemTextRefresh"];
            s.AutoConfigUpdate = values["AutoConfigUpdate"];
            s.TauntStaleTarget = values["TauntStaleTarget"];
            s.IcarusMissingMaster = values["IcarusMissingMaster"];
            s.HeadsetNoInventory = values["HeadsetNoInventory"];
            s.HandlerLookup = values["HandlerLookup"];
            s.RemovedHookReplacements = values["RemovedHookReplacements"];
            s.WranglerRechargeBoost = values["WranglerRechargeBoost"];
            s.GoFasterRexLaunch = values["GoFasterRexLaunch"];
            s.DefibHealSources = values["DefibHealSources"];
            s.ClawPurchaseEvent = values["ClawPurchaseEvent"];
            s.BrokenDroneEffects = values["BrokenDroneEffects"];
            s.NautilusExactSelfHit = values["NautilusExactSelfHit"];
            s.PinballPhaseRound = values["PinballPhaseRound"];
            s.GoFasterHuntressBlink = values["GoFasterHuntressBlink"];
            s.GoFasterSurvivorBoosts = values["GoFasterSurvivorBoosts"];
            s.GoFasterIceWallLaunchPad = values["GoFasterIceWallLaunchPad"];
            s.TauntVisuals = values["TauntVisuals"];
            s.ChestplateMaterial = values["ChestplateMaterial"];
            s.PackBoxClosedIcon = values["PackBoxClosedIcon"];
            s.NewSurvivorDisplays = values["NewSurvivorDisplays"];
            s.RecombobulatorStagePrice = values["RecombobulatorStagePrice"];
            s.SpeedispenserTopUp = values["SpeedispenserTopUp"];
            s.AntiAirDeathQuotes = values["AntiAirDeathQuotes"];
            s.PackBoxGhost = values["PackBoxGhost"];
            s.PinballVelocityLead = values["PinballVelocityLead"];
            s.WranglerAimAssist = values["WranglerAimAssist"];
            foreach (var n in Numbers)
                s.Fracs[n.key] = Math.Max(0f, file.Bind(n.section, n.key, n.value,
                    new ConfigDescription(n.description, new AcceptableValueRange<float>(0f, 10f))).Value);
            return s;
        }

        public IEnumerable<(string key, bool value)> Values() => new[]
        {
            ("SkipOutdatedHooks", SkipOutdatedHooks), ("ItemSetupIsolation", ItemSetupIsolation), ("HandlerLookup", HandlerLookup),
            ("ItemTextRefresh", ItemTextRefresh), ("AutoConfigUpdate", AutoConfigUpdate), ("TauntStaleTarget", TauntStaleTarget),
            ("IcarusMissingMaster", IcarusMissingMaster), ("HeadsetNoInventory", HeadsetNoInventory), ("RemovedHookReplacements", RemovedHookReplacements),
            ("WranglerRechargeBoost", WranglerRechargeBoost), ("GoFasterRexLaunch", GoFasterRexLaunch), ("DefibHealSources", DefibHealSources),
            ("ClawPurchaseEvent", ClawPurchaseEvent), ("BrokenDroneEffects", BrokenDroneEffects),
            ("NautilusExactSelfHit", NautilusExactSelfHit), ("PinballPhaseRound", PinballPhaseRound), ("GoFasterHuntressBlink", GoFasterHuntressBlink),
            ("GoFasterSurvivorBoosts", GoFasterSurvivorBoosts), ("GoFasterIceWallLaunchPad", GoFasterIceWallLaunchPad),
            ("TauntVisuals", TauntVisuals), ("ChestplateMaterial", ChestplateMaterial), ("PackBoxClosedIcon", PackBoxClosedIcon), ("NewSurvivorDisplays", NewSurvivorDisplays),
            ("RecombobulatorStagePrice", RecombobulatorStagePrice), ("SpeedispenserTopUp", SpeedispenserTopUp),
            ("AntiAirDeathQuotes", AntiAirDeathQuotes), ("PackBoxGhost", PackBoxGhost),
            ("PinballVelocityLead", PinballVelocityLead), ("WranglerAimAssist", WranglerAimAssist),
        };

        public string Summary() => "Settings: " + string.Join(", ", Values().Select(v => $"{v.key}={v.value}"))
            + "; Go Faster numbers: " + string.Join(", ", Numbers.Select(n => $"{n.key}={Fracs[n.key].ToString(CultureInfo.InvariantCulture)}"));
    }
}
