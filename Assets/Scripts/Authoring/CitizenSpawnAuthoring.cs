using Components;
using Settings;
using Unity.Entities;
using UnityEngine;
using Unity.Mathematics;

namespace Authoring
{
    public class CitizenSpawnAuthoring : MonoBehaviour
    {
        public CitizenSpawnSettings settings;
        [Tooltip("Leave empty to use HumanBody.")]
        public CharacterBodyProfile bodyProfile;

        class Baker : Baker<CitizenSpawnAuthoring>
        {
            public override void Bake(CitizenSpawnAuthoring authoring)
            {
                if (authoring.settings == null)
                {
                    Debug.LogError(
                        "CitizenSpawnSettings not assigned!",
                        authoring
                    );
                    return;
                }

                if (authoring.settings.prefabs.Count == 0)
                {
                    Debug.LogError(
                        "No citizen visual variants assigned!",
                        authoring
                    );
                    return;
                }

                DependsOn(authoring.settings);
                var profile = CharacterBodyProfile.Resolve(authoring.bodyProfile);
                DependsOn(profile);

                Entity entity = GetEntity(TransformUsageFlags.None);
                
                var settings = authoring.settings;
                var walking = CitizenWalkingConfig.Create(settings.walkingMaxTurnSpeed,
                    settings.walkingObstacleCheckInterval, settings.walkingMinObstacleProbeDistance);
                if (!walking.Obstacles.IsValid || !math.isfinite(walking.TurnRate) || walking.TurnRate <= 0f)
                {
                    Debug.LogWarning("Invalid walking settings. Using walking defaults.", authoring);
                    walking = CitizenWalkingConfig.Create();
                }
                AddComponent(entity, new CitizenWalkingConfig { Movement = walking });
                AddComponent(entity, CitizenShelterConfig.Create(settings.shelterRetryInterval,
                    settings.shelterExclusionDuration, settings.shelterCrowdCost,
                    settings.shelterDangerRadius, settings.shelterDangerMemory));

                AddComponent(entity, new CitizenSpawnConfig
                {
                    Body = profile.Body,
                    Count = authoring.settings.count,
                    HasSpawned = false,
                    Speed = authoring.settings.speed,
                    RunSpeed = authoring.settings.runSpeed,
                    RotationSpeed = authoring.settings.rotationSpeed,
                    MaxHealth = authoring.settings.maxHealth,
                    AggressionRange = new float2(
                        authoring.settings.aggression.Min, authoring.settings.aggression.Max),
                    CourageRange = new float2(
                        authoring.settings.courage.Min, authoring.settings.courage.Max),
                    FearRange = new float2(
                        authoring.settings.fear.Min, authoring.settings.fear.Max),
                    CuriosityRange = new float2(
                        authoring.settings.curiosity.Min, authoring.settings.curiosity.Max),
                    PanicResistanceRange = new float2(
                        authoring.settings.panicResistance.Min, authoring.settings.panicResistance.Max),
                    ClumsinessRange = new float2(
                        authoring.settings.clumsiness.Min, authoring.settings.clumsiness.Max)
                });

                var catalog = DependsOn(ItemCatalog.ForBaking());
                var definitions = catalog.BuildDefinitions();
                AddBuffer<ItemDefinition>(entity).CopyFrom(definitions);
                var items = AddBuffer<ItemWorldPrefab>(entity);
                for (int i = 0; i < definitions.Length; i++)
                {
                    if (definitions[i].Category == ItemCategory.Consumable) continue;
                    var prefab = catalog.WorldPrefabAt(i);
                    Entity template = Entity.Null;
                    if (prefab)
                    {
                        var item = GetComponent<ItemAuthoring>(prefab);
                        if (item && item.DefinitionId == definitions[i].Id)
                            template = GetEntity(prefab, TransformUsageFlags.Dynamic);
                        else
                            Debug.LogError($"Invalid world prefab for item {definitions[i].Id}", prefab);
                    }
                    items.Add(new ItemWorldPrefab
                    {
                        DefinitionId = definitions[i].Id,
                        DisplayName = catalog.DisplayNameAt(i),
                        Prefab = template
                    });
                }

                var buffer =
                    AddBuffer<CitizenVisualVariantElement>(entity);

                for (int i = 0; i < authoring.settings.prefabs.Count; i++)
                {
                    CitizenVisualVariant variant =
                        authoring.settings.prefabs[i];

                    DependsOn(variant);
                    if (variant == null || variant.prefab == null)
                    {
                        Debug.LogWarning(
                            $"CitizenSpawnAuthoring: visual variant {i} is missing!",
                            authoring
                        );
                        continue;
                    }

                    buffer.Add(new CitizenVisualVariantElement
                    {
                        VariantId = i,
                        Weight = Mathf.Max(1, variant.weight)
                    });
                }
            }
        }
    }
}
