using System.Collections.Generic;
using Components;
using Unity.Entities;
using UnityEngine;

namespace Visuals
{
    // Visual lifetime only. No references to gameplay buffers survive event delivery.
    [System.Serializable]
    internal sealed class HealthRings
    {
        [SerializeField] private Color healthy = Color.green;
        [SerializeField] private Color wounded = new(1f, .5f, 0f);
        [SerializeField] private Color critical = Color.red;
        [SerializeField] private Color neutral = Color.gray;
        [SerializeField, Min(0)] private float damageDuration = 3f;
        [SerializeField, Min(0)] private float damageFade = .3f;
        [SerializeField, Min(0)] private float aimDuration = 3f;
        [SerializeField, Min(0)] private float aimFade = .3f;

        private readonly Dictionary<Entity, float> damage = new();
        private readonly Dictionary<Entity, float> afterAim = new();
        private readonly List<Entity> expired = new();
        private World world;
        private Entity subject, target;

        internal readonly Dictionary<Entity, float> Opacity = new();
        internal Entity Target => target;

        internal void Reset(World next = null)
        {
            world = next;
            subject = target = Entity.Null;
            damage.Clear();
            afterAim.Clear();
            expired.Clear();
            Opacity.Clear();
        }

        internal void Damaged(World source, Entity victim)
        {
            if (source != World.DefaultGameObjectInjectionWorld) return;
            if (world != source) Reset(source);
            damage[victim] = Time.unscaledTime + damageDuration;
        }

        internal void SetSubject(World current, Entity next)
        {
            if (world != current) Reset(current);
            if (subject == next) return;
            subject = next;
            target = Entity.Null;
            afterAim.Clear();
        }

        internal void Collect(Entity aimed, List<Entity> selected, float now)
        {
            if (target != aimed)
            {
                if (target != Entity.Null) afterAim[target] = now + aimDuration;
                target = aimed;
                afterAim.Remove(aimed);
            }
            Opacity.Clear();
            var reader = new SelectionInfoReader(world);
            Merge(damage, damageFade, now, reader);
            Merge(afterAim, aimFade, now, reader);
            if (target != Entity.Null) Opacity[target] = 1f;
            if (selected != null)
                foreach (var e in selected) Opacity[e] = 1f;
        }

        private void Merge(Dictionary<Entity, float> timers, float fade, float now, in SelectionInfoReader reader)
        {
            expired.Clear();
            foreach (var pair in timers)
            {
                var e = pair.Key;
                float elapsed = now - pair.Value;
                if (elapsed >= fade || !Alive(reader, e) || reader.Read(e, out InsideBuilding _))
                {
                    expired.Add(e);
                    continue;
                }
                float alpha = elapsed <= 0 ? 1f : 1f - elapsed / fade;
                if (!Opacity.TryGetValue(e, out float current) || alpha > current) Opacity[e] = alpha;
            }
            foreach (var e in expired) timers.Remove(e);
        }

        internal static bool Alive(in SelectionInfoReader reader, Entity e) =>
            reader.Read(e, out CitizenStateComponent state) && state.Value != CitizenState.Dead &&
            reader.Health(e, out float hp, out _) && float.IsFinite(hp) && hp > 0f;

        internal Color Tint(in SelectionInfoReader reader, Entity e, float alpha)
        {
            Color color = neutral;
            if (reader.Read(e, out CitizenStateComponent state) && state.Value != CitizenState.Dead &&
                reader.Health(e, out float hp, out float max) && float.IsFinite(hp) && hp > 0f &&
                float.IsFinite(max) && max > 0f)
            {
                float fraction = hp / max;
                color = fraction > 2f / 3f ? healthy : fraction < 1f / 3f ? critical : wounded;
            }
            color.a *= alpha;
            return color;
        }
    }
}
