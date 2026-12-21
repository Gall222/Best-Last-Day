using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    internal enum MovementContext : byte { None = 0, Walking = 1, Panic = 2, Zombie = 3, Melee = 4, Shelter = 5 }

    public enum ObstacleAvoidancePhase : byte
    {
        None,
        Avoiding,
        Returning,
        NoLocalDirection,
        Escaping
    }

    public struct LocalObstacleAvoidance : IComponentData
    {
        public float2 Direction;
        public float CheckRemaining;
        public float SideHoldRemaining;
        public sbyte Side;
        public byte ClearChecks;
        public ObstacleAvoidancePhase Phase;
        public byte EscapeAttempts;
        public float2 EscapeOrigin;
        public float2 LastEscape;
        public float EscapeRemaining;
        public float EscapeCooldown;
        public byte OpenDirections;
        public byte MovementContext;
        public Entity ShelterEntrance;
        public byte ShelterMoving;

        public void ResetDirection()
        {
            Direction = default;
            Side = 0;
            ClearChecks = 0;
            SideHoldRemaining = EscapeRemaining = 0f;
            Phase = ObstacleAvoidancePhase.None;
            CheckRemaining = -1f;
        }
    }

    public struct ObstacleAvoidanceSettings
    {
        public float LookAheadTime;
        public float MinDistance;
        public float AngleStep;
        public float MaxAngle;
        public float CheckInterval;
        public float SideHoldTime;

        private static bool Positive(float value) => value > 0f && math.isfinite(value);

        public bool IsValid => Positive(LookAheadTime) && Positive(MinDistance) &&
            Positive(AngleStep) && Positive(MaxAngle) && AngleStep <= MaxAngle &&
            MaxAngle <= math.PI * 0.5f && Positive(CheckInterval) && Positive(SideHoldTime);
    }
}
