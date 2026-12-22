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

        public void CountResident(EntityManager em, Entity entity)
        {
            var status = em.GetComponentData<CitizenStateComponent>(entity).Value;
            if (status == CitizenState.Dead ||
                (em.HasComponent<CitizenHealth>(entity) && em.GetComponentData<CitizenHealth>(entity).Current <= 0f) ||
                (em.HasComponent<InfectedHealth>(entity) && em.GetComponentData<InfectedHealth>(entity).Current <= 0f))
                Dead++;
            else if (em.HasComponent<ZombieTag>(entity))
                Monsters++;
            else if (em.HasComponent<Citizen>(entity))
                Humans++;
        }

        public static NativeHashMap<Entity, BuildingPopulation> Collect(EntityManager em, EntityQuery residents)
        {
            using var entities = residents.ToEntityArray(Allocator.Temp);
            var totals = new NativeHashMap<Entity, BuildingPopulation>(entities.Length, Allocator.Temp);
            foreach (var entity in entities)
            {
                Entity building = em.GetComponentData<InsideBuilding>(entity).Building;
                totals.TryGetValue(building, out var count);
                count.CountResident(em, entity);
                totals[building] = count;
            }
            return totals;
        }
    }
}
