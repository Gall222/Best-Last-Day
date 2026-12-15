using UnityEngine;

namespace Settings
{
    [CreateAssetMenu(
        fileName = "CitizenPanicSettings",
        menuName = "Game/Settings/Citizen Panic"
    )]
    public class CitizenPanicSettings : ScriptableObject
    {
        [Header("Panic Movement")]
        [Min(0f)]
        public float panicDistance = 25f;

        [Min(0.01f)]
        public float targetReachedDistance = 0.15f;
        
        [Header("Panic Duration")]
        [Min(0.01f)] public float panicDurationMin = 5f;
        [Min(0.01f)] public float panicDurationMax = 10f;

        [Header("Terrified Duration")]
        [Min(0.01f)] public float terrifiedDurationMin = 3f;
        [Min(0.01f)] public float terrifiedDurationMax = 7f;
    }
}