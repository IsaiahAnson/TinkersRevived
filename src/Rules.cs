using System;

namespace TinkersRevived
{
    // Pure decisions, free of game types so the offline harness can test them.
    public static class Rules
    {
        // The game's Extra Equipment count plus this plugin's hidden extra slots, never fewer than the game's.
        public static int AddSlots(int vanilla, int extra) => vanilla + Math.Max(0, extra);

        // Artifact of Reconfiguration empties a player's equipment after use. Drones and AI keep theirs, and
        // equipment that transforms on use (the game swaps it right after) is left for the game.
        public static bool ShouldEmpty(bool active, bool isPlayer, bool transforms) => active && isPlayer && !transforms;

        public static string Description(int extraSlots)
        {
            int slots = 1 + Math.Max(0, extraSlots);
            return $"Start with {slots} equipment slot{(slots == 1 ? "" : "s")}. "
                 + "Equipment is used up instead of recharging, and equipment barrels are more common.";
        }
    }
}
