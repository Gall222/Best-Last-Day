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

        internal static Entity Create(EntityManager em, Entity catalog, int id,
            Unity.Mathematics.float3 position = default, int loadedAmmo = 0)
        {
            if (!Find(em, catalog, id, out var type) || !type.AllowsLoad(loadedAmmo) ||
                !em.HasBuffer<ItemWorldPrefab>(catalog)) return Entity.Null;

            Entity template = Entity.Null;
            foreach (var entry in em.GetBuffer<ItemWorldPrefab>(catalog, true))
                if (entry.DefinitionId == id) { template = entry.Prefab; break; }

            bool firearm = type.Category == ItemCategory.Firearm;
            if (!em.HasComponent<Prefab>(template) || !em.HasComponent<ItemInstance>(template) ||
                em.GetComponentData<ItemInstance>(template).DefinitionId != id ||
                !em.HasComponent<ItemLocation>(template) || !em.HasComponent<Unity.Transforms.LocalTransform>(template) ||
                em.HasComponent<LoadedAmmo>(template) != firearm) return Entity.Null;

            var item = em.Instantiate(template);
            em.SetComponentData(item, Unity.Transforms.LocalTransform.FromPosition(position));
            if (firearm) em.SetComponentData(item, new LoadedAmmo { Count = loadedAmmo });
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
            bool visible = owner == Entity.Null;
            if (visible != previous.InWorld && em.HasBuffer<LinkedEntityGroup>(item))
                foreach (var member in em.GetBuffer<LinkedEntityGroup>(item, true))
                    if (em.HasComponent<Unity.Rendering.MaterialMeshInfo>(member.Value))
                        em.SetComponentEnabled<Unity.Rendering.MaterialMeshInfo>(member.Value, visible);
            return true;
        }

        private static bool Matches(CharacterEquipment equipment, byte set, ItemHands hands, Entity expected) =>
            set < CharacterEquipment.SetCount &&
            ((hands & ItemHands.Left) == 0 || equipment.Get(set, ItemHands.Left) == expected) &&
            ((hands & ItemHands.Right) == 0 || equipment.Get(set, ItemHands.Right) == expected);
    }
}
