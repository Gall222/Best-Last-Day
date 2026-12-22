#if UNITY_EDITOR
using Components;
using Systems;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEditor;
using UnityEngine;

namespace Authoring
{
    internal static class BuildingDiagnostics
    {
        private const string Report = "Tools/Buildings/Log occupancy";
        private const string Exit = "Tools/Buildings/Request exit at selected entrance";

        private const string TestAttack = "Tools/Buildings/Test zombie door attack";

        private const string Indoor = "Tools/Buildings/Log indoor combat";

        [MenuItem(Indoor, true)]
        [MenuItem(TestAttack, true)]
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

            using var entrances = em.CreateEntityQuery(typeof(BuildingEntrance), typeof(Door));
            using var doors = entrances.ToEntityArray(Allocator.Temp);
            foreach (var entity in doors)
            {
                var entrance = em.GetComponentData<BuildingEntrance>(entity);
                if (!em.HasComponent<Building>(entrance.Building)) continue;
                var building = em.GetComponentData<Building>(entrance.Building);
                var door = em.GetComponentData<Door>(entity);
                Debug.Log($"{building.Name} [{building.BuildingId}] entrance {entrance.EntranceId} " +
                          $"{door.State}, HP {door.Health}, available {entrance.Available}");
            }
        }

        [MenuItem(Indoor)]
        private static void LogIndoorCombat()
        {
            var world = World.DefaultGameObjectInjectionWorld;
            var em = world.EntityManager;
            var selected = Selection.activeGameObject;
            var owner = selected == null ? null : selected.GetComponentInParent<BuildingAuthoring>();
            if (owner == null || !BuildingAuthoring.ValidId(owner.BuildingId))
            {
                Debug.LogWarning("Select a building or its entrance in the open World SubScene.");
                return;
            }

            using var settings = em.CreateEntityQuery(typeof(VirtualBuildingCombatConfig));
            if (settings.CalculateEntityCount() != 1)
            {
                Debug.LogWarning("Expected one Virtual Building Combat configuration in CityEntities.");
                return;
            }
            var config = settings.GetSingleton<VirtualBuildingCombatConfig>();
            var id = new Unity.Entities.Hash128(owner.BuildingId);
            using var buildings = em.CreateEntityQuery(typeof(Building));
            using var entities = buildings.ToEntityArray(Allocator.Temp);
            foreach (var building in entities)
            {
                var data = em.GetComponentData<Building>(building);
                if (!data.BuildingId.Equals(id)) continue;
                var log = new System.Text.StringBuilder($"Indoor combat — {data.Name} [{id}]");
                using var query = em.CreateEntityQuery(typeof(InsideBuilding), typeof(CitizenStateComponent));
                using var residents = query.ToEntityArray(Allocator.Temp);
                int count = 0;
                foreach (var entity in residents)
                {
                    var inside = em.GetComponentData<InsideBuilding>(entity);
                    if (inside.Building != building) continue;
                    count++;
                    bool human = em.HasComponent<CitizenHealth>(entity);
                    float hp = human ? em.GetComponentData<CitizenHealth>(entity).Current :
                        em.GetComponentData<InfectedHealth>(entity).Current;
                    bool dead = hp <= 0f || em.GetComponentData<CitizenStateComponent>(entity).Value == CitizenState.Dead;
                    string role = dead ? "Dead" : !human ? "Zombie" :
                        VirtualBuildingCombatSystem.Resists(em, entity, config) ? "Resist" : "Hide";
                    log.AppendLine().Append($"{entity} {role}, HP {hp:0.##}");
                    if (dead)
                    {
                        if (human && em.HasComponent<CitizenDeathProgress>(entity))
                        {
                            var progress = em.GetComponentData<CitizenDeathProgress>(entity);
                            log.Append($", conversion {progress.Amount:P0}, revival wait {progress.ReviveElapsedTime:F1}s");
                        }
                        continue;
                    }

                    float cooldown = human ? em.GetComponentData<CitizenMelee>(entity).Cooldown :
                        em.GetComponentData<ZombieAttack>(entity).CooldownRemaining;
                    log.Append($", cooldown {cooldown:F2}s");
                    if (inside.IndoorTarget != Entity.Null)
                        log.Append($", target {inside.IndoorTarget}");
                    double wait = inside.SearchUntil - world.Time.ElapsedTime;
                    if (wait > 0) log.Append($", searching {wait:F2}s");
                }
                if (count == 0) log.AppendLine().Append("Empty");
                Debug.Log(log.ToString());
                return;
            }
            Debug.LogWarning("Selected building not found in ECS. Check that World is loaded.");
        }

