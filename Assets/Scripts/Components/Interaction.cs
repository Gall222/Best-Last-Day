using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    // Local-space bounds of the model in its ground presentation.
    public struct ItemVisualBounds : IComponentData
    {
        public float3 Center;
        public float3 Size;
    }

    // Presentation only. Membership never grants an action.
    public struct InteractionPreview : IBufferElementData
    {
        public Entity Object;
    }

    public enum InteractionKind : byte { None, Entrance }

    // Per-frame input. A zero range disables selection (UI, lost focus or another view).
    public struct InteractionInput
    {
        public float Range;
        public float SwitchMargin;
        public float3 Point;
        public bool HasPoint;
        public bool Pressed;
    }

    public struct InteractionTarget : IComponentData
    {
        public Entity Object;
        public InteractionKind Kind;
        public double CheckedUntil;
    }

    // Consumed synchronously by the domain owner, never queued across frames.
    public readonly struct InteractionRequest
    {
        public readonly Entity Actor;
        public readonly Entity Object;
        public readonly InteractionKind Kind;

        public InteractionRequest(Entity actor, in InteractionTarget target)
        {
            Actor = actor;
            Object = target.Object;
            Kind = target.Kind;
        }
    }
}
