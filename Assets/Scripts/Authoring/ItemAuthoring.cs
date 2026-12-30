using System;
using Components;
using Settings;
using Unity.Entities;
using Unity.Entities.Hybrid.Baking;
using UnityEngine;

namespace Authoring
{
    [DisallowMultipleComponent, RequireComponent(typeof(LinkedEntityGroupAuthoring))]
    public sealed class ItemAuthoring : MonoBehaviour
    {
        [SerializeField] private int definitionId;
        [SerializeField, Min(0)] private int loadedAmmo;
        public int DefinitionId => definitionId;

        private sealed class ItemBaker : Baker<ItemAuthoring>
        {
            public override void Bake(ItemAuthoring authoring)
            {
                var catalog = DependsOn(ItemCatalog.ForBaking());
                var definitions = catalog.BuildDefinitions();
                int index = Array.FindIndex(definitions, d => d.Id == authoring.definitionId);
                if (index < 0 || !definitions[index].AllowsLoad(authoring.loadedAmmo))
                {
                    Debug.LogError($"Invalid item ID {authoring.definitionId} or initial load {authoring.loadedAmmo}.", authoring);
                    return;
                }

                var prefab = catalog.WorldPrefabAt(index);
                var filters = GetComponentsInChildren<MeshFilter>();
                if (!prefab || filters.Length == 0 || GetComponentsInChildren<Collider>().Length != 0 ||
                    GetComponentsInChildren<Rigidbody>().Length != 0 || !MatchesModel(filters, prefab))
                {
                    Debug.LogError($"Check model, materials and physics of item {authoring.definitionId}.", authoring);
                    return;
                }

                var entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent(entity, Measure(filters));
                AddComponent(entity, new ItemInstance { DefinitionId = authoring.definitionId });
                AddComponent(entity, default(ItemLocation));
                if (definitions[index].Category == ItemCategory.Firearm)
                    AddComponent(entity, new LoadedAmmo { Count = authoring.loadedAmmo });
            }

            private ItemVisualBounds Measure(MeshFilter[] filters)
            {
                var inverse = GetComponent<Transform>().worldToLocalMatrix;
                var bounds = new Bounds();
                bool first = true;
                foreach (var filter in filters)
                {
                    var mesh = DependsOn(filter.sharedMesh);
                    var matrix = inverse * GetComponent<Transform>(filter.gameObject).localToWorldMatrix;
                    var box = mesh.bounds;
                    for (int corner = 0; corner < 8; corner++)
                    {
                        var point = matrix.MultiplyPoint3x4(new Vector3(
                            (corner & 1) == 0 ? box.min.x : box.max.x,
                            (corner & 2) == 0 ? box.min.y : box.max.y,
                            (corner & 4) == 0 ? box.min.z : box.max.z));
                        if (first) bounds = new Bounds(point, Vector3.zero);
                        else bounds.Encapsulate(point);
                        first = false;
                    }
                }
                return new ItemVisualBounds { Center = bounds.center, Size = bounds.size };
            }

            private bool MatchesModel(MeshFilter[] filters, GameObject prefab)
            {
                var expected = GetComponentsInChildren<MeshFilter>(prefab);
                if (filters.Length != expected.Length) return false;
                for (int i = 0; i < filters.Length; i++)
                {
                    var renderer = GetComponent<MeshRenderer>(filters[i].gameObject);
                    if (!filters[i].sharedMesh || filters[i].sharedMesh != expected[i].sharedMesh ||
                        !renderer || !renderer.enabled || !renderer.sharedMaterial) return false;
                }
                return true;
            }
        }
    }
}
