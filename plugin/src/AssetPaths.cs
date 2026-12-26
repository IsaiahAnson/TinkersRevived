namespace TinkersRevived
{
    // Paths inside the asset bundle TinkersSatchel loads, and the game's Addressables keys this plugin uses.
    // tools\asset-paths.txt holds the same list: the harness's art mode keeps this file and that list in step,
    // and tools\check_assets.py checks the list against the installed TinkersSatchel.dll and the game's catalog.
    // No Unity types here, so the offline harness can load it.
    public static class AssetPaths
    {
        const string Root = "Assets/TinkersSatchel/";

        public const string MimicPrefab = Root + "Prefabs/Items/Mimic.prefab";
        public const string MimicIcon = Root + "Textures/ItemIcons/mimicIcon.png";
        public const string GupRayPrefab = Root + "Prefabs/Items/GupRay.prefab";
        public const string GupRayIcon = Root + "Textures/ItemIcons/gupRayIcon.png";
        public const string RucksackPrefab = Root + "Prefabs/Items/ExtraEquipment.prefab";
        public const string RucksackIcon = Root + "Textures/ItemIcons/extraEquipmentIcon.png";
        public const string ArtifactOn = Root + "Textures/ArtifactIcons/DisposableEquip_on.png";
        public const string ArtifactOff = Root + "Textures/ArtifactIcons/DisposableEquip_off.png";
        public const string ItemDroneBody = Root + "Prefabs/Characters/ItemDrone/ItemDroneBody.prefab";
        public const string ItemDroneBroken = Root + "Prefabs/Characters/ItemDrone/ItemDroneBroken.prefab";
        public const string ItemDroneIcon = Root + "Textures/BodyIcons/ItemDroneIcon.png";

        public static readonly string[] All =
        {
            MimicPrefab, MimicIcon, GupRayPrefab, GupRayIcon, RucksackPrefab, RucksackIcon,
            ArtifactOn, ArtifactOff, ItemDroneBody, ItemDroneBroken, ItemDroneIcon,
        };

        public const string EquipmentBarrelCard = "RoR2/Base/EquipmentBarrel/iscEquipmentBarrel.asset";
        public const string EquipmentMultishopCard = "RoR2/Base/TripleShopEquipment/iscTripleShopEquipment.asset";
        public const string PlaceholderIcon = "RoR2/Base/Common/MiscIcons/texMysteryIcon.png";
        public const string PlaceholderModel = "RoR2/Base/Mystery/PickupMystery.prefab";
        public const string GupSplitEffect = "RoR2/DLC1/Gup/GupExplosion.prefab";
        public const string EquipmentDroneBody = "RoR2/Base/Drones/EquipmentDroneBody.prefab";
        public const string EquipmentDroneMaster = "RoR2/Base/Drones/EquipmentDroneMaster.prefab";
        public const string EquipmentDroneBroken = "RoR2/Base/Drones/EquipmentDroneBroken.prefab";
        public const string EquipmentDroneSpawnCard = "RoR2/Base/Drones/iscBrokenEquipmentDrone.asset";
        public const string ScrapperPickerPanel = "RoR2/Base/Scrapper/ScrapperPickerPanel.prefab";
    }
}
