using Components;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Serialization;

namespace Authoring
{
    public class KnockdownConfigAuthoring : MonoBehaviour
    {
        [Header("Collision Chances")]

        [Range(0f, 1f)]
        public float citizenCollisionChance = 0.05f;

        [Range(0f, 1f)]
        public float panicCollisionChance = 0.2f;

        [Range(0f, 1f)]
        public float zombieCollisionChance = 0.3f;

        [Range(0f, 1f)]
        [FormerlySerializedAs("zombieAttackChance")]
        [Tooltip("Базовая вероятность сбить цель с ног после успешного удара зомби. Не влияет на вероятность попадания.")]
        public float zombieAttackKnockdownChance = 0.6f;

        [Header("Susceptibility")]

        [Min(0f)]
        public float citizenSusceptibility = 1f;

        [Min(0f)]
        public float zombieSusceptibility = 1f;

        [Header("Collision Radius")]

        [Min(0.01f)]
        public float citizenRadius = 0.45f;

        [Min(0.01f)]
        public float zombieRadius = 0.5f;
        
        [Header("Mechanical impacts")]
        [Min(0.01f), Tooltip("Minimum inward source speed and relative closing speed in m/s.")]
        public float minImpactSpeed = 2.2f;

        [Min(0f), Tooltip("Seconds of protection from collisions only after standing up.")]
        public float getUpCollisionProtection = 1f;

        [Header("Get Up")]

        [Min(0f)]
        public float getUpDelay = 3f;

        public class Baker : Baker<KnockdownConfigAuthoring>
        {
            public override void Bake(KnockdownConfigAuthoring authoring)
            {
                Entity entity = GetEntity(TransformUsageFlags.None);

                AddComponent(entity, new KnockdownConfig
                {
                    CitizenCollisionChance = authoring.citizenCollisionChance,
                    PanicCollisionChance = authoring.panicCollisionChance,
                    ZombieCollisionChance = authoring.zombieCollisionChance,
                    ZombieAttackKnockdownChance = authoring.zombieAttackKnockdownChance,

                    CitizenSusceptibility = authoring.citizenSusceptibility,
                    ZombieSusceptibility = authoring.zombieSusceptibility,

                    CitizenRadius = authoring.citizenRadius,
                    ZombieRadius = authoring.zombieRadius,
                    
                    GetUpDelay = authoring.getUpDelay,
                    MinImpactSpeed = Mathf.Max(0.01f, authoring.minImpactSpeed),
                    GetUpCollisionProtection = Mathf.Max(0f, authoring.getUpCollisionProtection)
                });
                
                AddBuffer<KnockdownEvent>(entity);
            }
        }
    }
}