using System;

namespace TinkersRevived
{
    // Pure decisions, free of game types so the offline harness can test them.
    public static class Rules
    {
        // The game's Extra Equipment count plus this plugin's hidden extra slots, never fewer than the game's.
        public static int AddSlots(int vanilla, int extra) => vanilla + Math.Max(0, extra);
    }
}
