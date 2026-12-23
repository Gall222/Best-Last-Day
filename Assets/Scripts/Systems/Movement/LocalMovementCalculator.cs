using Components;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Systems.Movement
{
    // Direction is normalized in 3D. Crowd is the unscaled neighbour correction.
    internal struct LocalMovementCommand
    {
        public float3 Position;
        public quaternion Rotation;
        public float3 Direction;
        public float3 Crowd;
        public float CrowdStrength;
        public float Speed;
        public float DeltaTime;
        public float MaxDistance;
        public float TurnRate;
        public float Preference;
        public float SafetyMargin;
        public float StationaryTime;
        public uint Id;
        public bool PivotIfBehind;
        public bool ApproachTarget;
    }

    internal static class LocalMovementCalculator
    {
        private const float MinApproachAlignment = 0.5f; // 60 degrees, including lateral correction.
        private const float EscapeAlignment = 0.9999f;

        internal static float2 MoveDirect(ref LocalTransform transform, float3 command, float3 crowd,
            float strength, float speed, float turnRate, float dt, in MovementObstacleProbe probe, bool keepFacing)
        {
            if (dt <= 0f || math.lengthsq(command) == 0f) return default;
            float3 direction = ApplyLateralCorrection(command, crowd, strength, out _);
            if (!keepFacing)
            {
                var facing = MovementSteering.Steer(transform.Rotation, direction,
                    math.max(0f, turnRate) * dt, 1f);
                transform.Rotation = quaternion.LookRotationSafe(facing, math.up());
            }

            float3 start = transform.Position;
            float step = math.max(0f, speed) * dt;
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
            float3 delta = transform.Position - start;
            if (math.lengthsq(delta) <= motionEpsilonSq) return default;
            delta.y = 0f;
            return math.normalizesafe(math.mul(math.inverse(transform.Rotation), delta).xz);
        }

        internal static MovementStepResult EmptyStep()
        {
            MovementStepResult result = default;
#if UNITY_EDITOR
            result.Fraction = -1f;
            result.Distance = float.PositiveInfinity;
#endif
            return result;
        }

        internal static float3 ApplyLateralCorrection(float3 desired, float3 crowd, float strength, out float3 direction)
        {
            direction = math.normalizesafe(new float3(desired.x, 0f, desired.z));
            float3 lateral = crowd - direction * math.dot(crowd, direction);
            return math.normalizesafe(direction + lateral * strength, direction);
        }

        internal static void LimitStep(ref MovementStepResult result, in MovementObstacleProbe probe,
            float3 position, float3 direction, out ColliderCastHit hit)
        {
            result.Actual = probe.LimitStep(position, direction, result.Requested, out hit);
#if UNITY_EDITOR
            result.Direction = direction;
            if (math.any(hit.SurfaceNormal != 0f))
            {
                result.Fraction = hit.Fraction;
                result.Normal = hit.SurfaceNormal;
            }
#endif
        }

#if UNITY_EDITOR
        private static void RecordContact(ref MovementStepResult result, in MovementObstacleProbe.Contacts contacts)
        {
            for (int i = 0; i < contacts.Items.Length; i++)
                result.Distance = math.min(result.Distance, contacts.Items[i].Distance);
        }
#endif

        public static MovementStepResult Calculate(in LocalMovementCommand command,
            in ObstacleAvoidanceSettings settings, in MovementProgressSettings progress,
            in MovementObstacleProbe probe, ref LocalObstacleAvoidance local,
            out float3 horizontalDirection, out float3 finalDirection)
        {
            var result = EmptyStep();
            finalDirection = default;
            float3 direction = command.Direction;
            horizontalDirection = ApplyLateralCorrection(direction, command.Crowd, command.CrowdStrength,
                out float3 routeDirection);
            MovementObstacleProbe.Contacts contacts = default;
            bool measured = false;
            ObstacleEscapeCalculator.Tick(ref local, command.DeltaTime);
            if (ObstacleAvoidanceCalculator.Due(ref local, command.Id, command.DeltaTime, settings.CheckInterval))
            {
                measured = CheckDirection(command, settings, progress, probe, routeDirection,
                    horizontalDirection, ref local, out contacts);
                result.FailedCheck = local.Phase == ObstacleAvoidancePhase.NoLocalDirection;
            }

            if (local.Phase == ObstacleAvoidancePhase.NoLocalDirection)
            {
#if UNITY_EDITOR
                RecordContact(ref result, contacts);
#endif
                return result;
            }

            bool escaping = local.Phase == ObstacleAvoidancePhase.Escaping;
            bool avoiding = local.Phase == ObstacleAvoidancePhase.Avoiding;
            if (avoiding || local.Phase == ObstacleAvoidancePhase.Returning)
                horizontalDirection.xz = ObstacleAvoidanceCalculator.Apply(local, avoiding ? local.Direction : routeDirection.xz,
                    command.Crowd.xz * command.CrowdStrength);

            // Follow the verified ray during the short release leg.
            if (escaping)
                horizontalDirection.xz = local.Direction;
            float3 desired = horizontalDirection;
            horizontalDirection = MovementSteering.Steer(command.Rotation, desired,
                command.TurnRate * command.DeltaTime, command.Preference);
            // Allow a turn in place before moving towards a target behind the agent.
            bool pivot = avoiding ? math.dot(horizontalDirection, desired) < 0f :
                command.PivotIfBehind &&
                math.dot(horizontalDirection, direction) < 0f;
            if (escaping)
                pivot = math.dot(horizontalDirection, desired) < EscapeAlignment;
            // Inside the turning circle an oblique step can orbit the destination.
            // Keep the verified detour and release rays free to move away from it.
            if (command.ApproachTarget && !avoiding && !escaping && command.TurnRate > 0f &&
                command.MaxDistance <= command.Speed / command.TurnRate + command.Speed * command.DeltaTime &&
                math.lengthsq(routeDirection) > 0f)
                pivot |= math.dot(horizontalDirection, routeDirection) < MinApproachAlignment;

            if (pivot && !escaping && command.TurnRate > 0f)
            {
                float2 facing = math.forward(command.Rotation).xz;
                float angle = math.acos(math.clamp(math.dot(facing, desired.xz), -1f, 1f));
                result.PivotTime = angle / command.TurnRate;
            }

            // Preserve the slope to a finite target even when its XZ projection is very short.
            float horizontalScale = command.ApproachTarget ? math.length(direction.xz) : 1f;
            finalDirection = math.normalizesafe(new float3(horizontalDirection.x * horizontalScale,
                direction.y, horizontalDirection.z * horizontalScale));
            result.Requested = pivot ? 0f : math.min(command.Speed * command.DeltaTime, command.MaxDistance);
            LimitStep(ref result, probe, command.Position, finalDirection, out var hit);
            if (local.Phase == ObstacleAvoidancePhase.Escaping &&
                result.Requested > 0f && result.Actual == 0f && hit.Fraction == 0f)
            {
                if (!measured)
                    contacts = probe.Measure(command.Position);
                if (probe.CanRelease(command.Position, finalDirection, result.Requested, contacts))
                    result.Actual = result.Requested;
                else
                {
                    // A changed contact invalidates the committed ray. Do not repeat a failed
                    // distance+sweep sequence every frame while waiting for the next check.
                    local.Phase = ObstacleAvoidancePhase.NoLocalDirection;
                    local.EscapeRemaining = 0f;
                }
            }
#if UNITY_EDITOR
            RecordContact(ref result, contacts);
#endif
            return result;
        }

        // True when the contacts can also be reused for the physical step.
        private static bool CheckDirection(in LocalMovementCommand command,
            in ObstacleAvoidanceSettings settings, in MovementProgressSettings progress,
            in MovementObstacleProbe probe, float3 routeDirection, float3 horizontalDirection,
            ref LocalObstacleAvoidance local, out MovementObstacleProbe.Contacts contacts)
        {
            contacts = default;
            float3 returnDirection = horizontalDirection;
            if (local.Phase != ObstacleAvoidancePhase.None)
                returnDirection.xz = ObstacleAvoidanceCalculator.Apply(local, routeDirection.xz,
                    command.Crowd.xz * command.CrowdStrength);
            float3 forecast = MovementSteering.Steer(command.Rotation, returnDirection,
                command.TurnRate * settings.CheckInterval, command.Preference);
            if (!ObstacleEscapeCalculator.Continue(ref local, command.Position, routeDirection.xz,
                    probe, command.Speed, settings.CheckInterval))
            {
                float2 facing = math.forward(command.Rotation).xz;
                ObstacleAvoidanceCalculator.Check(ref local, settings, probe,
                    command.Position, routeDirection.xz, forecast.xz, facing,
                    command.Speed, command.TurnRate, command.SafetyMargin, command.Preference,
                    command.ApproachTarget ? command.MaxDistance * math.length(command.Direction.xz) : float.PositiveInfinity);
                bool waiting = local.Phase == ObstacleAvoidancePhase.NoLocalDirection;
                bool stalled = command.StationaryTime >= progress.ProgressCheckInterval;
                // A new direction may already be clear despite a previous stop.
                bool searching = local.ClearChecks == 0 &&
                    (waiting || (stalled && local.Phase == ObstacleAvoidancePhase.Avoiding));
                if (local.EscapeCooldown <= 0f && searching && command.Speed > 0f &&
                    command.TurnRate > 0f && math.lengthsq(routeDirection) > 0f)
                {
                    contacts = probe.Measure(command.Position);
                    if (stalled || contacts.Items.Length > 0)
                        ObstacleEscapeCalculator.Search(ref local, probe, command.Position,
                            routeDirection.xz, facing, command.Preference, command.Speed,
                            command.TurnRate, settings, progress, contacts, command.Crowd.xz);
                    return true;
                }
            }
            return false;
        }
    }
}
