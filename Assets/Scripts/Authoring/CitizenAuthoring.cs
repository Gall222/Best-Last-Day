using Settings;
using Components;
using Unity.Entities;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace Authoring
{
    public class CitizenAuthoring : MonoBehaviour
    {
        [Tooltip("Leave empty to use HumanBody.")]
        public CharacterBodyProfile bodyProfile;

        [Header("Personality")]
        public CitizenSpawnSettings personalitySettings;
        
        [Header("Movement")]
        public float speed = 1.5f;
        public float rotationSpeed = 5f;

        [Header("Health")]
        public float maxHealth = 100f;

        [Header("Navigation")]
        public WalkPointAuthoring startPoint;

        class Baker : Baker<CitizenAuthoring>
        {
            public override void Bake(CitizenAuthoring authoring)
            {
                if (authoring.personalitySettings == null)
                {
                    Debug.LogError(
                        "CitizenSpawnSettings not assigned!",
                        authoring
                    );
                    return;
                }

                DependsOn(authoring.personalitySettings);
                var profile = CharacterBodyProfile.Resolve(authoring.bodyProfile);
                DependsOn(profile);
                
                Entity entity = GetEntity(
                    TransformUsageFlags.Dynamic
                );
                
                bool isZombie = authoring.GetComponent<ZombieAuthoring>() != null;
                if (isZombie)
                    AddComponent<InitialZombieTag>(entity);
                else
                {
                    var catalog = DependsOn(ItemCatalog.ForBaking());
                    var definitions = catalog.BuildDefinitions();
                    AddComponent<CharacterEquipment>(entity);
                    var stocks = AddBuffer<ResourceStack>(entity);
                    foreach (var type in definitions)
                        ResourceStack.InitializeType(stocks, type);
                }
                
                AddComponent<Citizen>(entity);
                AddComponent(entity, profile.Body);
                AddComponent(entity, new CharacterTeam { Value = Team.Survivors });
                AddComponent<CharacterControl>(entity);
                AddComponent<CitizenLifeMode>(entity);
                AddComponent<CitizenIntent>(entity);
                AddComponent<CitizenMelee>(entity);
                AddComponent<LocalObstacleAvoidance>(entity);
                AddComponent<MovementProgress>(entity);

                AddComponent(entity, new CitizenStateComponent
                {
                    Value = authoring.startPoint != null
                        ? CitizenState.Walking
                        : CitizenState.Idle
                });

                AddComponent(entity, new CitizenEmotionTimer());
                AddComponent(entity, new CitizenMovement
                {
                    Speed = authoring.speed,
                    RotationSpeed = authoring.rotationSpeed,
                    RunSpeed = authoring.speed * 2f
                });

                var random = Random.CreateFromIndex(
                    (uint)(entity.Index + 1)
                );

                var settings = authoring.personalitySettings;

                var personality = new AgentPersonality
                {
                    Aggression = random.NextFloat(
                        settings.aggression.Min, settings.aggression.Max),
                    Courage = random.NextFloat(
                        settings.courage.Min, settings.courage.Max),
                    Fear = random.NextFloat(
                        settings.fear.Min, settings.fear.Max),
                    Curiosity = random.NextFloat(
                        settings.curiosity.Min, settings.curiosity.Max),
                    PanicResistance = random.NextFloat(
                        settings.panicResistance.Min, settings.panicResistance.Max),
                    Clumsiness = random.NextFloat(
                        settings.clumsiness.Min, settings.clumsiness.Max)
                };

                AddComponent(entity, personality);

                // Объект может сбивать других жителей.
                AddComponent(entity, new KnockdownSource
                {
                    CollisionModifier = 1f,
                    AttackModifier = 1f,
                    Enabled = 1
                });

                // Житель сам может быть сбит с ног.
                // Чем выше Clumsiness, тем легче его сбить.
                AddComponent(entity, new KnockdownTarget
                {
                    Susceptibility = 1f + personality.Clumsiness,
                    State = BodyState.Standing,
                    LyingPose = LyingPose.Back,
                    Timer = 0f,
                    CollisionCooldown = 0f
                });

                AddComponent(entity, new AgentPerception
                {
                    Threat = Entity.Null,
                    ThreatDistance = float.MaxValue,
                    HasThreat = 0
                });

                AddComponent(entity, new CitizenHealth
                {
                    Current = authoring.maxHealth,
                    Max = authoring.maxHealth
                });

                AddComponent(entity, new AgentDecision
                {
                    Action = AgentAction.None,
                    Target = Entity.Null,
                    Cooldown = 0f
                });

                // Маршрут добавляем только при наличии стартовой точки.
                if (authoring.startPoint != null)
                {
                    Entity startPoint = GetEntity(
                        authoring.startPoint,
                        TransformUsageFlags.None
                    );

                    var navigationRandom = Random.CreateFromIndex((uint)(entity.Index + 1));
                    AddComponent(entity, CitizenPanicNavigation.Create(ref navigationRandom));
                    AddComponent(entity, new CitizenNavigation
                    {
                        CurrentPoint = startPoint,
                        TargetPosition =
                            authoring.startPoint.transform.position,

                        Random = navigationRandom,
                        RouteEnded = 0,
                        PanicTargetSet = 0
                    });
                }
            }
        }
    }
}
