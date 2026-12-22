using System.Collections.Generic;
using Components;
using Unity.Entities;
using Unity.Physics;
using UnityEngine;
using Visuals;
using Visuals.Managers;
using Ray = UnityEngine.Ray;
using Hit = Unity.Physics.RaycastHit;

// Used only when a drag ends. The controller owns the resulting selection.
internal struct StrategyBoxPicker
{
    private Camera camera;
    private CollisionWorld collision;
    private Rect rect;
    private Vector2 origin;
    private Entity best;
    private int priority;
    private float distance;

    internal static Rect Bounds(Vector2 a, Vector2 b) => Rect.MinMaxRect(
        Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));

    internal static bool LiveAlly(EntityManager em, Entity e) =>
        em.HasComponent<CharacterTeam>(e) && em.GetComponentData<CharacterTeam>(e).Value == Team.Infection &&
        em.HasComponent<InfectedHealth>(e) && em.GetComponentData<InfectedHealth>(e).Current > 0 &&
        em.HasComponent<CitizenStateComponent>(e) && em.GetComponentData<CitizenStateComponent>(e).Value != CitizenState.Dead &&
        !em.HasComponent<InsideBuilding>(e);

    internal static bool Collect(World world, Camera camera, CitizenVisualManager visuals,
        in PhysicsWorldSingleton physics, CharacterPickVolume volume, Vector2 start, Vector2 end, List<Entity> result)
    {
        var em = world.EntityManager;
        using var players = em.CreateEntityQuery(ComponentType.ReadOnly<LocalPlayer>());
        if (!players.TryGetSingleton(out LocalPlayer player) || player.Team == Team.None) return false;

        var picker = new StrategyBoxPicker
        {
            camera = camera, collision = physics.CollisionWorld, rect = Bounds(start, end),
            origin = start, priority = int.MaxValue, distance = float.PositiveInfinity
        };
        result.Clear();
        if (visuals)
        {
            foreach (var (e, root) in visuals.VisibleCharacters(world))
            {
                if (!em.HasComponent<CitizenAppearance>(e) || !em.HasComponent<CitizenStateComponent>(e) ||
                    !em.HasComponent<KnockdownTarget>(e)) continue;
                var body = em.GetComponentData<KnockdownTarget>(e);
                volume.Segment(root.position, root, body, out var feet, out var axis, out float length);
                Vector3 middle = feet + axis * (length * 0.5f);
                if (!picker.Project(middle, out var pixel)) continue;
                bool infected = LiveAlly(em, e);
                bool survivor = em.HasComponent<CharacterTeam>(e) &&
                    em.GetComponentData<CharacterTeam>(e).Value == Team.Survivors &&
                    em.HasComponent<CitizenHealth>(e) && em.GetComponentData<CitizenHealth>(e).Current > 0 &&
                    em.GetComponentData<CitizenStateComponent>(e).Value != CitizenState.Dead;
                if (!picker.Visible(middle) && !picker.Visible(feet + axis * length) && !picker.Visible(feet))
                    continue;
                if (infected && player.Team == Team.Infection) result.Add(e);
                else picker.Consider(e, survivor ? 0 : infected ? 1 : 2, pixel);
            }
        }

        if (result.Count > 0) return true;
        if (picker.priority > 1)
        {
            using var query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>());
            using var buildings = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (var e in buildings)
            {
                int index = physics.GetRigidBodyIndex(e);
                if (index < 0) continue;
                var body = physics.CollisionWorld.Bodies[index];
                if (!body.Collider.IsCreated) continue;
                Vector3 center = body.CalculateAabb().Center;
                if (picker.Project(center, out var pixel) && picker.Visible(center, e))
                    picker.Consider(e, 2, pixel);
            }
        }
        if (picker.best != Entity.Null) result.Add(picker.best);
        return true;
    }

    private bool Project(Vector3 point, out Vector2 pixel)
    {
        Vector3 screen = camera.WorldToScreenPoint(point);
        pixel = screen;
        return screen.z >= camera.nearClipPlane && screen.z <= camera.farClipPlane &&
            rect.Contains(pixel) && camera.pixelRect.Contains(pixel);
    }

    private void Consider(Entity e, int rank, Vector2 pixel)
    {
        float d = (pixel - origin).sqrMagnitude;
        if (rank > priority || (rank == priority && (d > distance || (d == distance && e.Index >= best.Index)))) return;
        priority = rank;
        distance = d;
        best = e;
    }

    private bool Visible(Vector3 point, Entity building = default)
    {
        var ray = camera.ScreenPointToRay(camera.WorldToScreenPoint(point));
        float range = Vector3.Distance(ray.origin, point);
        return FirstSolid(collision, ray, ref range) == building;
    }

    internal static Entity FirstSolid(in CollisionWorld world, Ray ray, ref float range)
    {
        var input = new RaycastInput { Start = ray.origin, End = ray.GetPoint(range), Filter = CollisionFilter.Default };
        var collector = new SolidHit { Closest = new ClosestHitCollector<Hit>(1f) };
        if (!world.CastRay(input, ref collector)) return Entity.Null;
        var hit = collector.Closest.ClosestHit;
        range *= hit.Fraction;
        return hit.Entity;
    }

    private struct SolidHit : ICollector<Hit>
    {
        public ClosestHitCollector<Hit> Closest;
        public bool EarlyOutOnFirstHit => false;
        public float MaxFraction => Closest.MaxFraction;
        public int NumHits => Closest.NumHits;
        public bool AddHit(Hit hit) =>
            hit.Material.CollisionResponse != CollisionResponsePolicy.RaiseTriggerEvents &&
            hit.Fraction <= MaxFraction && Closest.AddHit(hit);
    }
}
