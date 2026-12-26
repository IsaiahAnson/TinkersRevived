// Stand-ins for the "visuals" mode (VisualTests.cs): TinkersSatchel's Taunt module and Cardboard Box, shaped like 6.0.1.
// The game's body, buff and temporary-effect stand-ins are in StandIns.cs and GoFasterStandIns.cs.
namespace ThinkInvisible.TinkersSatchel
{
    using RoR2;

    /// <summary>TauntDebuffModule's debuff, a public static BuffDef field set in SetupAttributes.</summary>
    public class TauntDebuffModule
    {
        public static BuffDef tauntDebuff;
    }

    /// <summary>Cardboard Box with its closed-box sprite not loaded, as when the equipment is off.</summary>
    public partial class PackBox : Item<PackBox>
    {
#pragma warning disable CS0649, CS0169
        readonly UnityEngine.Sprite secondaryIconResource;
#pragma warning restore CS0649, CS0169
        public UnityEngine.Sprite iconResource { get; protected set; }
    }
}

namespace PatchTest
{
    /// <summary>TILER2's CatalogBoilerplate holds modelResource; the item class inherits it.</summary>
    public abstract class ModelBase
    {
        public UnityEngine.GameObject modelResource { get; protected set; }
    }

    public class ModelItem : ModelBase { }
}
