using Components;
using Unity.Entities;

namespace Systems
{
    // Synchronous storage operations for the future equipment writer. No frame update.
    internal static class ItemStorage
    {
        private static bool Find(EntityManager em, Entity catalog, int id, out ItemDefinition type)
        {
            type = default;
            if (!em.HasBuffer<ItemDefinition>(catalog)) return false;
            var definitions = em.GetBuffer<ItemDefinition>(catalog, true);
            foreach (var entry in definitions)
            {
                if (entry.Id != id) continue;
                type = entry;
                return true;
            }
            return false;
        }

        internal static Entity Create(EntityManager em, Entity catalog, int id)
        {
            if (!Find(em, catalog, id, out var type) || type.Category == ItemCategory.Consumable)
                return Entity.Null;

            var item = type.Category == ItemCategory.Firearm
                ? em.CreateEntity(typeof(ItemInstance), typeof(ItemLocation), typeof(LoadedAmmo))
                : em.CreateEntity(typeof(ItemInstance), typeof(ItemLocation));
            em.SetComponentData(item, new ItemInstance { DefinitionId = id });
            return item;
        }

        // Only empty destinations are accepted. No swap, drop policy or input handling.
        internal static bool TrySetLocation(EntityManager em, Entity catalog, Entity item,
            Entity owner, byte set, ItemHands hands)
        {
            if (!em.HasComponent<ItemInstance>(item) || !em.HasComponent<ItemLocation>(item))
                return false;

            var previous = em.GetComponentData<ItemLocation>(item);
            CharacterEquipment source = default;
            if (!previous.InWorld)
            {
                if (!em.HasComponent<CharacterEquipment>(previous.Owner)) return false;
                source = em.GetComponentData<CharacterEquipment>(previous.Owner);
                if (!Matches(source, previous.SetIndex, previous.Hands, item)) return false;
                source.Index(previous.SetIndex, previous.Hands, Entity.Null);
            }

            // Validate on value copies before publishing either index or ownership.
            CharacterEquipment destination = default;
            if (owner != Entity.Null)
            {
                if (!em.HasComponent<CharacterEquipment>(owner) ||
                    !Find(em, catalog, em.GetComponentData<ItemInstance>(item).DefinitionId, out var type) ||
                    !type.Supports(hands)) return false;
                destination = owner == previous.Owner ? source : em.GetComponentData<CharacterEquipment>(owner);
                if (!Matches(destination, set, hands, Entity.Null)) return false;
                destination.Index(set, hands, item);
            }
            else if (set != 0 || hands != ItemHands.None) return false;

            if (!previous.InWorld && previous.Owner != owner)
                em.SetComponentData(previous.Owner, source);
            if (owner != Entity.Null)
                em.SetComponentData(owner, destination);
            em.SetComponentData(item, new ItemLocation { Owner = owner, SetIndex = set, Hands = hands });
            return true;
        }

        private static bool Matches(CharacterEquipment equipment, byte set, ItemHands hands, Entity expected) =>
            set < CharacterEquipment.SetCount &&
            ((hands & ItemHands.Left) == 0 || equipment.Get(set, ItemHands.Left) == expected) &&
            ((hands & ItemHands.Right) == 0 || equipment.Get(set, ItemHands.Right) == expected);
    }
}
