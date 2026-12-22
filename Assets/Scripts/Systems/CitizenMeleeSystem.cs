using Components;
using Systems.Movement;
using Systems.Navigation;
using Systems.State;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Systems
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(CitizenStateMachineSystem))]
    [UpdateBefore(typeof(CitizenNavigationSystem))]
    public partial struct CitizenMeleeSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            bool configured = SystemAPI.TryGetSingleton<CitizenMeleeConfig>(out var config);
            var zombies = SystemAPI.GetComponentLookup<ZombieTag>(true);
            var controls = SystemAPI.GetComponentLookup<CharacterControl>(true);
            var positions = SystemAPI.GetComponentLookup<LocalTransform>(true);
            var probe = SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out var physics)
                ? new MovementObstacleProbe(physics.CollisionWorld) : MovementObstacleProbe.Disabled;
            float dt = SystemAPI.Time.DeltaTime;

            foreach (var (melee, decision, status, body, transform, entity) in
                     SystemAPI.Query<RefRW<CitizenMelee>, RefRO<AgentDecision>, RefRO<CitizenStateComponent>,
                         RefRO<KnockdownTarget>, RefRO<LocalTransform>>().WithAll<Citizen>().WithNone<InsideBuilding>().WithEntityAccess())
            {
                ref var swing = ref melee.ValueRW;
                swing.Cooldown = math.max(0f, swing.Cooldown - dt);
                swing.Moving = 0;
                if (swing.FinishBeforeAI || CharacterControl.Owned(controls, entity))
                {
                    if (swing.Phase == MeleePhase.Finished ||
                        (swing.Phase != MeleePhase.Ready && body.ValueRO.State != BodyState.Standing))
                        swing.EndSwing(config.Cooldown);
                    continue;
                }
                Entity victim = decision.ValueRO.Target;
                if (!configured || status.ValueRO.Value != CitizenState.Fighting ||
                    body.ValueRO.State != BodyState.Standing || !zombies.HasComponent(victim) ||
                    SystemAPI.HasComponent<InsideBuilding>(victim) ||
                    !positions.TryGetComponent(victim, out var target))
                {
                    if (swing.Phase != MeleePhase.Ready)
                        swing.EndSwing(config.Cooldown);
                    swing.Target = Entity.Null;
                    continue;
                }

                if (swing.Phase == MeleePhase.Finished ||
                    (swing.Phase != MeleePhase.Ready && swing.Target != victim))
                {
                    // Give the visual layer one update to cancel even with zero cooldown.
                    swing.EndSwing(config.Cooldown);
                    continue;
                }

                swing.Target = victim;
                if (swing.Phase == MeleePhase.Ready && swing.Cooldown <= 0f &&
                    CanStrike(transform.ValueRO, target.Position, config.Range, probe))
                    swing.Phase = MeleePhase.Starting;
            }
        }

        internal static bool CanStrike(in LocalTransform source, float3 target, float range,
            in MovementObstacleProbe probe)
        {
            const float facingThreshold = 0.95f;
            float3 offset = target - source.Position;
            float distance = math.length(offset.xz);
            if (math.lengthsq(offset) > range * range || distance < math.EPSILON)
                return false;
            float2 direction = offset.xz / distance;
            return math.dot(math.forward(source.Rotation).xz, direction) >= facingThreshold &&
                   !probe.TryProbe(source.Position, direction, distance, out _, out _);
        }
    }
}
