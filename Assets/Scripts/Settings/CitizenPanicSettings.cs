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
        
        [Header("Recovery")]
        [Min(0f)]
        public float recoveryDuration = 5f;
    }
}