using System;
using System.Text;
using Components;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace Authoring
{
    [DisallowMultipleComponent]
    public sealed class BuildingAuthoring : MonoBehaviour
    {
        [SerializeField, HideInInspector] private string buildingId;
        public string BuildingId => buildingId;
        public string buildingName;
        public BuildingType type;
        [Min(0)] public int capacity = 10;
        public bool canShelter = true;

#if UNITY_EDITOR
        private void Reset()
        {
            if (string.IsNullOrWhiteSpace(buildingName))
                buildingName = gameObject.name;
            UnityEditor.EditorApplication.delayCall += BuildingIds.Refresh;
        }
#endif

        internal static bool ValidId(string id) =>
            Guid.TryParseExact(id, "N", out var guid) && guid != Guid.Empty;

        internal string ValidationError()
        {
            if (!ValidId(buildingId))
                return "Assign a unique Building ID to the scene instance.";
            if (string.IsNullOrWhiteSpace(buildingName) ||
                Encoding.UTF8.GetByteCount(buildingName) > FixedString128Bytes.UTF8MaxLengthInBytes)
                return "Building Name must be non-empty and fit in 125 UTF-8 bytes.";
            if (capacity < 0 || (canShelter && capacity == 0))
                return "Capacity must be positive for a shelter and non-negative otherwise.";
            if (!Enum.IsDefined(typeof(BuildingType), type))
                return "Unknown building type.";
            return null;
        }

        private sealed class BuildingBaker : Baker<BuildingAuthoring>
        {
            public override void Bake(BuildingAuthoring authoring)
            {
                string error = authoring.ValidationError();
                if (error != null)
                {
                    Debug.LogError(error, authoring);
                    return;
                }

                AddComponent(GetEntity(TransformUsageFlags.None), new Building
                {
                    BuildingId = new Unity.Entities.Hash128(authoring.BuildingId),
                    Name = new FixedString128Bytes(authoring.buildingName),
                    Type = authoring.type,
                    Capacity = authoring.capacity,
                    CanShelter = (byte)(authoring.canShelter ? 1 : 0)
                });
            }
        }
    }
}
