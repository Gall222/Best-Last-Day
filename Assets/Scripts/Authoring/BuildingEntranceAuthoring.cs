using Components;
using Systems.Movement;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Authoring
{
    [DisallowMultipleComponent]
    public sealed class BuildingEntranceAuthoring : MonoBehaviour
    {
        [SerializeField, HideInInspector] private string entranceId;
        public string EntranceId => entranceId;

        [Tooltip("Place the origin at ground level on the threshold. Local +Z points outside.")]
        [Min(0.01f)] public float width = 2f;
        [Min(0.01f)] public float depth = 2f;
        [Tooltip("Fraction of world depth from the threshold to the approach point.")]
        [Range(0.1f, 0.9f)] public float approachFraction = 0.5f;
        public bool available = true;

        [Header("Door")]
        public DoorState initialState = DoorState.Closed;
        [Min(1f)] public float doorHealth = 100f;

        internal bool TryGeometry(Transform marker, out BuildingEntrance data)
        {
            data = default;
            Vector3 forward = marker.TransformVector(Vector3.forward);
            Vector3 across = marker.TransformVector(Vector3.right);
            float w = width * across.magnitude;
            float d = depth * forward.magnitude;
            float approach = d * approachFraction;
            var body = MovementCapsule.Default;
            if (!math.all(math.isfinite((float3)marker.position)) ||
                !math.all(math.isfinite(new float3(w, d, approach))) ||
                w < body.Diameter || approach < body.Radius + body.ContactSkin ||
                approachFraction < 0.1f || approachFraction > 0.9f ||
                math.abs(forward.normalized.y) > 0.001f || math.abs(across.normalized.y) > 0.001f)
                return false;

            // A rotated child of a non-uniformly scaled object can shear its local axes.
            // Keep the area rectangular, with +Z as the authoritative outward normal.
            forward.y = 0f;
            forward.Normalize();
            if (forward == Vector3.zero)
                return false;

            data = new BuildingEntrance
            {
                Position = marker.position + forward * (d * 0.5f),
                Rotation = Quaternion.LookRotation(forward, Vector3.up),
                Width = w,
                Depth = d,
                ApproachPoint = marker.position + forward * approach,
                Available = (byte)(available ? 1 : 0)
            };
            return true;
        }

        private sealed class EntranceBaker : Baker<BuildingEntranceAuthoring>
        {
            public override void Bake(BuildingEntranceAuthoring authoring)
            {
                var parent = GetParent();
                var owner = parent == null ? null : GetComponentInParent<BuildingAuthoring>(parent);
                if (owner == null || owner.ValidationError() != null || GetComponent<BuildingAuthoring>() != null)
                {
                    Debug.LogError("Place the entrance on a separate child of a valid building.", authoring);
                    return;
                }

                if (!BuildingAuthoring.ValidId(authoring.EntranceId) ||
                    !authoring.TryGeometry(GetComponent<Transform>(), out var entrance))
                {
                    Debug.LogError("Invalid entrance ID, transform, dimensions or approach clearance.", authoring);
                    return;
                }

                entrance.Building = GetEntity(owner, TransformUsageFlags.None);
                entrance.EntranceId = new Unity.Entities.Hash128(authoring.EntranceId);
                var entity = GetEntity(TransformUsageFlags.None);
                AddComponent(entity, entrance);
                AddComponent(entity, new Door
                {
                    State = authoring.initialState,
                    Health = authoring.initialState == DoorState.Destroyed ? 0f :
                        math.isfinite(authoring.doorHealth) ? math.max(1f, authoring.doorHealth) : 100f
                });
            }
        }

#if UNITY_EDITOR
        private void Reset()
        {
            if (!BuildingAuthoring.ValidId(entranceId))
                entranceId = System.Guid.NewGuid().ToString("N");
        }

        private void OnDrawGizmos()
        {
            if (!TryGeometry(transform, out var area))
                return;

            var matrix = Gizmos.matrix;
            var color = Gizmos.color;
            Gizmos.color = available ? Color.green : Color.red;
            Gizmos.matrix = Matrix4x4.TRS(area.Position, area.Rotation, Vector3.one);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(area.Width, 0f, area.Depth));
            Vector3 tip = Vector3.forward * (area.Depth * 0.5f);
            Gizmos.DrawLine(-tip, tip);
            Gizmos.DrawLine(tip, tip + new Vector3(-0.2f, 0f, -0.3f));
            Gizmos.DrawLine(tip, tip + new Vector3(0.2f, 0f, -0.3f));
            Gizmos.matrix = Matrix4x4.identity;
            Gizmos.DrawSphere(area.ApproachPoint, 0.1f);
            Gizmos.matrix = matrix;
            Gizmos.color = color;
        }
#endif
    }
}
