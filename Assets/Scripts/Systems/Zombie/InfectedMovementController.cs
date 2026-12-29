using Components;
using Systems.Movement;
using Systems.Navigation;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Zombie
{
    public static class InfectedMovementController
    {
        private const float MinDirectionLength = 0.0001f;
        private const float StopTolerance = 0.00001f;

        internal static CharacterMotion MoveDirect(ref LocalTransform transform, float speed, in ZombieAttack attack,
            in CharacterInput input, float dt, in InfectedMovementConfig config, in MovementObstacleProbe probe,
            in NativeParallelMultiHashMap<int2, NeighborGridEntry> grid, float radius, float largest, Entity entity)
        {
            bool aiming = input.AimHeld && attack.AttackRange > 0f;
            bool combat = aiming || attack.Manual || input.FreeAim;
            var motion = new CharacterMotion { Aiming = aiming, Combat = combat };
            float turnRate = config.Local.TurnRate;
            if (aiming || attack.Manual)
            {
                float3 direction = attack.Manual ? attack.ManualDirection : input.AimDirection(attack.AttackRange);
                float3 facing = MovementSteering.Steer(transform.Rotation, direction,
                    turnRate * dt, 1f);
                transform.Rotation = quaternion.LookRotationSafe(facing, math.up());
            }

            if (math.lengthsq(input.Direction) > 0f)
            {
                float3 crowd = NeighborAvoidanceCalculator.Calculate(transform.Position, input.Direction,
                    config.AvoidanceRadius, grid, radius, largest, entity);
                motion.LocalDirection = LocalMovementCalculator.MoveDirect(ref transform, input.Direction, crowd,
                    config.AvoidanceStrength, speed, turnRate, dt, probe, combat);
            }
            return motion;
        }

        // A facing-only update is intentional and must not enter progress sampling.
        internal static bool Move(ref LocalTransform transform, float speed, float3 targetPosition,
            float stopDistance, float attackRange, float dt, uint id, in InfectedMovementConfig config,
            in MovementObstacleProbe probe, ref LocalObstacleAvoidance local,
            float stationaryTime, in NativeParallelMultiHashMap<int2, NeighborGridEntry> grid, float radius, float largest,
            Entity victim, out MovementStepResult step)
        {
            ref readonly var settings = ref config.Local;
            step = default;
            float3 direction = targetPosition - transform.Position;
            direction.y = 0f;
            float distance = math.length(direction);
            if (distance < MinDirectionLength)
                return false;

            direction /= distance;
            float preference = (id & 1u) == 0 ? 1f : -1f;
            float remaining = distance - stopDistance;
            // At world coordinates far from zero a sub-ULP step may never change Position.
            // Never stop early outside the actual attack radius.
            if (remaining <= 0f || (remaining <= StopTolerance && distance <= attackRange) || speed <= 0f)
            {
                float3 facing = MovementSteering.Steer(transform.Rotation, direction,
                    settings.TurnRate * dt, preference);
                transform.Rotation = quaternion.LookRotationSafe(facing, math.up());
                return false;
            }

            float3 crowd = NeighborAvoidanceCalculator.Calculate(transform.Position, direction,
                config.AvoidanceRadius, grid, radius, largest, victim);
            var command = new LocalMovementCommand
            {
                Position = transform.Position,
                Rotation = transform.Rotation,
                Direction = direction,
                Crowd = crowd,
                CrowdStrength = config.AvoidanceStrength,
                Speed = speed,
                DeltaTime = dt,
                MaxDistance = remaining,
                TurnRate = settings.TurnRate,
                Preference = preference,
                SafetyMargin = settings.SafetyMargin,
                StationaryTime = stationaryTime,
                Id = id,
                PivotIfBehind = true,
                ApproachTarget = true
            };
            step = LocalMovementCalculator.Calculate(command, settings.Obstacles, settings.Progress,
                probe, ref local, out var heading, out var travel);
            // NoLocalDirection can return before Steering. Never snap to the unverified heading.
            if (step.Requested == 0f && local.Phase == ObstacleAvoidancePhase.NoLocalDirection)
                return true;

            transform.Position += travel * step.Actual;
            transform.Rotation = quaternion.LookRotationSafe(heading, math.up());
            return true;
        }
    }
}
