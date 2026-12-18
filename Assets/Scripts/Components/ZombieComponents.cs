using Unity.Entities;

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