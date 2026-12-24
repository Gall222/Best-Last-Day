using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public enum LifeMode : byte
    {
        Normal = 0,
        Survival = 1
    }

    public struct CitizenLifeMode : IComponentData
    {
        public LifeMode Value;
    }

    public enum CitizenState
    {
        Walking,
        Idle,
        Observing,
        Talking,
        Injured,
        Panic,
        SeekingPolice,
        Dead,
        Zombie,
        Terrified = 9,
        Fighting = 10
    }
    
    public enum AgentAction
    {
        None,
        Panic,
        Attack,
        Observe,
        Terrified = 4
    }
    
    [System.Flags]
    public enum ReactionFlags : byte
    {
        None = 0,
        Victim = 1,
        Witness = 2,
        TerrifiedExpired = 4,
        EscapeUnavailable = 8,
        RedirectPanic = 16,
        Damaged = 32
    }

    public struct AgentDecision : IComponentData
    {
        public AgentAction Action;
        public ReactionFlags Reactions;
        public Entity Target;

        // Время до следующего пересмотра решения
        public float Cooldown;

        // Оценки вариантов — пригодятся для отладки
        public float PanicScore;
        public float AttackScore;
        public float ObserveScore;
    }

    public struct Citizen : IComponentData
    {
    }

    public struct CitizenStateComponent : IComponentData
    {
        public CitizenState Value;
    }

    public struct CitizenMovement : IComponentData
    {
        public float Speed;
        public float RunSpeed;
        public float RotationSpeed;
    }

    public struct CitizenTarget : IComponentData
    {
        public float3 Position;
    }

    public struct CitizenHealth : IComponentData
    {
        public float Current;
        public float Max;
    }
    
    public struct CitizenNavigation : IComponentData
    {
        public Entity CurrentPoint;
        public float3 TargetPosition;
        public float LateralOffset;
        public Random Random;
        public byte RouteEnded;
        public byte PanicTargetSet;
        // CitizenNavigationSystem owns the association with the observed route and the visual latch.
        public byte ProgressRevision;
        public byte ShowTerrified;
        public WalkingRecovery Recovery;
    }

    public enum WalkRouteWait : byte
    {
        None,
        Restore,
        Alternative,
        PendingExclusion,
        Neighbours
    }

    public struct WalkingRecovery
    {
        public Entity FailedPointA;
        public Entity FailedPointB;
        public float RemainingA;
        public float RemainingB;
        public float RetryRemaining;
        public WalkRouteWait WaitingForRoute;
        public byte ShowIdle;

        public readonly bool Excludes(Entity point) =>
            point != Entity.Null && (point == FailedPointA || point == FailedPointB);
    }
    
    public struct CitizenIdentity : IComponentData
    {
        public int Id;
    }

    public struct CitizenName : IComponentData
    {
        public FixedString64Bytes Value;
    }
    
    public struct AgentPersonality : IComponentData
    {
        // Склонность к агрессии.
        public float Aggression;

        // Смелость: сопротивление бегству.
        public float Courage;

        // Склонность к страху.
        public float Fear;

        // Любопытство.
        public float Curiosity;

        // Устойчивость к панике.
        public float PanicResistance;

        // Неуклюжесть: вероятность споткнуться.
        public float Clumsiness;
    }

    public struct AgentPerception : IComponentData
    {
        public Entity Threat;
        public float ThreatDistance;
        public byte HasThreat;

        // Сколько зомби находится поблизости.
        public int NearbyZombieCount;

        // Видит ли житель нападение.
        public byte WitnessedAttack;

        // Видел ли житель смерть человека.
        public byte WitnessedDeath;

        // Есть ли возможность отступить.
        public byte HasEscapeRoute;
        
        // Зомби, который сейчас совершает нападение.
        public Entity AttackingZombie;

        // Является ли этот житель непосредственной жертвой.
        public byte IsAttackVictim; // Existing attempt signal, not confirmation of damage.
        public DamageAwareness Damage;
        public byte SightInitialized;
        public float2 LastSeenThreatPosition;
        public float ThreatSightAge;
        public byte HasThreatSighting;
    }
    
    public struct AgentEquipment : IComponentData
    {
        public byte IsArmed;
        public float AttackDamage;
        public float AttackRange;
    }
    
    public struct CitizenDeathProgress : IComponentData
    {
        public float ElapsedTime;
        public float Duration;
        public float Amount;

        public float ReviveElapsedTime;
    }
}
