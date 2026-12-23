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
        private const float FacingThreshold = 0.95f;

        public void OnUpdate(ref SystemState state)
        {
            bool configured = SystemAPI.TryGetSingleton<CitizenMeleeConfig>(out var config);
            var zombies = SystemAPI.GetComponentLookup<ZombieTag>(true);
            var controls = SystemAPI.GetComponentLookup<CharacterControl>(true);
            var inputs = SystemAPI.GetComponentLookup<CharacterInput>();
            SystemAPI.TryGetSingleton<LocalPlayer>(out var player);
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
                bool owned = CharacterControl.Owned(controls, entity);
                if (swing.FinishBeforeAI || owned)
                {
                    bool requested = owned && controls[entity].PlayerId == player.PlayerId &&
                        inputs.HasComponent(entity) && inputs[entity].AttackRequested;
                    float3 direction = default;
                    if (requested)
                    {
                        var input = inputs[entity];
                        input.AttackRequested = false; // Busy and cooldown presses expire on this tick.
                        direction = input.AimDirection(config.Range);
                        inputs[entity] = input;
                    }
                    bool able = configured && body.ValueRO.State == BodyState.Standing &&
                        status.ValueRO.Value != CitizenState.Dead;
                    if (swing.Phase == MeleePhase.Finished || (!able && swing.Phase != MeleePhase.Ready))
                        swing.EndSwing(config.Cooldown);
                    else if (swing.Phase == MeleePhase.Turning)
                    {
                        if (!owned || !inputs.HasComponent(entity) || !inputs[entity].AimHeld)
                        {
                            swing.EndSwing(swing.Cooldown);
                            continue;
                        }
                        const float aligned = .9999f;
                        if (math.dot(math.forward(transform.ValueRO.Rotation), swing.ManualDirection) >= aligned)
                            swing.Phase = MeleePhase.Starting;
                    }
                    else if (able && requested && swing.Phase == MeleePhase.Ready &&
                             swing.Cooldown <= 0f &&
                             math.dot(math.forward(transform.ValueRO.Rotation), direction) >= FacingThreshold &&
                             SystemAPI.HasComponent<CitizenHealth>(entity) &&
                             SystemAPI.GetComponent<CitizenHealth>(entity).Current > 0f)
                    {
                        swing = new CitizenMelee
                        {
                            Phase = MeleePhase.Turning,
                            ManualDirection = math.normalize(direction),
                            FinishBeforeAI = true
                        };
                    }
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
            in MovementObstacleProbe probe) =>
            CanStrike(source.Position, math.forward(source.Rotation), target, range, probe);

        internal static bool CanStrike(float3 origin, float3 facing, float3 target, float range,
            in MovementObstacleProbe probe)
        {

            float3 offset = target - origin;
            float distance = math.length(offset.xz);
            if (math.lengthsq(offset) > range * range || distance < math.EPSILON)
                return false;
            float2 direction = offset.xz / distance;
            return math.dot(facing.xz, direction) >= FacingThreshold &&
                   !probe.TryProbe(origin, direction, distance, out _, out _);
        }
    }
}
