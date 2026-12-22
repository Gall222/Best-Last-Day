using System.Collections.Generic;
using Components;
using Systems;
using Unity.Collections;
using Unity.Entities;

// UI only. Gameplay queries continue to use BuildingPopulation.Collect synchronously.
internal sealed class BuildingPopulationSnapshot
{
    internal struct Entry
    {
        public BuildingPopulation Count;
        public bool Fighting;
    }

    internal readonly Dictionary<Entity, Entry> Buildings = new();
    internal World Source { get; private set; }

    internal void Refresh(World world, Entity expanded, List<(Entity entity, string label)> rows)
    {
        Buildings.Clear();
        rows.Clear();
        Source = world;
        if (world == null || !world.IsCreated) return;

        var em = world.EntityManager;
        var reader = new SelectionInfoReader(world);
        using var query = em.CreateEntityQuery(ComponentType.ReadOnly<InsideBuilding>(),
            ComponentType.ReadOnly<CitizenStateComponent>());
        using var residents = query.ToEntityArray(Allocator.Temp);
        foreach (var person in residents)
        {
            var inside = em.GetComponentData<InsideBuilding>(person);
            Entity building = inside.Building;
            if (!em.HasComponent<Building>(building)) continue;
            Buildings.TryGetValue(building, out var entry);
            entry.Count.CountResident(em, person);
            if (!entry.Fighting && inside.IndoorTarget != Entity.Null)
                entry.Fighting = reader.Activity(person, inside) == SelectionInfoReader.IndoorActivity.Fighting;
            Buildings[building] = entry;
            if (building == expanded) rows.Add((person, reader.ResidentLabel(person)));
        }
    }
}
