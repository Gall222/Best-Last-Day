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
        public float RotationSpeed;
    }

    public struct ZombieTarget : IComponentData
    {
        public Entity Target;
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