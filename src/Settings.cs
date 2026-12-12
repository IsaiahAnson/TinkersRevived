using System.Collections.Generic;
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
            Gaps = "5. Unfinished item parts";

        public bool SkipOutdatedHooks = true, ItemSetupIsolation = true, ItemTextRefresh = true, AutoConfigUpdate = true,
            TauntStaleTarget = true, IcarusMissingMaster = true, HeadsetNoInventory = false, HandlerLookup = true, RemovedHookReplacements = true,
            WranglerRechargeBoost = true, GoFasterRexLaunch = true, DefibHealSources = true, ClawPurchaseEvent = true,
            BrokenDroneEffects = true;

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
            return s;
        }

        public IEnumerable<(string key, bool value)> Values() => new[]
        {
            ("SkipOutdatedHooks", SkipOutdatedHooks), ("ItemSetupIsolation", ItemSetupIsolation), ("HandlerLookup", HandlerLookup),
            ("ItemTextRefresh", ItemTextRefresh), ("AutoConfigUpdate", AutoConfigUpdate), ("TauntStaleTarget", TauntStaleTarget),
            ("IcarusMissingMaster", IcarusMissingMaster), ("HeadsetNoInventory", HeadsetNoInventory), ("RemovedHookReplacements", RemovedHookReplacements),
            ("WranglerRechargeBoost", WranglerRechargeBoost), ("GoFasterRexLaunch", GoFasterRexLaunch), ("DefibHealSources", DefibHealSources),
            ("ClawPurchaseEvent", ClawPurchaseEvent), ("BrokenDroneEffects", BrokenDroneEffects),
        };

        public string Summary() => "Settings: " + string.Join(", ", Values().Select(v => $"{v.key}={v.value}"));
    }
}
