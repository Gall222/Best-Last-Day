using Components;
using Systems.Movement;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Navigation
{
    public static class CitizenMovementController
    {
        private const float AvoidanceStrength = 1.5f;

        public static bool MoveDirect(ref LocalTransform transform, in CitizenMovement movement,
            in CharacterInput input, float3 crowd, float dt, in MovementObstacleProbe probe,
            bool keepFacing = false)
        {
            float3 desired = math.normalizesafe(input.Direction);
            if (dt <= 0f || math.lengthsq(desired) == 0f) return false;
            // Only lateral corrections. Neighbours cannot reverse the player's command.
            float3 lateral = crowd - desired * math.dot(crowd, desired);
            float3 direction = math.normalize(desired + lateral * AvoidanceStrength);
            if (!keepFacing)
            {
                var facing = MovementSteering.Steer(transform.Rotation, direction,
                    math.max(0f, movement.RotationSpeed) * dt, 1f);
                transform.Rotation = quaternion.LookRotationSafe(facing, math.up());
            }

            float3 start = transform.Position;
            float step = math.max(0f, input.Sprint ? movement.RunSpeed : movement.Speed) * dt;
            float free = probe.LimitStep(start, direction, step, out var hit);
            transform.Position += direction * free;
            if (free < step)
            {
                float3 normal = math.normalizesafe(new float3(hit.SurfaceNormal.x, 0f, hit.SurfaceNormal.z));
                float3 slide = direction - normal * math.dot(direction, normal);
                float length = math.length(slide);
                const float minTangent = 0.001f;
                if (length > minTangent)
                {
                    slide /= length;
                    transform.Position += slide * probe.LimitStep(transform.Position, slide, (step - free) * length);
                }
            }
            const float motionEpsilonSq = 1e-10f;
            return math.distancesq(start, transform.Position) > motionEpsilonSq;
        }

        public static MovementStepResult Move(
            ref LocalTransform transform,
            in CitizenMovement movement,
            CitizenState currentState,
            float3 targetPosition,
            float3 avoidance,
            float deltaTime,
            in CitizenPanicNavigation route,
            ref LocalObstacleAvoidance local,
            uint id,
            in LocalMovementSettings settings, float lateralOffset,
            in MovementObstacleProbe obstacleProbe, float stationaryTime = 0f, float stopDistance = 0f)
        {
            MovementStepResult result;
            float3 currentPosition = transform.Position;

            float3 direction = targetPosition - currentPosition;
            float distance = math.length(direction);

            if (distance < 0.0001f)
                return LocalMovementCalculator.EmptyStep();

            direction /= distance;

            bool panic = currentState == CitizenState.Panic;
            bool onGraph = panic && route.Phase != PanicRoutePhase.None &&
                           route.Phase != PanicRoutePhase.Fallback;
            // Both planners use (-z, x) for the positive side. Break zero-offset ties without Random.
            float preference = lateralOffset != 0f ? lateralOffset : ((id & 1u) == 0 ? 1f : -1f);
            var command = new LocalMovementCommand
            {
                Position = currentPosition,
                Rotation = transform.Rotation,
                Direction = direction,
                Speed = panic ? movement.RunSpeed : movement.Speed,
                DeltaTime = deltaTime,
                MaxDistance = onGraph ? float.PositiveInfinity : math.max(0f, distance - stopDistance),
                ApproachTarget = !panic,
                PivotIfBehind = route.Phase == PanicRoutePhase.Entering || !onGraph,
                TurnRate = settings.TurnRate,
                Preference = panic ? route.LateralPreference : preference,
                SafetyMargin = settings.SafetyMargin,
                StationaryTime = stationaryTime,
                Id = id,
                Crowd = avoidance,
                CrowdStrength = AvoidanceStrength
            };
            result = LocalMovementCalculator.Calculate(command, settings.Obstacles, settings.Progress,
                obstacleProbe, ref local, out var horizontalDirection, out var finalDirection);
            // A failed release still applies the turn computed before the cast.
            if (result.Requested == 0f && local.Phase == ObstacleAvoidancePhase.NoLocalDirection)
                return result;

            transform.Position += finalDirection * result.Actual;
            if (math.lengthsq(horizontalDirection) > 0.001f)
                transform.Rotation = quaternion.LookRotationSafe(horizontalDirection, math.up());
            return result;
        }
    }
}
