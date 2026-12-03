using System.Collections.Generic;
using UnityEngine;

namespace Settings
{
    [CreateAssetMenu(
        fileName = "CitizenVisualVariant",
        menuName = "Game/Settings/Citizen Visual Variant"
    )]
    public class CitizenVisualVariant : ScriptableObject
    {
        public GameObject prefab;

        [Min(1)]
        public int weight = 1;
    }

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