        private static bool TrySelectedEntrance(EntityManager em, out Entity entrance)
        {
            entrance = Entity.Null;
            var selected = Selection.activeGameObject;
            var marker = selected == null ? null : selected.GetComponent<BuildingEntranceAuthoring>();
            var owner = marker == null ? null : marker.GetComponentInParent<BuildingAuthoring>();
            if (owner == null)
            {
                Debug.LogWarning("Select a BuildingEntranceAuthoring in the open World SubScene.");
                return false;
            }
            if (!BuildingAuthoring.ValidId(owner.BuildingId) || !BuildingAuthoring.ValidId(marker.EntranceId))
            {
                Debug.LogWarning("Selected building or entrance has no valid ID. Select a scene instance in World.");
                return false;
            }

            using var doors = em.CreateEntityQuery(typeof(BuildingEntrance));
            using var exits = doors.ToEntityArray(Allocator.Temp);
            foreach (var exit in exits)
            {
                var door = em.GetComponentData<BuildingEntrance>(exit);
                if (!door.EntranceId.Equals(new Unity.Entities.Hash128(marker.EntranceId)) ||
                    !em.HasComponent<Building>(door.Building) ||
                    !em.GetComponentData<Building>(door.Building).BuildingId.Equals(new Unity.Entities.Hash128(owner.BuildingId)))
                    continue;

                entrance = exit;
                return true;
            }
            Debug.LogWarning("Selected entrance not found in ECS. Check that World is loaded and baked.");
            return false;
        }

        [MenuItem(Exit)]
        private static void RequestExit()
        {
            var em = World.DefaultGameObjectInjectionWorld.EntityManager;
            if (!TrySelectedEntrance(em, out var exit)) return;
            var door = em.GetComponentData<BuildingEntrance>(exit);
            using var residents = em.CreateEntityQuery(typeof(InsideBuilding), typeof(CitizenStateComponent));
            using var people = residents.ToEntityArray(Allocator.Temp);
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
            Debug.LogWarning("No living resident available for exit.");
        }

        [MenuItem(TestAttack)]
        private static void TestZombieDoorAttack()
        {
            var em = World.DefaultGameObjectInjectionWorld.EntityManager;
            if (!TrySelectedEntrance(em, out var entrance)) return;
            var area = em.GetComponentData<BuildingEntrance>(entrance);
            if (area.Available == 0 || !em.HasComponent<Door>(entrance))
            {
                Debug.LogWarning($"Entrance {entrance} is unavailable or has no baked Door.");
                return;
            }

            var door = em.GetComponentData<Door>(entrance);
            string description = $"{em.GetComponentData<Building>(area.Building).Name} entrance {area.EntranceId} " +
                                 $"({entrance}), {door.State}, HP {door.Health}";
            if (door.State != DoorState.Closed || door.Health <= 0f)
            {
                Debug.LogWarning($"Select a closed, intact door. Selected {description}.");
                return;
            }

            using var query = em.CreateEntityQuery(typeof(ZombieTag), typeof(InfectedHealth), typeof(InfectedTarget),
                typeof(ZombieAttack), typeof(KnockdownTarget), typeof(LocalTransform),
                ComponentType.Exclude<InsideBuilding>());
            using var zombies = query.ToEntityArray(Allocator.Temp);
            Entity nearest = Entity.Null;
            float best = float.PositiveInfinity;
            foreach (var zombie in zombies)
            {
                var attack = em.GetComponentData<ZombieAttack>(zombie);
                if (attack.State != ZombieAttackState.None || attack.HitPending != 0 ||
                    em.GetComponentData<InfectedHealth>(zombie).Current <= 0f ||
                    em.GetComponentData<KnockdownTarget>(zombie).State != BodyState.Standing)
                    continue;

                float distance = math.distancesq(em.GetComponentData<LocalTransform>(zombie).Position.xz,
                    area.ApproachPoint.xz);
                if (distance >= best) continue;
                best = distance;
                nearest = zombie;
            }

            if (nearest == Entity.Null)
            {
                Debug.LogWarning($"No living, standing street zombie free of attacks or pending hits for {description}.");
                return;
            }
            if (Systems.Zombie.InfectedTargetFinder.IsExcluded(entrance, em.GetBuffer<InfectedTargetExclusion>(nearest, true)))
            {
                Debug.LogWarning($"Zombie {nearest} temporarily excludes {description}. Retry after the next search.");
                return;
            }

            // Let InfectedTargetSystem resolve sight, priority and memory on the next simulation tick.
            var target = em.GetComponentData<InfectedTarget>(nearest);
            target.WitnessedEntrance = entrance;
            em.SetComponentData(nearest, target);
            Debug.Log($"Zombie {nearest} ({math.sqrt(best):F1} m) notified of {description}. " +
                      "Visible victims retain priority.");
        }
    }
}
#endif
