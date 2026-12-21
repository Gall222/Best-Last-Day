using Components;
using Unity.Collections;
using Unity.Entities;

namespace Systems
{
    // A disposable snapshot. InsideBuilding is the sole persistent membership record.
    internal struct BuildingPopulation
    {
        public int Humans;
        public int Monsters;
        public int Dead;

        public static NativeHashMap<Entity, BuildingPopulation> Collect(EntityManager em, EntityQuery residents)
        {
            using var entities = residents.ToEntityArray(Allocator.Temp);
            var totals = new NativeHashMap<Entity, BuildingPopulation>(entities.Length, Allocator.Temp);
            foreach (var entity in entities)
            {
                Entity building = em.GetComponentData<InsideBuilding>(entity).Building;
                totals.TryGetValue(building, out var count);
                var status = em.GetComponentData<CitizenStateComponent>(entity).Value;
                if (status == CitizenState.Dead ||
                    (em.HasComponent<CitizenHealth>(entity) && em.GetComponentData<CitizenHealth>(entity).Current <= 0f) ||
                    (em.HasComponent<ZombieHealth>(entity) && em.GetComponentData<ZombieHealth>(entity).Current <= 0f))
                    count.Dead++;
                else if (em.HasComponent<ZombieTag>(entity))
                    count.Monsters++;
                else if (em.HasComponent<Citizen>(entity))
                    count.Humans++;
                totals[building] = count;
            }
            return totals;
        }
    }
}
