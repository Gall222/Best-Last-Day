using Components;
using Settings;
using Unity.Entities;
using UnityEngine;

namespace Authoring
{
    public class CitizenPanicAuthoring : MonoBehaviour
    {
        public CitizenPanicSettings settings;

        class Baker : Baker<CitizenPanicAuthoring>
        {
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

                DependsOn(authoring.settings);

                Entity entity = GetEntity(TransformUsageFlags.None);

                AddComponent(entity, new CitizenPanicConfig
                {
                    PanicDistance = authoring.settings.panicDistance,
                    TargetReachedDistance =
                        authoring.settings.targetReachedDistance,
                    RecoveryDuration = authoring.settings.recoveryDuration
                });
            }
        }
    }
}