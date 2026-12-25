using System.Collections.Generic;
using Components;
using Systems.Navigation;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Systems
{
    // Driven explicitly at the two boundaries of a visual frame. No dependency on Animator.
    [DisableAutoCreation]
    internal partial class MeleeHitDetectionSystem : SystemBase
    {
        private struct Body
        {
            public Entity Entity;
            public float3 PreviousBottom;
            public Team Team;
            public MeleeBody Capsule;
            public int Next;
        }

        private readonly Dictionary<int2, int> heads = new();
        private readonly List<Body> bodies = new();
        private Dictionary<Entity, (float3 Root, float3 SightPoint)> previous = new(), current = new();
        private int frame = -1;
        private float maxReach;
        private EntityQuery physicsQuery;
        private int physicsFrame = -1;

        protected override void OnCreate()
        {
            physicsQuery = GetEntityQuery(ComponentType.ReadOnly<PhysicsWorldSingleton>());
        }

        // Called only during window-driven swings, immediately after copying ECS roots to visuals.
        protected override void OnUpdate()
        {
            int now = UnityEngine.Time.frameCount;
            if (now == frame) return;
            (previous, current) = (current, previous);
            if (frame != now - 1) previous.Clear();
            current.Clear();
            heads.Clear();
            bodies.Clear();
            maxReach = 0f;
            frame = now;
            foreach (var (transform, team, state, posture, dimensions, entity) in
                SystemAPI.Query<RefRO<LocalTransform>, RefRO<CharacterTeam>, RefRO<CitizenStateComponent>,
                    RefRO<KnockdownTarget>, RefRO<CharacterBody>>().WithNone<InsideBuilding>().WithEntityAccess())
            {
                if (team.ValueRO.Value == Team.None || state.ValueRO.Value == CitizenState.Dead) continue;
                float3 feet = transform.ValueRO.Position;
                var capsule = new MeleeBody(dimensions.ValueRO, posture.ValueRO, transform.ValueRO);
                current[entity] = (feet, transform.ValueRO.TransformPoint(dimensions.ValueRO.SightTarget));
                // Translate the current shape with its root. Never sweep an endpoint from a
                // different pose (standing/lying), scale or orientation through empty space.
                float3 travel = previous.TryGetValue(entity, out var last) ? feet - last.Root : float3.zero;
                float3 prior = capsule.Bottom - travel;
                float2 halfAxis = (capsule.Top.xz - capsule.Bottom.xz) * 0.5f;
                float2 center = capsule.Bottom.xz + halfAxis;
                float extent = math.cmax(math.abs(halfAxis));
                maxReach = math.max(maxReach, capsule.Radius + extent + math.cmax(math.abs(travel.xz)));
                int2 cell = NeighborSpatialGrid.GetCell(center);
                int next = heads.TryGetValue(cell, out int head) ? head : -1;
                heads[cell] = bodies.Count;
                bodies.Add(new Body { Entity = entity, Team = team.ValueRO.Value,
                    PreviousBottom = prior, Capsule = capsule, Next = next });
            }
        }

        private bool Alive(Entity e, Team team)
        {
            var em = EntityManager;
            if (!em.Exists(e) || em.HasComponent<InsideBuilding>(e) ||
                !em.HasComponent<CharacterTeam>(e) || em.GetComponentData<CharacterTeam>(e).Value != team ||
                !em.HasComponent<CitizenStateComponent>(e) ||
                em.GetComponentData<CitizenStateComponent>(e).Value == CitizenState.Dead) return false;
            return team == Team.Survivors
                ? em.HasComponent<CitizenHealth>(e) && em.GetComponentData<CitizenHealth>(e).Current > 0f
                : em.HasComponent<ZombieTag>(e) && em.HasComponent<InfectedHealth>(e) &&
                  em.GetComponentData<InfectedHealth>(e).Current > 0f;
        }

        private static bool Clear(in CollisionWorld world, float3 start, float3 end, float radius)
        {
            var filter = CollisionFilter.Default;
            const QueryInteraction interaction = QueryInteraction.IgnoreTriggers;
            if (world.CheckSphere(start, radius, filter, interaction)) return false;
            float distance = math.distance(start, end);
            return distance < math.EPSILON ||
                !world.SphereCast(start, radius, (end - start) / distance, distance, filter, interaction);
        }

        private static bool Accessible(in CollisionWorld world, in MeleeSweep sweep,
            in MeleeContact hit, float3 actor)
        {
            // A fist may already be beyond a wall on the first event. Also test the path from
            // the body to the contact and through the target's near surface to its axis.
            const float probe = 0.005f;
            actor.y = hit.Point.y;
            return Clear(world, sweep.Start, hit.Center, sweep.Radius) &&
                   Clear(world, actor, hit.Point, probe) && Clear(world, hit.Point, hit.Axis, probe);
        }

        internal bool FindFirst(Entity actor, Team side, in MeleeSweep sweep,
            bool trace, out Entity victim, out MeleeContact best)
        {
            victim = Entity.Null;
            best = default;
            best.Time = float.PositiveInfinity;
            if (!current.TryGetValue(actor, out var now) || !Alive(actor, side)) return false;
            var root = now.Root;
            var lastRoot = previous.TryGetValue(actor, out var prior) ? prior.Root : root;
            if (physicsFrame != frame)
            {
                physicsQuery.CompleteDependency();
                physicsFrame = frame;
            }
            if (!physicsQuery.TryGetSingleton<PhysicsWorldSingleton>(out var physics)) return false;

            float margin = sweep.Radius + maxReach;
            int2 min = NeighborSpatialGrid.GetCell(math.min(sweep.Start.xz, sweep.End.xz) - margin);
            int2 max = NeighborSpatialGrid.GetCell(math.max(sweep.Start.xz, sweep.End.xz) + margin);
            for (int x = min.x; x <= max.x; x++)
            for (int z = min.y; z <= max.y; z++)
            {
                if (!heads.TryGetValue(new int2(x, z), out int index)) continue;
                while (index >= 0)
                {
                    var body = bodies[index];
                    index = body.Next;
                    if (body.Entity == actor || body.Team == side) continue;
                    if (!MeleeContactMath.First(sweep, body.PreviousBottom, body.Capsule, out var hit) ||
                        !Alive(body.Entity, body.Team)) continue;
                    bool free = Accessible(physics.CollisionWorld, sweep, hit, math.lerp(lastRoot, root, hit.Time));
#if UNITY_EDITOR
                    if (trace)
                        UnityEngine.Debug.Log($"[Melee] {actor} seq={sweep.Sequence} window={sweep.Window} group={sweep.Group} контакт {body.Entity} point={hit.Point} blocked={!free}");
#endif
                    if (!free || hit.Time > best.Time ||
                        (hit.Time == best.Time && body.Entity.Index >= victim.Index)) continue;
                    victim = body.Entity;
                    best = hit;
                }
            }
            return victim != Entity.Null;
        }

        internal void Resolve(Entity actor, ulong visualSequence, List<MeleeSweep> sweeps,
            bool trace, out MeleeContact best, out MeleeSweep chosen)
        {
            best = default;
            chosen = default;
            var em = EntityManager;
            if (frame != UnityEngine.Time.frameCount || !em.Exists(actor) ||
                !em.HasComponent<KnockdownTarget>(actor) ||
                em.GetComponentData<KnockdownTarget>(actor).State != BodyState.Standing) return;

            ZombieAttack attack = default;
            CitizenMelee swing = default;
            Team side;
            ulong sequence;
            bool consumed;
            if (em.HasComponent<ZombieAttack>(actor))
            {
                attack = em.GetComponentData<ZombieAttack>(actor);
                if (attack.DoorStrike || attack.State == ZombieAttackState.None || attack.AttackType != 100 ||
                    (attack.Manual && !attack.ManualDirectionLocked)) return;
                side = Team.Infection;
                sequence = attack.WindowSequence;
                consumed = attack.HitApplied != 0 || attack.HitPending != 0;
                trace &= attack.Manual;
            }
            else if (em.HasComponent<CitizenMelee>(actor))
            {
                swing = em.GetComponentData<CitizenMelee>(actor);
                if ((swing.Phase != MeleePhase.Starting && swing.Phase != MeleePhase.Playing) ||
                    (swing.Manual && !swing.ManualDirectionLocked)) return;
                side = Team.Survivors;
                sequence = swing.WindowSequence;
                consumed = swing.HitConsumed != 0 || swing.HitPending != 0;
                trace = false;
            }
            else return;

            if (sequence == 0 || sequence != visualSequence) return;
            bool infected = side == Team.Infection;
            if ((infected ? attack.AttackId : swing.AttackId) == 0)
            {
                if (!current.TryGetValue(actor, out var feet) || !Alive(actor, side)) return;
                float3 forward = math.forward(em.GetComponentData<LocalTransform>(actor).Rotation);
                float3 direction = infected
                    ? (attack.Manual ? attack.ManualDirection : forward)
                    : (swing.Manual ? swing.ManualDirection : forward);
                var stream = SystemAPI.GetSingletonRW<CombatIncidentStream>();
                ulong id = stream.ValueRW.Attempt(SystemAPI.GetSingletonBuffer<CombatIncident>(),
                    actor, side, feet.Root, feet.SightPoint, direction, sequence);
                if (infected)
                {
                    attack.AttackId = id;
                    em.SetComponentData(actor, attack);
                }
                else
                {
                    swing.AttackId = id;
                    em.SetComponentData(actor, swing);
                }
            }
            if (sweeps.Count == 0) return;
            if (consumed)
            {
#if UNITY_EDITOR
                if (trace) UnityEngine.Debug.Log($"[Melee] {actor} seq={sequence} повтор отклонён");
#endif
                return;
            }

            // One recipient across all groups/windows for the current single-hit attacks.
            Entity target = Entity.Null;
            foreach (var sweep in sweeps)
            {
                if (sweep.Sequence != sequence ||
                    !FindFirst(actor, side, sweep, trace,
                        out var victim, out var hit)) continue;
                if (target != Entity.Null && (hit.Time > best.Time ||
                    (hit.Time == best.Time && victim.Index >= target.Index))) continue;
                target = victim;
                best = hit;
                chosen = sweep;
            }
            if (target == Entity.Null) return;
            var now = current[actor];
            bool hasLast = previous.TryGetValue(actor, out var last);
            float3 origin = hasLast ? math.lerp(last.Root, now.Root, best.Time) : now.Root;
            var contact = new Impact
            {
                Origin = origin, Position = best.Point,
                SourceSightPoint = hasLast ? math.lerp(last.SightPoint, now.SightPoint, best.Time) : now.SightPoint,
                Direction = math.normalizesafe(chosen.End - chosen.Start, math.normalizesafe(best.Point - origin))
            };
            if (side == Team.Survivors)
            {
                swing.HitPending = 1;
                swing.HitTarget = target;
                swing.HitContact = contact;
                swing.HitWindowIndex = chosen.Window;
                swing.HitGroup = chosen.Group;
                em.SetComponentData(actor, swing);
                return;
            }
            attack.HitPending = 1;
            attack.HitTarget = target;
            attack.HitContact = contact;
            attack.HitWindowIndex = chosen.Window;
            attack.HitGroup = chosen.Group;
#if UNITY_EDITOR
            attack.TraceHit = trace;
#endif
            em.SetComponentData(actor, attack);
        }
    }
}
