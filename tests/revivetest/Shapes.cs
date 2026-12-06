// Small methods whose IL is known, for the slot hook's shape checks (mode "slots"). Never run.
// The nested Inventory and Items classes carry the same names the hook matches in the game, so only the
// shape of each method decides the result.
namespace ReviveTest
{
    public static class Shapes
    {
        public static class Inventory
        {
            public static int GetItemCountTotal(object def) => 0;
            public static int GetItemCountEffective(object def) => 0;
        }

        public static class Items
        {
            public static object ExtraEquipment;
            public static object SomethingElse;
        }

        // One Total call with no ExtraEquipment load before it, and no Effective call.
        public static int OnlyTotal(object def) => 1 + Inventory.GetItemCountTotal(def);

        // ExtraEquipment loaded for Total, but Effective reads another item.
        public static int TotalWithoutEffective() =>
            Inventory.GetItemCountTotal(Items.ExtraEquipment) + Inventory.GetItemCountEffective(Items.SomethingElse);

        // Two ExtraEquipment Total calls: the hook can't tell which one counts slots.
        public static int TwoTotals() =>
            Inventory.GetItemCountTotal(Items.ExtraEquipment) + Inventory.GetItemCountTotal(Items.ExtraEquipment)
            + Inventory.GetItemCountEffective(Items.ExtraEquipment);

        public static int TotalStandIn(int vanilla, object inventory) => vanilla;
        public static int EffectiveStandIn(int vanilla, object inventory) => vanilla;
    }
}
