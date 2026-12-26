namespace TinkersSatchelUnofficialPatch
{
    /// <summary>
    /// Seeker's displays for TinkersSatchel 6.0.1's items (#31): one parented copy of each item's display prefab (its
    /// idrPrefab) on one of Seeker's bones. Placed by Mentalize in game with ItemDisplayPlacementHelper, starting from a first
    /// pass mapped off Commando's rules: 22 were moved in game and 9 kept from the first pass after an in-game look.
    /// Positions and angles are in the bone's space (metres, degrees); every scale is uniform. RC Controller (Wrangler) is
    /// rounded to 0.2.
    /// </summary>
    public static class SeekerDisplays
    {
        public const string Body = "SeekerBody";

        public static readonly ItemDisplays.Rule[] Rules =
        {
            new ItemDisplays.Rule("Lodestone", "Pelvis", 0.11188f, -0.00682f, -0.19327f, 26.141f, 319.431f, 6.049f, 0.18f), // equipment TKSATLodestone, tuned in game
            new ItemDisplays.Rule("PackBox", "Pack", -0.18526f, 0.22267f, -0.36466f, 326.803f, 178.582f, 180.115f, 0.15f), // equipment TKSATPackBox, tuned in game
            new ItemDisplays.Rule("Recombobulator", "Pelvis", 0.25792f, -0.07001f, 0.02295f, 14.789f, 347.902f, 14.001f, 0.2328f), // equipment TKSATRecombobulator, tuned in game
            new ItemDisplays.Rule("ReviveOnce", "Pack", -0.01662f, 0.18563f, -0.31943f, 13.524f, 35.967f, 2.174f, 0.2f), // equipment TKSATReviveOnce, tuned in game
            new ItemDisplays.Rule("Compass", "Pelvis", 0f, 0.04665f, -0.22248f, 0f, 182.065f, 0f, 0.2f), // equipment TKSATCompass, tuned in game
            new ItemDisplays.Rule("EMP", "Pelvis", 0.33861f, 0.24835f, -0.13679f, 352.22f, 226.106f, 69.678f, 0.1f), // equipment TKSATEMP, tuned in game
            new ItemDisplays.Rule("MonkeysPaw", "Pelvis", 0.28928f, 0.3386f, -0.05401f, 331.461f, 337.049f, 248.4f, 0.2328f), // equipment TKSATMonkeysPaw, tuned in game
            new ItemDisplays.Rule("BismuthFlask", "Head", -0.239f, 0.14076f, 0.2025f, 24.66f, 202.368f, 353.257f, 0.2f), // item TKSATBismuthFlask, tuned in game
            new ItemDisplays.Rule("HealsToDamage", "Head", 0.19472f, -0.05524f, -0.04322f, 346.285f, 245.712f, 339.511f, 0.15f), // item TKSATHealsToDamage, tuned in game
            new ItemDisplays.Rule("ExtendoArms", "HandR", -0.02356f, 0.30133f, -0.10289f, 301.382f, 217.282f, 302.424f, 0.462f), // item TKSATExtendoArms, tuned in game
            new ItemDisplays.Rule("MotionTracker", "HandL", 0.07624f, -0.11045f, -0.02163f, 5.194f, 258.249f, 277.356f, 0.15f), // item TKSATMotionTracker, tuned in game
            new ItemDisplays.Rule("Moustache", "Head", 0.00038f, 0.03956f, 0.15867f, 25.664f, 241.157f, 311.779f, 0.1932f), // item TKSATMoustache, tuned in game
            new ItemDisplays.Rule("Mug", "HandR", -0.11536f, 0.13821f, -0.02692f, 8.1f, 358.124f, 166.034f, 0.267f), // item TKSATMug, first pass, looked at in game
            new ItemDisplays.Rule("ShootToHeal", "HandL", 0.07487f, 0.12157f, -0.05041f, 303.353f, 130.098f, 185.259f, 0.267f), // item TKSATShootToHeal, first pass, looked at in game
            new ItemDisplays.Rule("TriBrooch", "Chest", 0.0677f, 0.18724f, 0.05707f, 77.411f, 357.605f, 23.265f, 0.0776f), // item TKSATTriBrooch, tuned in game
            new ItemDisplays.Rule("DamageBuffer", "HandL", -0.01975f, 0.14238f, -0.03354f, 330.724f, 206.531f, 345.952f, 0.0534f), // item TKSATDamageBuffer, first pass, looked at in game
            new ItemDisplays.Rule("Defib", "Pelvis", -0.1794f, -0.01306f, 0.08178f, 5.607f, 36.875f, 345.116f, 0.2328f), // item TKSATDefib, first pass, looked at in game
            new ItemDisplays.Rule("KleinBottle", "Pelvis", -0.08601f, 0.00951f, 0.19793f, 351.949f, 229.105f, 43.003f, 0.18f), // item TKSATKleinBottle, tuned in game
            new ItemDisplays.Rule("PixieTube", "UpperArmL", 0.0541f, 0.01126f, -0.1181f, 340.234f, 211.072f, 148.386f, 0.2f), // item TKSATPixieTube, tuned in game
            new ItemDisplays.Rule("Headset", "Head", -0.00056f, 0.14262f, -0.00102f, 356.478f, 359.882f, 359.795f, 0.32f), // item TKSATHeadset, tuned in game
            new ItemDisplays.Rule("Kintsugi", "Pelvis", 0.20463f, -0.01537f, 0.09615f, 4.319f, 277.29f, 53.493f, 0.2328f), // item TKSATKintsugi, first pass, looked at in game
            new ItemDisplays.Rule("Pinball", "Pack", 0.04256f, -0.11697f, -0.38515f, 342.771f, 258.565f, 196.032f, 0.776f), // item TKSATPinball, tuned in game
            new ItemDisplays.Rule("ShrinkRay", "Pelvis", -0.22443f, -0.02317f, -0.12597f, 336.125f, 242.104f, 74.772f, 0.2328f), // item TKSATShrinkRay, first pass, looked at in game
            new ItemDisplays.Rule("Skein", "Pack", -0.00824f, 0.06528f, -0.3968f, 344.158f, 66.528f, 35.741f, 0.25f), // item TKSATSkein, tuned in game
            new ItemDisplays.Rule("Wrangler", "HandL", -0.00676f, -0.10465f, -0.12473f, 329.961f, 105.639f, 239.3f, 0.2f), // item TKSATWrangler, tuned in game
            new ItemDisplays.Rule("ObsidianBrooch", "Chest", -0.06252f, 0.1951f, 0.05146f, 56.539f, 355.372f, 6.481f, 0.1552f), // item TKSATObsidianBrooch, tuned in game
            new ItemDisplays.Rule("TimelostRum", "Head", 0.18317f, -0.04515f, 0.16758f, 343.768f, 235.744f, 314.698f, 0.2f), // item TKSATTimelostRum, tuned in game
            new ItemDisplays.Rule("VillainousVisage", "Head", 0.00029f, 0.05308f, 0.15663f, 2.372f, 359.898f, 359.785f, 0.2898f), // item TKSATVillainousVisage, first pass, looked at in game
            new ItemDisplays.Rule("BrambleRing", "HandL", -0.02008f, 0.14284f, -0.03299f, 337.407f, 188.299f, 351.212f, 0.0534f), // item TKSATBrambleRing, first pass, looked at in game
            new ItemDisplays.Rule("VoidwispHive", "Pelvis", 0.19135f, 0.02395f, -0.12385f, 26.141f, 319.934f, 6.049f, 0.1552f), // item TKSATVoidwispHive, first pass, looked at in game
            new ItemDisplays.Rule("Loom", "HandL", 0.01838f, 0.07311f, 0.01314f, 301.118f, 342.966f, 102.345f, 0.2f), // item TKSATLoom, tuned in game
        };
    }
}
