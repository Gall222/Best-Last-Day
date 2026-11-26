using Components;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems.Knockdown
{
    public static class KnockdownDirectionResolver
    {
        public static LyingPose Resolve(
            EntityManager entityManager,
            Entity source,
            Entity target,
            Random random)
        {
            // Проверяем, можно ли определить направление удара.
            if (!entityManager.Exists(source) ||
                !entityManager.HasComponent<LocalTransform>(source) ||
                !entityManager.HasComponent<LocalTransform>(target))
            {
                return GetRandomDirection(random);
            }

            LocalTransform sourceTransform =
                entityManager.GetComponentData<LocalTransform>(source);

            LocalTransform targetTransform =
                entityManager.GetComponentData<LocalTransform>(target);

            // Направление взгляда персонажа.
            float3 forward = math.mul(
                targetTransform.Rotation,
                new float3(0f, 0f, 1f)
            );

            // Направление от персонажа к источнику удара.
            float3 toSource =
                sourceTransform.Position - targetTransform.Position;

            forward.y = 0f;
            toSource.y = 0f;

            if (math.lengthsq(toSource) < 0.0001f)
                return GetRandomDirection(random);

            float dot = math.dot(
                math.normalizesafe(forward),
                math.normalizesafe(toSource)
            );

            // Удар спереди — падение на спину.
            // Удар сзади — падение лицом вниз.
            return dot >= 0f
                ? LyingPose.Back
                : LyingPose.Front;
        }

        private static LyingPose GetRandomDirection(Random random)
        {
            return random.NextBool()
                ? LyingPose.Back
                : LyingPose.Front;
        }
    }
}