using Unity.Transforms;
using Visuals.Instances;

namespace Visuals.Transform
{
    public sealed class CitizenTransformController
    {
        public void UpdateTransform(
            CitizenVisualInstance visual,
            LocalTransform transform)
        {
            if (visual == null || visual.Transform == null)
                return;

            visual.Transform.position = transform.Position;
            visual.Transform.rotation = transform.Rotation;
            visual.Transform.localScale = UnityEngine.Vector3.one * transform.Scale;
        }
    }
}