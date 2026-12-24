using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public enum ZombieAttackState : byte
    {
        None,
        Starting,
        Attacking
    }
    
    public struct ZombieTag : IComponentData
    {
    }
    
    public struct InfectedMovement : IComponentData
    {
        public float Speed;
        public Entity LastTarget;
        internal ZombieWanderState Wander;
    }

    internal struct ZombieWanderState
    {
        public Random Random;
        public float Preference;
        public Entity From;
        public Entity To;
        public int LinkIndex;
        public float Remaining;
        public bool Paused;

        public void Interrupt()
        {
            From = To = Entity.Null;
            Remaining = 0f;
            Paused = false;
        }
    }

    public struct InfectedTarget : IComponentData
    {
        public Entity Target;
        public byte PursuitSuspended;
        public Entity KnownEntrance;
        public Entity WitnessedEntrance; // One update notification from BuildingAccessSystem.
        public float3 LastKnownPosition;
        public float MemoryRemaining;
        public float SearchRemaining;

        public bool HasMemory => MemoryRemaining > 0f;
    }

    [InternalBufferCapacity(1)]
    internal struct InfectedTargetExclusion : IBufferElementData
    {
        public Entity Victim;
        public double Until;
    }

    public struct ZombieAttack : IComponentData
    {
        public float Damage;
        public float AttackRange;
        public float AttackCooldown;
        public float CooldownRemaining;

        public float3 ManualDirection;
        public bool ManualDirectionLocked;
        public readonly bool Manual => math.lengthsq(ManualDirection) > 0f;

        public void ClearManual()
        {
            WindowSequence = 0;
            ManualDirection = default;
            ManualDirectionLocked = false;
        }

        public ZombieAttackState State;
        public int AttackType;
        
        public byte HitPending;
        public byte HitApplied;
        public Entity HitTarget;
#if UNITY_EDITOR
        public bool TraceHit;
#endif
        public ulong WindowSequence;
        public int HitWindowIndex, HitGroup;
        public Entity KnockdownVictim;
        public Entity DamagedDoor; // Cleared on the next damage pass.
        public float HitDistanceSq;
        public float3 HitOrigin;
        public float2 HitOffset;
    }

    public struct InfectedHealth : IComponentData
    {
        public float Current;
        public float Max;
    }
    
    public struct InitialZombieTag : IComponentData
    {
    }
}
