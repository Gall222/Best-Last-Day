using Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateBefore(typeof(CitizenDeathProgressSystem))]
    public partial struct CitizenDeathStartSystem : ISystem
    {
        private EntityQuery _query;
        private EntityQuery _configQuery;
        
        private Random _random;

        public void OnCreate(ref SystemState state)
        {
            _query = state.GetEntityQuery(
                ComponentType.ReadOnly<Citizen>(),
                ComponentType.ReadOnly<CitizenHealth>(),
                ComponentType.ReadWrite<CitizenStateComponent>(),
                ComponentType.ReadWrite<KnockdownTarget>(),
                ComponentType.Exclude<CitizenDeathProgress>(),
                ComponentType.Exclude<ZombieTag>()
            );
            _configQuery = state.GetEntityQuery(
                ComponentType.ReadOnly<ZombieVirusConfig>()
            );
            _random = Random.CreateFromIndex(12345);
        }

        public void OnUpdate(ref SystemState state)
        {
            if (_configQuery.CalculateEntityCount() != 1)
                return;

            var config = _configQuery.GetSingleton<ZombieVirusConfig>();

            var entityManager = state.EntityManager;

            using var entities =
                _query.ToEntityArray(Allocator.Temp);

            foreach (Entity entity in entities)
            {
                var health =
                    entityManager.GetComponentData<CitizenHealth>(entity);

                if (health.Current > 0f)
                    continue;

                var citizenState =
                    entityManager.GetComponentData<CitizenStateComponent>(entity);

                citizenState.Value = CitizenState.Dead;
                
                var knockdownTarget =
                    entityManager.GetComponentData<KnockdownTarget>(entity);

                if (knockdownTarget.State != BodyState.Falling &&
                    knockdownTarget.State != BodyState.Lying)
                {
                    knockdownTarget.State = BodyState.Falling;
                    knockdownTarget.LyingPose = _random.NextBool()
                        ? LyingPose.Back
                        : LyingPose.Front;

                    knockdownTarget.Timer = 0f;
                    knockdownTarget.FallAnimationFinished = 0;
                    knockdownTarget.GetUpAnimationFinished = 0;

                    entityManager.SetComponentData(entity, knockdownTarget);
                }

                entityManager.SetComponentData(
                    entity,
                    citizenState
                );

                entityManager.AddComponentData(
                    entity,
                    new CitizenDeathProgress
                    {
                        ElapsedTime = 0f,
                        Duration = math.max(0.1f, config.SkinChangeDuration),
                        Amount = 0f
                    }
                );
            }
        }
    }
}