
using Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems.Knockdown
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(KnockdownEventProcessingSystem))]
    [UpdateAfter(typeof(Systems.CitizenDeathStartSystem))]
    [UpdateBefore(typeof(Systems.CitizenReviveSystem))]
    public partial struct KnockdownStateSystem : ISystem
    {
        private EntityQuery _query;
        private EntityQuery _configQuery;
        private Random _random;

        public void OnCreate(ref SystemState state)
        {
            _query = state.GetEntityQuery(
                ComponentType.ReadWrite<KnockdownTarget>(),
                ComponentType.ReadOnly<CitizenStateComponent>(),
                ComponentType.Exclude<InsideBuilding>()
            );

            _configQuery = state.GetEntityQuery(
                ComponentType.ReadOnly<KnockdownConfig>()
            );

            _random = Random.CreateFromIndex(12345);
        }

        public void OnUpdate(ref SystemState state)
        {
            if (_configQuery.CalculateEntityCount() != 1)
                return;

            KnockdownConfig config =
                _configQuery.GetSingleton<KnockdownConfig>();

            EntityManager entityManager = state.EntityManager;
            float deltaTime = SystemAPI.Time.DeltaTime;

            using var entities = _query.ToEntityArray(Allocator.Temp);

            foreach (Entity entity in entities)
            {
                KnockdownTarget target =
                    entityManager.GetComponentData<KnockdownTarget>(entity);

                CitizenStateComponent citizenState =
                    entityManager.GetComponentData<CitizenStateComponent>(entity);

                if (citizenState.Value == CitizenState.Dead &&
                    target.State != BodyState.Falling &&
                    target.State != BodyState.Lying)
                {
                    target = BeginFall(
                        target,
                        _random.NextBool()
                            ? LyingPose.Back
                            : LyingPose.Front
                    );
                }
                else
                {
                    switch (target.State)
                    {
                        case BodyState.Falling:
                            if (target.FallAnimationFinished == 0)
                                break;

                            target.State = BodyState.Lying;
                            target.Timer = 0f;
                            target.FallAnimationFinished = 0;
                            break;

                        case BodyState.Lying:
                            if (citizenState.Value == CitizenState.Dead)
                                break;

                            target.Timer += deltaTime;

                            if (target.Timer < config.GetUpDelay)
                                break;

                            target.State = BodyState.GettingUp;
                            target.Timer = 0f;
                            target.GetUpAnimationFinished = 0;
                            break;

                        case BodyState.GettingUp:
                            if (target.GetUpAnimationFinished == 0)
                                break;

                            target.State = BodyState.Standing;
                            target.CollisionCooldown = math.max(target.CollisionCooldown,
                                config.GetUpCollisionProtection);
                            target.Timer = 0f;
                            target.GetUpAnimationFinished = 0;
                            break;
                    }
                }

                entityManager.SetComponentData(entity, target);
            }

            Entity configEntity = _configQuery.GetSingletonEntity();
            if (!entityManager.HasBuffer<KnockdownEvent>(configEntity))
                return;

            DynamicBuffer<KnockdownEvent> events =
                entityManager.GetBuffer<KnockdownEvent>(configEntity);

            for (int i = 0; i < events.Length; i++)
            {
                KnockdownEvent request = events[i];
                if (request.Accepted == 0)
                    continue;

                request.Accepted = 0;
                events[i] = request;

                if (!entityManager.Exists(request.Target) ||
                    entityManager.HasComponent<InsideBuilding>(request.Target) ||
                    entityManager.HasComponent<InsideBuilding>(request.Source) ||
                    !entityManager.HasComponent<KnockdownTarget>(request.Target) ||
                    !entityManager.HasComponent<CitizenStateComponent>(request.Target))
                {
                    continue;
                }

                CitizenStateComponent targetState =
                    entityManager.GetComponentData<CitizenStateComponent>(request.Target);
                KnockdownTarget target =
                    entityManager.GetComponentData<KnockdownTarget>(request.Target);

                // Death takes precedence over a collision request in the same update.
                if (targetState.Value == CitizenState.Dead ||
                    target.State != BodyState.Standing)
                {
                    continue;
                }

                target = BeginFall(target, request.LyingPose);
                entityManager.SetComponentData(request.Target, target);
            }
        }

        private static KnockdownTarget BeginFall(
            KnockdownTarget target,
            LyingPose lyingPose)
        {
            target.State = BodyState.Falling;
            target.LyingPose = lyingPose;
            target.Timer = 0f;
            target.FallAnimationFinished = 0;
            target.GetUpAnimationFinished = 0;
            return target;
        }
    }
}
