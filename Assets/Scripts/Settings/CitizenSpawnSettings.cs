using System.Collections.Generic;
using UnityEngine;

namespace Settings
{
    [System.Serializable]
    public struct FloatRange
    {
        [Min(0f)]
        public float Min;

        [Min(0f)]
        public float Max;
    }
    
    [CreateAssetMenu(
        fileName = "CitizenSpawnSettings",
        menuName = "Game/Settings/Spawn Settings"
    )]
    public class CitizenSpawnSettings : ScriptableObject
    {
        [Header("Spawn")]
        [Min(0)]
        public int count = 100;

        [Header("Movement")]
        public float speed = 1.5f;
        public float runSpeed = 3f;
        public float rotationSpeed = 5f;
        [Min(0.01f)] public float walkingMaxTurnSpeed = Components.CitizenWalkingConfig.DefaultTurnDegrees;
        [Min(0.01f)] public float walkingObstacleCheckInterval = Components.CitizenWalkingConfig.DefaultInterval;
        [Min(0.01f)] public float walkingMinObstacleProbeDistance = Components.CitizenWalkingConfig.DefaultDistance;

        [Header("Shelter search")]
        [Min(0.1f)] public float shelterRetryInterval = Components.CitizenShelterConfig.DefaultRetry;
        [Min(0.1f)] public float shelterExclusionDuration = Components.CitizenShelterConfig.DefaultExclusion;
        [Tooltip("Extra distance in metres at one incoming citizen per place.")]
        [Min(0f)] public float shelterCrowdCost = Components.CitizenShelterConfig.DefaultCrowdCost;
        [Min(0f)] public float shelterDangerRadius = Components.CitizenShelterConfig.DefaultDangerRadius;
        [Min(0f)] public float shelterDangerMemory = Components.CitizenShelterConfig.DefaultDangerMemory;

        [Header("Health")]
        public float maxHealth = 100f;

        [Header("Visual Variants")]
        public List<CitizenVisualVariant> prefabs = new();
        
        [Header("Agent Personality")]
        public FloatRange aggression = new() { Min = 0.1f, Max = 0.8f };
        public FloatRange courage = new() { Min = 0.1f, Max = 0.9f };
        public FloatRange fear = new() { Min = 0.2f, Max = 0.9f };
        public FloatRange curiosity = new() { Min = 0.1f, Max = 0.9f };
        public FloatRange panicResistance = new() { Min = 0.1f, Max = 0.9f };
        public FloatRange clumsiness = new() { Min = 0.05f, Max = 0.5f };
    }
}