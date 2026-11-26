
using Components;
using Unity.Collections;
using Unity.Entities;

namespace Systems.Knockdown
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial struct KnockdownStateSystem : ISystem
    {
        private EntityQuery _query;
        private EntityQuery _configQuery;

        public void OnCreate(ref SystemState state)
        {
            _query = state.GetEntityQuery(
                ComponentType.ReadWrite<KnockdownTarget>(),
                ComponentType.ReadOnly<CitizenStateComponent>()
            );

            _configQuery = state.GetEntityQuery(
                ComponentType.ReadOnly<KnockdownConfig>()
            );
        }

        public void OnUpdate(ref SystemState state)
        {
            if (_configQuery.CalculateEntityCount() != 1)
                return;

            KnockdownConfig config =
                _configQuery.GetSingleton<KnockdownConfig>();

            EntityManager entityManager = state.EntityManager;
            float deltaTime = SystemAPI.Time.DeltaTime;

            using var entities =
                _query.ToEntityArray(Allocator.Temp);

            foreach (Entity entity in entities)
            {
                KnockdownTarget target =
                    entityManager.GetComponentData<KnockdownTarget>(entity);

                CitizenStateComponent citizenState =
                    entityManager.GetComponentData<CitizenStateComponent>(entity);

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
                        UnityEngine.Debug.Log(
                            $"GettingUp: {entity}, Pose: {target.LyingPose}"
                        );
                        if (target.GetUpAnimationFinished == 0)
                            break;

                        target.State = BodyState.Standing;
                        target.Timer = 0f;
                        target.GetUpAnimationFinished = 0;
                        break;
                }

                entityManager.SetComponentData(entity, target);
            }
        }
    }
}
