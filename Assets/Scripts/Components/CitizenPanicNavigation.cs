using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public enum PanicRoutePhase : byte
    {
        None,
        Entering,
        Following,
        Fallback
    }

    public struct CitizenPanicNavigation : IComponentData
    {
        public Entity FromNode;
        public Entity ToNode;
        public float LateralPreference;
        public float RetryRemaining;
        public PanicRoutePhase Phase;

        public static CitizenPanicNavigation Create(ref Random random) =>
            new CitizenPanicNavigation { LateralPreference = random.NextFloat(-1f, 1f) };

        public void ClearRoute()
        {
            FromNode = ToNode = Entity.Null;
            RetryRemaining = 0f;
            Phase = PanicRoutePhase.None;
        }
    }
}
