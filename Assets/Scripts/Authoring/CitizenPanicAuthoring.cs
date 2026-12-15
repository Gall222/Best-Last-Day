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

                Entity entity = GetEntity(TransformUsageFlags.None);

                AddComponent(entity, new CitizenPanicConfig
                {
                    PanicDistance = settings.panicDistance,
                    TargetReachedDistance = settings.targetReachedDistance,
                    PanicDurationMin = settings.panicDurationMin,
                    PanicDurationMax = settings.panicDurationMax,
                    TerrifiedDurationMin = settings.terrifiedDurationMin,
                    TerrifiedDurationMax = settings.terrifiedDurationMax
                });
            }
        }
    }
}