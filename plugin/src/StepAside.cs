using System.Collections.Generic;
using System.Linq;

namespace TinkersRevived
{
    // If a future TinkersSatchel brings its own version of an item back, ours stays off. The artifact is checked by
    // name token: TinkersSatchel 6.0.1 names an artifact "TINKERSSATCHEL_" + class name + "_NAME_RENDERED".
    // Items are checked by internal name: TinkersSatchel names an ItemDef shortIdentifier ("TKSAT") + class name.
    public static class StepAside
    {
        public const string OriginalArtifactToken = "TINKERSSATCHEL_DISPOSABLEEQUIP_NAME_RENDERED";
        public const string OriginalMimicName = "TKSATMimic";
        public const string OriginalRucksackName = "TKSATExtraEquipment";
        public const string OriginalGupRayName = "TKSATGupRay";
        public const string OriginalItemDroneBodyName = "TKSATItemDroneBody";

        public static bool IsBack(IEnumerable<string> tokens, string token) =>
            tokens != null && tokens.Any(t => t != null && t == token);
    }
}
