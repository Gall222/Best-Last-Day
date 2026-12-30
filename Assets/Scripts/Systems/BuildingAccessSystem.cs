using Components;
using Systems.Movement;
using Systems.Zombie;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Systems
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(ZombieAttackDamageSystem))]
    [UpdateAfter(typeof(CitizenReviveSystem))]
    public partial struct BuildingAccessSystem : ISystem
    {
        private const float FacingDot = 0.99f;
        // Only the approach marker is authored at ground level.
        private const float EntranceSightHeight = 1.5f;
        private EntityQuery _residents;
        private EntityQuery _street;

        public void OnCreate(ref SystemState state)
        {
            _residents = SystemAPI.QueryBuilder().WithAll<InsideBuilding, CitizenStateComponent>().Build();
            _street = SystemAPI.QueryBuilder().WithAll<LocalTransform, KnockdownTarget, CitizenStateComponent>()
                .WithAny<Citizen, ZombieTag>().WithNone<InsideBuilding>().Build();
        }

        public void OnUpdate(ref SystemState state)
        {
            // Without a collision world we cannot establish safe passage.
            if (!SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out var physics))
            {
                foreach (var previews in SystemAPI.Query<DynamicBuffer<InteractionPreview>>())
                    previews.Clear();
                foreach (var (command, focus) in SystemAPI.Query<RefRW<CharacterInput>, RefRW<InteractionTarget>>())
                {
                    command.ValueRW.Interaction = default;
                    focus.ValueRW = default;
                }
                return;
            }

            var em = state.EntityManager;
            var controls = SystemAPI.GetComponentLookup<CharacterControl>(true);
            using var commands = new EntityCommandBuffer(Allocator.Temp);
            var population = BuildingPopulation.Collect(em, _residents);
            using var engaged = new NativeHashSet<Entity>(1, Allocator.Temp);
            foreach (var (attack, target) in SystemAPI.Query<RefRO<ZombieAttack>, RefRO<InfectedTarget>>()
                         .WithAll<ZombieTag>().WithNone<InsideBuilding>())
            {
                if (attack.ValueRO.State != ZombieAttackState.None)
                    engaged.Add(target.ValueRO.Target);
                if (attack.ValueRO.HitPending != 0)
                    engaged.Add(attack.ValueRO.HitTarget);
                if (attack.ValueRO.KnockdownVictim != Entity.Null)
                    engaged.Add(attack.ValueRO.KnockdownVictim);
            }

            using var arrivals = new NativeList<Arrival>(Allocator.Temp);
            var doors = SystemAPI.GetComponentLookup<BuildingEntrance>(true);
            var buildings = SystemAPI.GetComponentLookup<Building>(true);
            if (!SystemAPI.TryGetSingleton<CitizenShelterConfig>(out var config))
                config = CitizenShelterConfig.Create();

            foreach (var (intent, status, body, transform, health, life, entity) in
                     SystemAPI.Query<RefRW<CitizenIntent>, RefRO<CitizenStateComponent>, RefRO<KnockdownTarget>,
                         RefRO<LocalTransform>, RefRO<CitizenHealth>, RefRO<CitizenLifeMode>>()
                         .WithAll<Citizen>().WithNone<InsideBuilding, ZombieTag>().WithEntityAccess())
            {
                if (CharacterControl.Owned(controls, entity)) continue;
                ref var plan = ref intent.ValueRW;
                if (plan.Type != CitizenIntentType.SeekShelter || plan.Suspended != 0 ||
                    life.ValueRO.Value != LifeMode.Survival || status.ValueRO.Value != CitizenState.Idle ||
                    health.ValueRO.Current <= 0f || body.ValueRO.State != BodyState.Standing ||
                    !doors.TryGetComponent(plan.TargetEntrance, out var door) ||
                    !EntranceAccess.TryEntrance(em, plan.TargetEntrance, door, transform.ValueRO.Position, false, out var building) ||
                    engaged.Contains(entity))
                    continue;

                population.TryGetValue(door.Building, out var count);
                if (!EntranceAccess.HasSpace(building, count))
                {
                    plan = default; // Next intent update sees the winner at either entrance.
                    continue;
                }

                if (math.dot(math.forward(transform.ValueRO.Rotation), door.Inward) < FacingDot ||
                    EntranceAccess.HasReaction(em, entity))
                    continue;

                float3 position = transform.ValueRO.Position;
                var capsule = MovementCapsule.FromBody(em.GetComponentData<CharacterBody>(entity), transform.ValueRO.Scale);
                if (!EntranceAccess.CanPass(physics.CollisionWorld, door, position, capsule))
                {
                    plan = new CitizenIntent { Type = CitizenIntentType.SeekShelter,
                        ExcludedEntrance = plan.TargetEntrance, ExclusionRemaining = config.ExclusionDuration };
                    continue;
                }

                CloseBehindHuman(em, plan.TargetEntrance);
                arrivals.Add(new Arrival { Entrance = plan.TargetEntrance, Position = position,
                    Resident = entity, Approach = door.ApproachPoint });
                commands.AddComponent(entity, new InsideBuilding { Building = door.Building, Entrance = plan.TargetEntrance });
                plan = default;
                ClearStreetState(em, entity, commands);
                // Include deferred admissions immediately, across every door of this building.
                count.Humans++;
                population[door.Building] = count;
            }

            // Include admissions deferred to the end of this update in the capacity check.
            ResolveInteractions(ref state, physics.CollisionWorld, population, engaged);
            population.Dispose();
            ProcessMonsters(ref state, commands, arrivals, physics.CollisionWorld);
            ProcessExits(ref state, commands, doors, buildings, physics.CollisionWorld, config);
            if (!commands.IsEmpty)
                commands.Playback(em);
        }

        private void ResolveInteractions(ref SystemState state, in CollisionWorld world,
            NativeHashMap<Entity, BuildingPopulation> population, NativeHashSet<Entity> engaged)
        {
            var em = state.EntityManager;
            foreach (var (command, focus, actor) in SystemAPI.Query<RefRW<CharacterInput>,
                         RefRW<InteractionTarget>>().WithEntityAccess())
            {
                var previews = em.HasBuffer<InteractionPreview>(actor)
                    ? em.GetBuffer<InteractionPreview>(actor) : default;
                if (previews.IsCreated) previews.Clear();
                var input = command.ValueRO.Interaction;
                command.ValueRW.Interaction.Pressed = false;
                var previous = focus.ValueRO;
                focus.ValueRW = default;
                if (input.Range <= 0 || !em.HasComponent<CharacterControl>(actor) ||
                    em.GetComponentData<CharacterControl>(actor).PlayerId == 0 ||
                    !EntranceAccess.CanInspect(em, actor, engaged)) continue;

                var resolver = new InteractionResolver(previous, input.SwitchMargin);
                var pose = em.GetComponentData<LocalTransform>(actor);
                bool infected = em.HasComponent<ZombieTag>(actor);
                var capsule = MovementCapsule.FromBody(em.GetComponentData<CharacterBody>(actor), pose.Scale);
                foreach (var (area, entrance) in SystemAPI.Query<RefRO<BuildingEntrance>>().WithEntityAccess())
                {
                    var door = area.ValueRO;
                    if (!EntranceAccess.Accessible(em, entrance, door, pose.Position, infected, capsule, input.Range,
                            world, population, out float distance)) continue;
                    if (previews.IsCreated) previews.Add(new InteractionPreview { Object = entrance });
                    resolver.Consider(entrance, InteractionKind.Entrance, distance,
                        input.HasPoint && door.Contains(input.Point));
                }

                var selected = resolver.Selected;
                if (input.Pressed && selected.Object != Entity.Null)
                {
                    var request = new InteractionRequest(actor, selected);
                    if (!CheckEntrance(em, request, input.Range, world, population, engaged)) continue;
                    // Virtual interiors hide the actor and revoke control. Confirm access only.
                    const double feedbackSeconds = 1.5;
                    selected.CheckedUntil = SystemAPI.Time.ElapsedTime + feedbackSeconds;
                }
                focus.ValueRW = selected;
                if (previews.IsCreated)
                    PreviewItems(ref state, world, actor, pose.Position, input.Range, previews);
            }
        }

        private void PreviewItems(ref SystemState state, in CollisionWorld world, Entity actor,
            float3 position, float range, DynamicBuffer<InteractionPreview> previews)
        {
            var sight = new LineOfSight(world, SystemAPI.GetComponentLookup<SightTransparent>(true),
                SystemAPI.GetComponentLookup<LocalTransform>(true), SystemAPI.GetComponentLookup<CharacterBody>(true));
            foreach (var (location, bounds, transform, item) in SystemAPI.Query<RefRO<ItemLocation>,
                         RefRO<ItemVisualBounds>, RefRO<LocalToWorld>>().WithNone<InsideBuilding>().WithEntityAccess())
            {
                if (!location.ValueRO.InWorld) continue;
                var center = math.transform(transform.ValueRO.Value, bounds.ValueRO.Center);
                if (math.distancesq(position, center) <= range * range && sight.VisiblePoint(actor, center))
                    previews.Add(new InteractionPreview { Object = item });
            }
        }

        private static bool CheckEntrance(EntityManager em, in InteractionRequest request, float range,
            in CollisionWorld world, NativeHashMap<Entity, BuildingPopulation> population, NativeHashSet<Entity> engaged)
        {
            if (request.Kind != InteractionKind.Entrance || !EntranceAccess.CanInspect(em, request.Actor, engaged) ||
                !em.HasComponent<BuildingEntrance>(request.Object)) return false;
            var pose = em.GetComponentData<LocalTransform>(request.Actor);
            var body = MovementCapsule.FromBody(em.GetComponentData<CharacterBody>(request.Actor), pose.Scale);
            return EntranceAccess.Accessible(em, request.Object, em.GetComponentData<BuildingEntrance>(request.Object),
                pose.Position, em.HasComponent<ZombieTag>(request.Actor), body, range, world, population, out _);
        }

        private static void ClearStreetState(EntityManager em, Entity entity, EntityCommandBuffer commands)
        {
            if (em.HasComponent<CitizenNavigation>(entity))
            {
                var nav = em.GetComponentData<CitizenNavigation>(entity);
                commands.SetComponent(entity, new CitizenNavigation { Random = nav.Random, LateralOffset = nav.LateralOffset });
            }
            if (em.HasComponent<CitizenPanicNavigation>(entity))
            {
                var route = em.GetComponentData<CitizenPanicNavigation>(entity);
                route.EndPanic();
                commands.SetComponent(entity, route);
            }
            ClearCombat(em, entity, commands);
            if (em.HasComponent<AgentDecision>(entity)) commands.SetComponent(entity, default(AgentDecision));
            if (em.HasComponent<AgentPerception>(entity)) commands.SetComponent(entity, default(AgentPerception));
            if (em.HasComponent<MovementProgress>(entity)) commands.SetComponent(entity, default(MovementProgress));
            if (em.HasComponent<LocalObstacleAvoidance>(entity)) commands.SetComponent(entity, default(LocalObstacleAvoidance));
            if (em.HasComponent<KnockdownSource>(entity))
            {
                var source = em.GetComponentData<KnockdownSource>(entity);
                source.HasPreviousPosition = 0;
                commands.SetComponent(entity, source);
            }
        }

        private static void ClearCombat(EntityManager em, Entity entity, EntityCommandBuffer commands)
        {
            if (em.HasComponent<CitizenMelee>(entity))
            {
                var melee = em.GetComponentData<CitizenMelee>(entity);
                melee.EndSwing(melee.Cooldown);
                commands.SetComponent(entity, melee);
            }
            if (em.HasComponent<ZombieAttack>(entity))
            {
                var attack = em.GetComponentData<ZombieAttack>(entity);
                attack.ClearManual();
                attack.State = ZombieAttackState.None;
                attack.AttackType = 0;
                attack.HitPending = attack.HitApplied = 0;
                attack.HitTarget = attack.KnockdownVictim = attack.DamagedDoor = Entity.Null;
                attack.DoorStrike = false;
                commands.SetComponent(entity, attack);
                commands.SetComponent(entity, default(InfectedTarget));
                commands.SetBuffer<InfectedTargetExclusion>(entity);
            }
        }

        private struct Arrival
        {
            public Entity Entrance;
            public Entity Resident;
            public float3 Position;
            public float3 Approach;
        }

        private static void CloseBehindHuman(EntityManager em, Entity entrance)
        {
            // Opening and closing happen atomically; only the final state is observable.
            var door = em.GetComponentData<Door>(entrance);
            if (door.State != DoorState.Open) return;
            door.State = DoorState.Closed;
            em.SetComponentData(entrance, door);
        }

        private void ProcessMonsters(ref SystemState state, EntityCommandBuffer commands,
            NativeList<Arrival> arrivals, in CollisionWorld world)
        {
            var em = state.EntityManager;
            var sight = new LineOfSight(world, SystemAPI.GetComponentLookup<SightTransparent>(true),
                    SystemAPI.GetComponentLookup<LocalTransform>(true), SystemAPI.GetComponentLookup<CharacterBody>(true));
            var controls = SystemAPI.GetComponentLookup<CharacterControl>(true);
            SystemAPI.TryGetSingleton<ZombieVirusConfig>(out var virus);
            float radius = virus.EffectiveDetectionRadius;
            float radiusSq = radius * radius;
            foreach (var (target, attack, body, transform, health, entity) in
                     SystemAPI.Query<RefRW<InfectedTarget>, RefRO<ZombieAttack>, RefRO<KnockdownTarget>,
                         RefRO<LocalTransform>, RefRO<InfectedHealth>>()
                         .WithAll<ZombieTag>().WithNone<InsideBuilding>().WithEntityAccess())
            {
                if (health.ValueRO.Current <= 0f || body.ValueRO.State != BodyState.Standing)
                    continue;

                var position = transform.ValueRO.Position;
                float nearest = radiusSq;
                foreach (var arrival in arrivals)
                {
                    float distance = math.distancesq(position.xz, arrival.Position.xz);
                    if (distance >= nearest ||
                        math.distancesq(position.xz, arrival.Approach.xz) >= radiusSq ||
                        !sight.Visible(entity, arrival.Resident) ||
                        !sight.VisiblePoint(entity, arrival.Approach + math.up() * EntranceSightHeight))
                        continue;
                    nearest = distance;
                    target.ValueRW.WitnessedEntrance = arrival.Entrance;
                }

                if (CharacterControl.Owned(controls, entity)) continue;
                var entrance = target.ValueRO.KnownEntrance;
                if (entrance == Entity.Null || !target.ValueRO.HasMemory ||
                    attack.ValueRO.State != ZombieAttackState.None || attack.ValueRO.HitPending != 0 ||
                    !em.HasComponent<BuildingEntrance>(entrance))
                    continue;
                var area = em.GetComponentData<BuildingEntrance>(entrance);
                var capsule = MovementCapsule.FromBody(em.GetComponentData<CharacterBody>(entity), transform.ValueRO.Scale);
                if (!EntranceAccess.TryEntrance(em, entrance, area, position, true, out _) ||
                    math.dot(math.forward(transform.ValueRO.Rotation), area.Inward) < FacingDot ||
                    !EntranceAccess.CanPass(world, area, position, capsule))
                    continue;

                commands.AddComponent(entity, new InsideBuilding { Building = area.Building, Entrance = entrance });
                ClearStreetState(em, entity, commands);
            }
        }

        private void ProcessExits(ref SystemState state, EntityCommandBuffer commands,
            in ComponentLookup<BuildingEntrance> doors, in ComponentLookup<Building> buildings,
            in CollisionWorld world, in CitizenShelterConfig config)
        {
            var em = state.EntityManager;
            using var leaving = new NativeHashSet<Entity>(1, Allocator.Temp);
            using var used = new NativeList<ExitSpace>(Allocator.Temp);
            foreach (var (request, inside, transform, body, status, entity) in
                     SystemAPI.Query<RefRO<BuildingExitRequest>, RefRO<InsideBuilding>, RefRO<LocalTransform>,
                         RefRO<KnockdownTarget>, RefRO<CitizenStateComponent>>().WithEntityAccess())
            {
                commands.RemoveComponent<BuildingExitRequest>(entity);
                var exit = request.ValueRO.Entrance == Entity.Null ? inside.ValueRO.Entrance : request.ValueRO.Entrance;
                if (!doors.TryGetComponent(exit, out var door) || door.Available == 0 ||
                    door.Building != inside.ValueRO.Building || !buildings.HasComponent(door.Building) ||
                    body.ValueRO.State != BodyState.Standing || status.ValueRO.Value == CitizenState.Dead ||
                    (em.HasComponent<CitizenHealth>(entity) && em.GetComponentData<CitizenHealth>(entity).Current <= 0f) ||
                    (em.HasComponent<InfectedHealth>(entity) && em.GetComponentData<InfectedHealth>(entity).Current <= 0f))
                    continue;

                var outside = transform.ValueRO;
                outside.Position = door.ApproachPoint;
                outside.Position.y = transform.ValueRO.Position.y;
                outside.Rotation = door.Rotation;
                var capsule = MovementCapsule.FromBody(em.GetComponentData<CharacterBody>(entity), outside.Scale);
                if (!door.Contains(outside.Position) || !EntranceAccess.Fits(door, capsule) ||
                    !EntranceAccess.Clear(world, outside.Position, capsule) ||
                    !SpaceForExit(em, outside.Position, capsule.Radius, used))
                    continue;

                if (!em.HasComponent<Door>(exit)) continue;
                if (!em.HasComponent<ZombieTag>(entity))
                    CloseBehindHuman(em, exit);
                used.Add(new ExitSpace { Center = outside.Position.xz, Radius = capsule.Radius });
                // Only residents are relocated, after both street movement systems have finished.
                commands.SetComponent(entity, outside);
                commands.RemoveComponent<InsideBuilding>(entity);
                leaving.Add(entity);
                ClearCombat(em, entity, commands);
                if (em.HasComponent<CitizenIntent>(entity))
                    commands.SetComponent(entity, new CitizenIntent { RetryRemaining = config.RetryInterval,
                        ExcludedEntrance = exit, ExclusionRemaining = config.ExclusionDuration });
            }

            if (leaving.IsEmpty) return;
            foreach (var resident in SystemAPI.Query<RefRW<InsideBuilding>>())
                if (leaving.Contains(resident.ValueRO.IndoorTarget))
                    resident.ValueRW.ClearTarget();
        }

        private struct ExitSpace
        {
            public float2 Center;
            public float Radius;
        }

        private bool SpaceForExit(EntityManager em, float3 position, float radius, NativeList<ExitSpace> used)
        {
            foreach (var other in used)
                if (math.distance(other.Center, position.xz) < other.Radius + radius)
                    return false;
            using var street = _street.ToEntityArray(Allocator.Temp);
            foreach (var other in street)
            {
                if (em.GetComponentData<CitizenStateComponent>(other).Value == CitizenState.Dead)
                    continue;
                var transform = em.GetComponentData<LocalTransform>(other);
                var profile = em.GetComponentData<CharacterBody>(other);
                float clearance = math.max(MovementCapsule.FromBody(profile, transform.Scale).Radius,
                    profile.WorldCollisionRadius(transform.Scale));
                if (math.distance(transform.Position.xz, position.xz) < radius + clearance)
                    return false;
            }
            return true;
        }
    }
}
