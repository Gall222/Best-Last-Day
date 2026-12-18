using Components;
using Unity.Entities;
using UnityEngine;

namespace Authoring
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Perception/Sight Transparent")]
    public sealed class SightTransparentAuthoring : MonoBehaviour
    {
        private sealed class SightBaker : Baker<SightTransparentAuthoring>
        {
            public override void Bake(SightTransparentAuthoring authoring)
            {
                AddComponent<SightTransparent>(GetEntity(TransformUsageFlags.None));
            }
        }
    }
}
