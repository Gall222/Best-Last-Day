using Components;
using Settings;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Authoring
{
    public class CitizenPanicAuthoring : MonoBehaviour
    {
        public CitizenPanicSettings settings;

        class Baker : Baker<CitizenPanicAuthoring>
        {
            private static bool ValidRange(float min, float max) =>
                min > 0f && max >= min && math.isfinite(max);

            public override void Bake(CitizenPanicAuthoring authoring)
            {
                if (authoring.settings == null)
                {
                    Debug.LogError(
                        "CitizenPanicSettings not assigned!",
                        authoring
                    );
                    return;
                }

                var settings = authoring.settings;
                DependsOn(settings);
                if (!ValidRange(settings.panicDurationMin, settings.panicDurationMax) ||
                    !ValidRange(settings.terrifiedDurationMin, settings.terrifiedDurationMax) ||
                    !ValidRange(settings.targetReachedDistance, settings.panicDistance) ||
                    settings.panicDistance <= settings.targetReachedDistance)
                {
                    Debug.LogError("Invalid panic settings: durations must be positive and ordered, " +
                                   "escape distance must exceed the positive arrival threshold.", authoring);
                    return;
                }

                if (!math.isfinite(settings.graphRetryInterval) || settings.graphRetryInterval <= 0f ||
                    !math.isfinite(settings.safetyMargin) || settings.safetyMargin < 0f ||
                    settings.maxEntryCandidates < 1 ||
                    settings.maxEntryCandidates > CitizenPanicConfig.EntryCandidateLimit ||
                    !ValidRange(settings.minSegmentProgress, settings.entryLookAheadDistance) ||
                    settings.minSegmentProgress <= settings.targetReachedDistance)
                {
                    Debug.LogError("Invalid Panic Graph Navigation settings. Check retry interval, margin, " +
                                   "candidate count and arrival threshold < minimum progress <= look-ahead.", authoring);
                    return;
                }

                float turnRate = math.radians(settings.panicMaxTurnSpeed);
                if (!math.isfinite(settings.lookAheadTime) || settings.lookAheadTime <= 0f ||
                    !math.isfinite(turnRate) || turnRate <= 0f)
                {
                    Debug.LogError("Panic look-ahead time and turn speed must be finite and positive.", authoring);
                    return;
                }

                var obstacles = new ObstacleAvoidanceSettings
                {
                    LookAheadTime = settings.obstacleLookAheadTime,
                    MinDistance = settings.minObstacleProbeDistance,
                    AngleStep = math.radians(settings.obstacleAvoidanceAngleStep),
                    MaxAngle = math.radians(settings.obstacleAvoidanceMaxAngle),
                    CheckInterval = settings.obstacleCheckInterval,
                    SideHoldTime = settings.obstacleSideHoldTime,
                };
                if (!obstacles.IsValid)
                {
                    Debug.LogError("Invalid Panic Obstacle Avoidance settings. Use finite positive values, " +
                                   "angle step <= maximum <= 90 degrees.", authoring);
                    return;
                }

                if (!ValidRange(settings.progressCheckInterval, settings.blockedDuration) ||
                    settings.blockedDuration < 2f * settings.progressCheckInterval ||
                    settings.blockedDuration < 2f * obstacles.CheckInterval ||
                    !ValidRange(settings.minProgressSpeedRatio, 1f) ||
                    !math.isfinite(settings.failedConnectionRetryDelay) || settings.failedConnectionRetryDelay <= 0f)
                {
                    Debug.LogError("Invalid Panic Blockage Detection settings. Use finite positive values, " +
                        "ratio <= 1 and duration covering at least two progress and obstacle checks.", authoring);
                    return;
                }

                if (!math.isfinite(settings.panicStationaryAnimationDelay) || settings.panicStationaryAnimationDelay <= 0f ||
                    !math.isfinite(settings.panicMovementResumeDelay) || settings.panicMovementResumeDelay <= 0f)
                {
                    Debug.LogError("Panic Movement Animation delays must be finite and positive.", authoring);
                    return;
                }

                Entity entity = GetEntity(TransformUsageFlags.None);

                AddComponent(entity, new CitizenPanicConfig
                {
                    PanicDistance = settings.panicDistance,
                    TargetReachedDistance = settings.targetReachedDistance,
                    PanicDurationMin = settings.panicDurationMin,
                    PanicDurationMax = settings.panicDurationMax,
                    TerrifiedDurationMin = settings.terrifiedDurationMin,
                    TerrifiedDurationMax = settings.terrifiedDurationMax,
                    GraphRetryInterval = settings.graphRetryInterval,
                    SafetyMargin = settings.safetyMargin,
                    MaxEntryCandidates = settings.maxEntryCandidates,
                    EntryLookAheadDistance = settings.entryLookAheadDistance,
                    MinSegmentProgress = settings.minSegmentProgress,
                    LookAheadTime = settings.lookAheadTime,
                    PanicMaxTurnRadiansPerSecond = turnRate,
                    Obstacles = obstacles,
                    Progress = new MovementProgressSettings
                    {
                        ProgressCheckInterval = settings.progressCheckInterval,
                        BlockedDuration = settings.blockedDuration,
                        MinProgressSpeedRatio = settings.minProgressSpeedRatio
                    },
                    FailedConnectionRetryDelay = settings.failedConnectionRetryDelay,
                    PanicStationaryAnimationDelay = settings.panicStationaryAnimationDelay,
                    PanicMovementResumeDelay = settings.panicMovementResumeDelay
                });
            }
        }
    }
}
