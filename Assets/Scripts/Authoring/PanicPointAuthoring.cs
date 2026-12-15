using System.Collections.Generic;
using Components;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Authoring
{
    [DisallowMultipleComponent]
    public sealed class PanicPointAuthoring : MonoBehaviour
    {
        private const float DefaultArrivalRadius = 5f;
        private const float MinimumSize = 0.01f;

        [System.Serializable]
        public sealed class Connection
        {
            public PanicPointAuthoring target;
            [Min(MinimumSize), Tooltip("Полная ширина прохода в метрах.")]
            public float width = 10f;
            [Min(0f), Tooltip("Базовая стоимость равна длине участка × множитель.")]
            public float costMultiplier = 1f;
            public bool enabled = true;
        }

        [Min(MinimumSize), Tooltip("Радиус достижения узла в метрах.")]
        public float arrivalRadius = DefaultArrivalRadius;
        [Tooltip("Исходящие связи. Обратное направление задаётся на соседнем узле.")]
        public Connection[] connections = System.Array.Empty<Connection>();

        private float ValidRadius =>
            math.isfinite(arrivalRadius) && arrivalRadius >= MinimumSize
                ? arrivalRadius : DefaultArrivalRadius;

        private sealed class Baker : Baker<PanicPointAuthoring>
        {
            public override void Bake(PanicPointAuthoring authoring)
            {
                Vector3 position = GetComponent<Transform>().position;
                Entity entity = GetEntity(TransformUsageFlags.None);
                float radius = authoring.ValidRadius;
                if (radius != authoring.arrivalRadius)
                    Debug.LogWarning($"PanicPoint: некорректный радиус заменён на {radius} м.", authoring);

                AddComponent(entity, new PanicPoint { Position = position, ArrivalRadius = radius });
                var buffer = AddBuffer<PanicPointConnection>(entity);
                if (authoring.connections == null || authoring.connections.Length == 0)
                    return;

                var targets = new HashSet<PanicPointAuthoring>();
                for (int i = 0; i < authoring.connections.Length; i++)
                {
                    Connection link = authoring.connections[i];
                    var target = DependsOn(link?.target);
                    string error = null;
                    if (target == null)
                        error = "не задана цель";
                    else if (target == authoring)
                        error = "ссылка на сам узел";
                    else if (!math.isfinite(link.width) || link.width < MinimumSize)
                        error = "недопустимая ширина";
                    else if (!math.isfinite(link.costMultiplier) || link.costMultiplier < 0f)
                        error = "недопустимый множитель стоимости";
                    else
                    {
                        Vector3 end = GetComponent<Transform>(target).position;
                        float length = Vector3.Distance(position, end);
                        float cost = length * link.costMultiplier;
                        if (length <= 0f || !math.isfinite(length) || !math.isfinite(cost))
                            error = "совпадают позиции узлов либо некорректны длина или стоимость";
                        else if (!targets.Add(target))
                            error = "повторная связь с той же целью";
                        else
                        {
                            buffer.Add(new PanicPointConnection
                            {
                                Target = GetEntity(target, TransformUsageFlags.None),
                                Width = link.width,
                                Length = length,
                                BaseCost = cost,
                                Enabled = (byte)(link.enabled ? 1 : 0)
                            });
                        }
                    }

                    if (error != null)
                        Debug.LogWarning($"PanicPoint: пропущена связь [{i}] — {error}.", authoring);
                }
            }
        }

#if UNITY_EDITOR
        private void OnDrawGizmos() => DrawNode(false);
        private void OnDrawGizmosSelected() => DrawNode(true);

        private void DrawNode(bool selected)
        {
            const float markerRadius = 0.15f;
            Vector3 start = transform.position;
            Color previous = Gizmos.color;
            Gizmos.color = Color.cyan;
            if (selected)
                UnityEditor.Handles.DrawWireDisc(start, Vector3.up, ValidRadius);
            else
                Gizmos.DrawSphere(start, markerRadius);

            if (connections != null)
            {
                foreach (var link in connections)
                {
                    if (link?.target == null || link.target == this)
                        continue;

                    Gizmos.color = link.enabled ? Color.cyan : Color.red;
                    Vector3 end = link.target.transform.position;
                    if (selected)
                        DrawPassage(start, end, link.width);
                    else
                        Gizmos.DrawLine(start, end);
                }
            }
            Gizmos.color = previous;
        }

        private static void DrawPassage(Vector3 start, Vector3 end, float width)
        {
            Vector3 delta = end - start;
            Vector3 forward = delta.normalized;
            Vector3 side = Vector3.Cross(Vector3.up, forward).normalized;
            if (side == Vector3.zero)
                side = Vector3.right;

            Vector3 tip = start + delta * 0.65f;
            float size = Mathf.Min(0.6f, delta.magnitude * 0.2f);
            Vector3 tail = tip - forward * size;
            Gizmos.DrawLine(tip, tail + side * size * 0.5f);
            Gizmos.DrawLine(tip, tail - side * size * 0.5f);

            if (!math.isfinite(width) || width < MinimumSize)
                return;

            Vector3 offset = side * (width * 0.5f);
            Gizmos.DrawLine(start + offset, end + offset);
            Gizmos.DrawLine(start - offset, end - offset);
            Gizmos.DrawLine(end - offset, end + offset);
        }
#endif
    }
}
