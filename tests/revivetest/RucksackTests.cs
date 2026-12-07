// Scavenger's Rucksack: the pure rules (RucksackRules), then the game facts they rely on, read from the real RoR2.dll,
// then the shape of the built plugin.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TinkersRevived;
using Cecil = Mono.Cecil;
using Cil = Mono.Cecil.Cil;

namespace ReviveTest
{
    public static partial class Program
    {
        static void RucksackMode()
        {
            // Which object counts as a Scavenger's backpack
            Check("IsScavBackpack: the normal backpack", RucksackRules.IsScavBackpack("ScavBackpack(Clone)"));
            foreach (var name in new[] { "ScavLunarBackpack(Clone)", "ScavBackpack", "scavbackpack(clone)", "", null })
                Check("IsScavBackpack is false for " + (name ?? "null"), !RucksackRules.IsScavBackpack(name));
            // The drop roll: roll is in [0,1), replaced when roll < chance
            Check("ShouldReplaceDrop: under the chance", RucksackRules.ShouldReplaceDrop(true, true, 0.04f, 0.05f));
            Check("ShouldReplaceDrop: at the chance is no", !RucksackRules.ShouldReplaceDrop(true, true, 0.05f, 0.05f));
            Check("ShouldReplaceDrop: chance 1 always", RucksackRules.ShouldReplaceDrop(true, true, 0.999f, 1f));
            Check("ShouldReplaceDrop: chance 0 never", !RucksackRules.ShouldReplaceDrop(true, true, 0f, 0f));
            Check("ShouldReplaceDrop: never when off", !RucksackRules.ShouldReplaceDrop(false, true, 0f, 1f));
            Check("ShouldReplaceDrop: never for another chest", !RucksackRules.ShouldReplaceDrop(true, false, 0f, 1f));
            // Extra equipment sets: the artifact's counter plus the Rucksacks when on
            Check("ExtraSets", RucksackRules.ExtraSets(2, 3, true) == 5 && RucksackRules.ExtraSets(2, 3, false) == 2
                && RucksackRules.ExtraSets(0, 1, true) == 1 && RucksackRules.ExtraSets(0, -1, true) == 0 && RucksackRules.ExtraSets(-1, 0, true) == 0);
            // Queue a use, then check it on a later tick
            Check("ShouldQueue: on, holds one, a real use", RucksackRules.ShouldQueue(true, 1, false));
            Check("ShouldQueue is false when off, with none held, or for a use that isn't real",
                !RucksackRules.ShouldQueue(false, 1, false) && !RucksackRules.ShouldQueue(true, 0, false) && !RucksackRules.ShouldQueue(true, 1, true));
            Check("IsDue: only on a later tick", !RucksackRules.IsDue(10f, 10f) && RucksackRules.IsDue(10f, 10.02f) && !RucksackRules.IsDue(10f, 9.98f));
            // Whether to rummage
            Check("NeedsRummage: no charges left", RucksackRules.NeedsRummage(true, 1, true, false, 0));
            Check("NeedsRummage: equipment gone (the artifact emptied it)", RucksackRules.NeedsRummage(true, 1, true, true, 0));
            foreach (var (why, ok) in new[] {
                ("off", RucksackRules.NeedsRummage(false, 1, true, false, 0)),
                ("no Rucksack held", RucksackRules.NeedsRummage(true, 0, true, false, 0)),
                ("the used set is no longer active", RucksackRules.NeedsRummage(true, 1, false, false, 0)),
                ("a charge is left (Fuel Cell)", RucksackRules.NeedsRummage(true, 1, true, false, 1)) })
                Check("NeedsRummage is false when " + why, !ok);
            // The next charged set: forward from current, wrapping, never current itself
            Check("NextChargedSet: forward", RucksackRules.NextChargedSet(0, new[] { false, true, true }) == 1);
            Check("NextChargedSet: wraps", RucksackRules.NextChargedSet(1, new[] { true, false, false }) == 0);
            Check("NextChargedSet: skips uncharged, wrapping", RucksackRules.NextChargedSet(2, new[] { false, true, false }) == 1);
            Check("NextChargedSet: only the current set is ready", RucksackRules.NextChargedSet(0, new[] { true, false, false }) == -1);
            Check("NextChargedSet: one set, or none", RucksackRules.NextChargedSet(0, new[] { false }) == -1 && RucksackRules.NextChargedSet(0, new bool[0]) == -1);
            Check("NextChargedSet: a current past the end searches every set", RucksackRules.NextChargedSet(5, new[] { false, true, false }) == 1);
            // Text
            Check("Description names the extra set per stack", RucksackRules.Description.Contains("+1") && RucksackRules.Description.Contains("per stack"));
            Check("DropLine", RucksackRules.DropLine == "Rucksack: a Scavenger backpack drop became a Scavenger's Rucksack");
            Check("RummageLine counts sets from 1", RucksackRules.RummageLine("CommandoMaster(Clone)", 0, 2, 3) == "Rucksack: CommandoMaster(Clone) switched from set 1 to set 3 of 3");
        }
    }
}
