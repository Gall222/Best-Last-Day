using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public enum CitizenIntentType : byte { None, SeekShelter }

    public struct CitizenIntent : IComponentData
    {
        public CitizenIntentType Type;
        public Entity TargetEntrance;
        public Entity ExcludedEntrance;
        public float ExclusionRemaining;
        public float RetryRemaining;
        public byte Suspended;
    }

    public struct CitizenShelterConfig : IComponentData
    {
        public const float DefaultRetry = 2f;
        public const float DefaultExclusion = 8f;
        public const float DefaultCrowdCost = 12f;
        public const float DefaultDangerRadius = 6f;
        public const float DefaultDangerMemory = 15f;
        public const float HeightTolerance = 1f;

        public float RetryInterval;
        public float ExclusionDuration;
        public float CrowdCost;
        public float DangerRadius;
        public float DangerMemory;

        public static CitizenShelterConfig Create(float retry = DefaultRetry, float exclusion = DefaultExclusion,
            float crowd = DefaultCrowdCost, float radius = DefaultDangerRadius, float memory = DefaultDangerMemory)
            => new CitizenShelterConfig
            {
                RetryInterval = math.max(0.1f, retry),
                ExclusionDuration = math.max(0.1f, exclusion),
                CrowdCost = math.max(0f, crowd),
                DangerRadius = math.max(0f, radius),
                DangerMemory = math.max(0f, memory)
            };
    }
}
