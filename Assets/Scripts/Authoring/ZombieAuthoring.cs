
using Components;
using Settings;
using Systems.Zombie;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using Visuals.Managers;

namespace Authoring
{
    public class ZombieAuthoring : MonoBehaviour
    {
        [Tooltip("Body for a newly placed character. Leave empty to use HumanBody.")]
        public CharacterBodyProfile bodyProfile;

        [Header("Visuals")]
        [SerializeField] private CitizenVisualManager visualManager;
        [Min(0)] public int variantId;

        private World _world;
        private Entity _entity;
        private bool _entityCreated;

        private System.Collections.IEnumerator Start()
        {
            if (visualManager == null)
            {
                Debug.LogError("ZombieAuthoring: VisualManager не назначен!", this);
                yield break;
            }

            // The configuration is streamed with the SubScene, possibly after Start.
            while (true)
            {
                _world = World.DefaultGameObjectInjectionWorld;
                if (_world is { IsCreated: true })
                {
                    var manager = _world.EntityManager;
                    using var query = manager.CreateEntityQuery(ComponentType.ReadOnly<ZombieVirusConfig>());
                    int count = query.CalculateEntityCount();
                    if (count > 1)
                    {
                        Debug.LogError($"ZombieAuthoring: найдено несколько ZombieVirusConfig ({count})!", this);
                        yield break;
                    }
                    if (count == 1)
                    {
                        CreateZombie(manager, query.GetSingleton<ZombieVirusConfig>());
                        yield break;
                    }
                }
                yield return null;
            }
        }

        private void CreateZombie(EntityManager entityManager, ZombieVirusConfig config)
        {
            var body = CharacterBodyProfile.Resolve(bodyProfile).Body;
            _entity = entityManager.CreateEntity();
            _entityCreated = true;

            entityManager.AddComponentData(_entity,
                LocalTransform.FromPositionRotationScale(
                    new float3(transform.position.x, transform.position.y, transform.position.z),
                    new quaternion(
                        transform.rotation.x,
                        transform.rotation.y,
                        transform.rotation.z,
                        transform.rotation.w),
                    1f));

            entityManager.AddComponentData(_entity, new CitizenAppearance
            {
                VariantId = variantId
            });

            entityManager.AddComponentData(_entity, new CitizenStateComponent
            {
                Value = CitizenState.Zombie
            });

            entityManager.AddComponentData(_entity, new KnockdownTarget
            {
                Susceptibility = 1f,
                State = BodyState.Standing,
                LyingPose = LyingPose.Back,
                Timer = 0f,
                CollisionCooldown = 0f
            });

            entityManager.AddComponentData(_entity, new KnockdownSource
            {
                CollisionModifier = 1f,
                AttackModifier = 1f,
                Enabled = 1
            });
            
            InfectedComponentFactory.AddComponents(
                entityManager,
                _entity,
                config,
                body);

            entityManager.AddComponentData(_entity, new CitizenDeathProgress
            {
                Amount = 1f
            });

            visualManager.RegisterExistingVisual(_entity, gameObject);
        }

        private void OnDestroy()
        {
            if (_entityCreated &&
                _world != null &&
                _world.IsCreated &&
                _world.EntityManager.Exists(_entity))
            {
                _world.EntityManager.DestroyEntity(_entity);
            }
        }
    }
}
