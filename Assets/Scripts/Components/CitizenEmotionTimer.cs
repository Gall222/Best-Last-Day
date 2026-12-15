using Unity.Entities;

namespace Components
{
    public struct CitizenEmotionTimer : IComponentData
    {
        public float RemainingTime;
    }
}