using Unity.Entities;

namespace Components
{
    public enum ItemCategory : byte { Melee = 1, Firearm, Shield, Consumable }
    public enum ItemGrip : byte { None, OneHanded, TwoHanded, Either }
    [System.Flags]
    public enum ItemHands : byte { None = 0, Left = 1, Right = 2, Both = Left | Right }

    // Baked once on the spawn configuration. IDs are stable, independent of row order.
    public struct ItemDefinition : IBufferElementData
    {
        public int Id;
        public ItemCategory Category;
        public ItemGrip Grip;
        public int DefaultCapacity;

        public bool Supports(ItemHands hands) => hands switch
        {
            ItemHands.Left or ItemHands.Right => Grip is ItemGrip.OneHanded or ItemGrip.Either,
            ItemHands.Both => Grip is ItemGrip.TwoHanded or ItemGrip.Either,
            _ => false
        };
    }

    public struct ItemInstance : IComponentData
    {
        public int DefinitionId { get; internal set; }
    }

    // Present only on firearms. Zero until ammunition mechanics are introduced.
    public struct LoadedAmmo : IComponentData
    {
        public int Count { get; internal set; }
    }

    // The default value means world. Equipped items have exactly one owner and set.
    public struct ItemLocation : IComponentData
    {
        public Entity Owner { get; internal set; }
        public byte SetIndex { get; internal set; }
        public ItemHands Hands { get; internal set; }
        public bool InWorld => Owner == Entity.Null;
    }

    public struct CharacterEquipment : IComponentData
    {
        public const int SetCount = 2;
        [field: UnityEngine.SerializeField] public byte ActiveSet { get; private set; }
        [UnityEngine.SerializeField] private Entity left0, right0, left1, right1;

        public Entity Get(byte set, ItemHands hand) => (set, hand) switch
        {
            (0, ItemHands.Left) => left0,
            (0, ItemHands.Right) => right0,
            (1, ItemHands.Left) => left1,
            (1, ItemHands.Right) => right1,
            _ => throw new System.ArgumentOutOfRangeException()
        };

        // Derived index only. Both slots reference the same Entity for a two-handed item.
        internal void Index(byte set, ItemHands hands, Entity item)
        {
            if ((hands & ItemHands.Left) != 0)
            {
                if (set == 0) left0 = item;
                else left1 = item;
            }
            if ((hands & ItemHands.Right) != 0)
            {
                if (set == 0) right0 = item;
                else right1 = item;
            }
        }
    }
}
