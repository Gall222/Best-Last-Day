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
}