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
    
    public struct ZombieMovement : IComponentData
    {
        public float Speed;
        public Entity LastTarget;
    }

    public struct ZombieTarget : IComponentData
    {
        public Entity Target;
        public byte PursuitSuspended;
        public float3 LastKnownPosition;
        public float MemoryRemaining;
        public float SearchRemaining;

        public bool HasMemory => MemoryRemaining > 0f;
    }

    [InternalBufferCapacity(1)]
    internal struct ZombieTargetExclusion : IBufferElementData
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

        public ZombieAttackState State;
        public int AttackType;
        
        public byte HitPending;
        public byte HitApplied;
        public Entity HitTarget;
        public Entity KnockdownVictim;
        public float HitDistanceSq;
        public float3 HitOrigin;
        public float2 HitOffset;
    }

    public struct ZombieHealth : IComponentData
    {
        public float Current;
        public float Max;
    }
    
    public struct InitialZombieTag : IComponentData
    {
    }
}