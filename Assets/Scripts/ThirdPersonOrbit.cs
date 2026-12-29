using Components;
using Unity.Transforms;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using UnityEngine;
using Hit = Unity.Physics.ColliderCastHit;

// Pose calculation only. The main camera controller applies the result.
[System.Serializable]
public sealed class ThirdPersonOrbit
{
    [SerializeField, Min(.1f)] private float distance = 4f;
    [SerializeField, Min(.1f)] private float minDistance = 1f;
    [SerializeField, Min(.1f)] private float maxDistance = 8f;
    [SerializeField, Min(0)] private float zoomStep = .5f;
    [SerializeField, Min(0)] private float sensitivity = .15f;
    [SerializeField, Range(-85,85)] private float minPitch = -25f;
    [SerializeField, Range(-85,85)] private float maxPitch = 75f;
    [SerializeField, Range(-85,85)] private float initialPitch = 15f;
    [SerializeField, Min(0)] private float followSmoothing = .06f;
    [SerializeField, Min(0)] private float distanceSmoothing = .18f;
    [SerializeField, Min(.01f)] private float obstacleRadius = .25f;
    [SerializeField, Min(0)] private float transitionDuration = .55f;

    [Header("Third Person Aim")]
    [SerializeField, Min(.1f)] private float aimDistance = 2.5f;
    [SerializeField, Min(0)] private float aimTransitionDuration = .2f;
    [SerializeField, Min(0)] private float aimSensitivityMultiplier = .75f;

    private float yaw, pitch, zoom, reach, elapsed, startPitch, startDistance, aim;
    private Vector3 focus, startFocus;
    private float previousRange;

    internal float TransitionDuration => transitionDuration;

    public void Validate()
    {
        maxDistance = Mathf.Max(minDistance, maxDistance);
        distance = Mathf.Clamp(distance, minDistance, maxDistance);
        maxPitch = Mathf.Max(minPitch, maxPitch);
        initialPitch = Mathf.Clamp(initialPitch, minPitch, maxPitch);
    }

    public void Begin(Vector3 center, float heading, float elevation, float range)
    {
        Validate();
        startFocus = center;
        startPitch = elevation;
        startDistance = reach = previousRange = range;
        yaw = heading;
        pitch = initialPitch;
        zoom = distance;
        elapsed = aim = 0;
    }

    internal void BeginTopDown(Vector3 center, float heading, float elevation, float range, float tilt, float targetRange)
    {
        Begin(center, heading, elevation, range);
        pitch = tilt;
        zoom = targetRange;
    }

    internal void RotateAndZoom(float turn, float delta, float minimum, float maximum)
    {
        yaw = Mathf.Repeat(yaw + turn, 360f);
        zoom = Mathf.Clamp(zoom - delta, minimum, maximum);
    }

    public Vector3 Direction(Vector2 move, Vector2 look, float ticks, bool aiming, out Vector3 forward)
    {
        if (aiming)
        {
            look *= aimSensitivityMultiplier;
            ticks = 0;
        }
        yaw = Mathf.Repeat(yaw + look.x * sensitivity, 360f);
        pitch = Mathf.Clamp(pitch - look.y * sensitivity, minPitch, maxPitch);
        RotateAndZoom(0, ticks * zoomStep, minDistance, maxDistance);
        var heading = Quaternion.Euler(0, yaw, 0);
        forward = heading * Vector3.forward;
        return heading * Vector3.ClampMagnitude(new Vector3(move.x, 0, move.y), 1);
    }

    private static float Blend(float dt, float seconds) => seconds <= 0 ? 1 : 1 - Mathf.Exp(-dt / seconds);

    public Pose Evaluate(in LocalTransform root, in CharacterBody body, float dt, Camera camera, in CollisionWorld physics, Entity subject, bool aiming)
    {
        float previousAim = aim;
        aim = Mathf.MoveTowards(aim, aiming ? 1 : 0, aimTransitionDuration > 0 ? dt / aimTransitionDuration : 1);
        float blend = Mathf.SmoothStep(0, 1, aim);
        Vector3 pivot = root.TransformPoint(math.lerp(body.Focus, body.AimFocus, blend));
        focus = elapsed == 0 ? pivot : Vector3.Lerp(focus, pivot, Blend(dt, followSmoothing));
        elapsed += dt;
        float t = transitionDuration <= 0 ? 1 : Mathf.SmoothStep(0, 1, elapsed / transitionDuration);
        var rotation = Quaternion.Euler(Mathf.Lerp(startPitch, pitch, t), yaw, 0);
        var desired = Vector3.Lerp(startFocus, Vector3.Lerp(focus, pivot, blend), t)
            - rotation * Vector3.forward * Mathf.Lerp(startDistance, Mathf.Lerp(zoom, aimDistance, blend), t)
            + rotation * Vector3.right * (body.ShoulderOffset * math.abs(root.Scale) * blend * t);
        var offset = desired - pivot;
        float range = offset.magnitude;
        // Don't smooth an unobstructed aim transition a second time.
        if (previousAim != aim && reach >= previousRange)
            reach = range;
        previousRange = range;
        var direction = offset.normalized;
        // Cover the near plane corners too, including on wide displays.
        float halfHeight = camera.nearClipPlane * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f);
        float radius = Mathf.Max(obstacleRadius, Mathf.Sqrt(camera.nearClipPlane * camera.nearClipPlane +
            halfHeight * halfHeight * (1 + camera.aspect * camera.aspect)));
        var collector = new CameraHits { Subject = subject, Hits = new ClosestHitCollector<Hit>(1) };
        if (range > 0 && physics.SphereCastCustom(pivot, radius, direction, range, ref collector,
                CollisionFilter.Default, QueryInteraction.IgnoreTriggers))
            range *= collector.Hits.ClosestHit.Fraction;
        reach = range < reach ? range : Mathf.Lerp(reach, range, Blend(dt, distanceSmoothing));
        return new Pose(pivot + direction * reach, rotation);
    }

    private struct CameraHits : ICollector<Hit>
    {
        public Entity Subject;
        public ClosestHitCollector<Hit> Hits;
        public bool EarlyOutOnFirstHit => false;
        public float MaxFraction => Hits.MaxFraction;
        public int NumHits => Hits.NumHits;
        public bool AddHit(Hit hit) => hit.Entity != Subject && Hits.AddHit(hit);
    }
}
