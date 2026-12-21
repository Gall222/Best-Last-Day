#if UNITY_EDITOR
using Components;
using Systems;
using Unity.Collections;
using Unity.Entities;
using UnityEditor;
using UnityEngine;

namespace Authoring
{
    internal static class BuildingDiagnostics
    {
        private const string Report = "Tools/Buildings/Log occupancy";
        private const string Exit = "Tools/Buildings/Request exit at selected entrance";

        [MenuItem(Report, true)]
        [MenuItem(Exit, true)]
        private static bool InPlayMode() =>
            Application.isPlaying && World.DefaultGameObjectInjectionWorld is { IsCreated: true };

        [MenuItem(Report)]
        private static void LogOccupancy()
        {
            var em = World.DefaultGameObjectInjectionWorld.EntityManager;
            using var residents = em.CreateEntityQuery(typeof(InsideBuilding), typeof(CitizenStateComponent));
            using var totals = BuildingPopulation.Collect(em, residents);
            using var buildings = em.CreateEntityQuery(typeof(Building));
            using var entities = buildings.ToEntityArray(Allocator.Temp);
            foreach (var entity in entities)
            {
                var building = em.GetComponentData<Building>(entity);
                totals.TryGetValue(entity, out var count);
                Debug.Log($"{building.Name} [{building.BuildingId}] humans {count.Humans}/{building.Capacity}, " +
                          $"monsters {count.Monsters}, dead {count.Dead}");
            }
        }

        [MenuItem(Exit)]
        private static void RequestExit()
        {
            var selected = Selection.activeGameObject;
            var marker = selected == null ? null : selected.GetComponent<BuildingEntranceAuthoring>();
            var owner = marker == null ? null : marker.GetComponentInParent<BuildingAuthoring>();
            if (owner == null)
            {
                Debug.LogWarning("Select a BuildingEntranceAuthoring in the open World SubScene.");
                return;
            }

            var em = World.DefaultGameObjectInjectionWorld.EntityManager;
            using var doors = em.CreateEntityQuery(typeof(BuildingEntrance));
            using var exits = doors.ToEntityArray(Allocator.Temp);
            using var residents = em.CreateEntityQuery(typeof(InsideBuilding), typeof(CitizenStateComponent));
            using var people = residents.ToEntityArray(Allocator.Temp);
            foreach (var exit in exits)
            {
                var door = em.GetComponentData<BuildingEntrance>(exit);
                if (!door.EntranceId.Equals(new Unity.Entities.Hash128(marker.EntranceId)) ||
                    !em.HasComponent<Building>(door.Building) ||
                    !em.GetComponentData<Building>(door.Building).BuildingId.Equals(new Unity.Entities.Hash128(owner.BuildingId)))
                    continue;

                foreach (var person in people)
                {
                    if (em.GetComponentData<InsideBuilding>(person).Building != door.Building ||
                        em.GetComponentData<CitizenStateComponent>(person).Value == CitizenState.Dead ||
                        em.HasComponent<BuildingExitRequest>(person))
                        continue;
                    em.AddComponentData(person, new BuildingExitRequest { Entrance = exit });
                    Debug.Log($"Exit requested for {person} via {exit}. Check occupancy after simulation resumes.");
                    return;
                }
            }
            Debug.LogWarning("No matching entrance or living resident available.");
        }
    }
}
#endif
