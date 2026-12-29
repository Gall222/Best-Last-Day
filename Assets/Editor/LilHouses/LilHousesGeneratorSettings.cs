using UnityEngine;

namespace LilHouses.Editor
{
    [System.Flags]
    internal enum Category
    {
        Buildings = 1, Modular = 2, Doors = 4, Windows = 8, Roads = 16, Vehicles = 32,
        Props = 64, Ground = 128, Signs = 256, Rail = 512
    }

    internal sealed class LilHousesGeneratorSettings : ScriptableObject
    {
        internal const string Root = "Assets/Art/Environment/LilHouses";
        internal const string Data = Root + "/EditorData";
        internal const string Output = Root + "/Prefabs";
        internal const string Location = Data + "/GeneratorSettings.asset";

        public GameObject source;
        [Min(.001f)] public float baseScale = 11f;
        [Min(.001f)] public float vehicleMultiplier = 1f;
        [Min(.001f)] public float propMultiplier = 1f;

        internal float Scale(Category category) => baseScale * (category switch
        {
            Category.Vehicles => vehicleMultiplier,
            Category.Props => propMultiplier,
            _ => 1f
        });
    }
}
