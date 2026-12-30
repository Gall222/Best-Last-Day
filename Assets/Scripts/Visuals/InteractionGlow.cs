using Components;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

namespace Visuals
{
    [System.Serializable]
    internal sealed class InteractionGlow
    {
        [SerializeField, ColorUsage(false)] private Color color = new(0.12f, 0.94f, 1f);
        [SerializeField, Range(0, 1)] private float available = .38f;
        [SerializeField, Range(0, 1)] private float selected = .85f;
        [SerializeField, Min(0)] private float itemScale = 1.25f;
        [SerializeField, Min(0)] private float itemPadding = .18f;
        [SerializeField, Range(0, 1)] private float entranceWidth = 1f;
        [SerializeField, Min(0)] private float entranceDepth = .65f;
        [SerializeField, Min(0)] private float surfaceOffset = .015f;
        [SerializeField, Range(1, 5)] private float softness = 1.6f;
        [SerializeField] private bool pulse;
        [SerializeField, Min(0)] private float pulseFrequency = .8f;
        [SerializeField, Range(0, 1)] private float pulseAmplitude = .15f;

        private static readonly int Tint = Shader.PropertyToID("_GlowTint");
        private static readonly int Shape = Shader.PropertyToID("_GlowShape");
        private Material _material;
        private Mesh _plane;
        private MaterialPropertyBlock _properties;
        private bool _missing;

        internal void Draw(Camera camera, EntityManager em, Entity actor, InteractionTarget focus, float entranceY)
        {
            if (!em.HasBuffer<InteractionPreview>(actor)) return;
            var previews = em.GetBuffer<InteractionPreview>(actor, true);
            if (previews.IsEmpty || _missing) return;
            if (!_material)
            {
                var shader = Resources.Load<Shader>("Materials/Shaders/InteractionGlow");
                if (!shader)
                {
                    _missing = true;
                    Debug.LogError("Missing InteractionGlow shader.");
                    return;
                }
                _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                _properties = new MaterialPropertyBlock();
                _plane = new Mesh { name = "Interaction glow", hideFlags = HideFlags.HideAndDontSave };
                _plane.vertices = new[] { new Vector3(-.5f, 0, -.5f), new Vector3(-.5f, 0, .5f),
                    new Vector3(.5f, 0, .5f), new Vector3(.5f, 0, -.5f) };
                _plane.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                _plane.UploadMeshData(true);
            }

            foreach (var preview in previews)
            {
                var e = preview.Object;
                if (!em.Exists(e)) continue;
                if (em.HasComponent<BuildingEntrance>(e))
                {
                    var door = em.GetComponentData<BuildingEntrance>(e);
                    if (door.Available == 0 || !em.HasComponent<Building>(door.Building)) continue;
                    float depth = math.min(entranceDepth, door.Depth);
                    var center = door.Threshold - door.Inward * (depth * .5f);
                    center.y = math.max(center.y, entranceY);
                    Submit(camera, center, door.Rotation, door.Width * entranceWidth, depth,
                        focus.Kind == InteractionKind.Entrance && focus.Object == e);
                }
                else if (em.HasComponent<ItemVisualBounds>(e) && em.HasComponent<LocalToWorld>(e) &&
                         em.HasComponent<ItemLocation>(e) && em.GetComponentData<ItemLocation>(e).InWorld &&
                         !em.HasComponent<InsideBuilding>(e))
                {
                    var bounds = em.GetComponentData<ItemVisualBounds>(e);
                    var pose = em.GetComponentData<LocalToWorld>(e);
                    var center = math.transform(pose.Value, bounds.Center);
                    center.y = pose.Position.y;
                    var size = bounds.Size.xz * new float2(math.length(pose.Right), math.length(pose.Forward));
                    size = size * itemScale + 2f * itemPadding;
                    Submit(camera, center, pose.Rotation, size.x, size.y, false);
                }
            }
        }

        private void Submit(Camera camera, Vector3 center, Quaternion rotation, float width, float depth, bool active)
        {
            float intensity = active ? selected : available;
            if (width <= 0 || depth <= 0 || intensity <= 0) return;
            center.y += surfaceOffset;
            _properties.SetColor(Tint, new Color(color.r, color.g, color.b, intensity));
            _properties.SetVector(Shape, new Vector4(softness, pulseFrequency, pulse ? pulseAmplitude : 0, 0));
            var parameters = new RenderParams(_material)
            {
                camera = camera, matProps = _properties, shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false, lightProbeUsage = LightProbeUsage.Off,
                worldBounds = new Bounds(center, Vector3.one * Mathf.Sqrt(width * width + depth * depth))
            };
            Graphics.RenderMesh(parameters, _plane, 0, Matrix4x4.TRS(center, rotation, new Vector3(width, 1, depth)));
        }

        internal void Dispose()
        {
            if (_material) Object.Destroy(_material);
            if (_plane) Object.Destroy(_plane);
            _material = null;
            _plane = null;
            _properties = null;
        }
    }
}
