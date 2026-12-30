using Components;
using Unity.Entities;

namespace Systems
{
    // Only eligible candidates reach this comparison. Bias the previous choice
    // within its priority tier, independently of query iteration order.
    internal struct InteractionResolver
    {
        private readonly InteractionTarget previous;
        private readonly float margin;
        private bool pointed;
        private float best;
        public InteractionTarget Selected { get; private set; }

        public InteractionResolver(InteractionTarget current, float switchMargin)
        {
            this = default;
            previous = current;
            margin = switchMargin;
        }

        public void Consider(Entity candidate, InteractionKind kind, float distance, bool underPointer)
        {
            bool keep = previous.Object == candidate && previous.Kind == kind;
            float score = keep ? distance - margin : distance;
            if (Selected.Object != Entity.Null)
            {
                if (pointed != underPointer)
                {
                    if (pointed) return;
                }
                else if (score > best || (score == best && candidate.Index >= Selected.Object.Index))
                    return;
            }

            Selected = keep ? previous : new InteractionTarget { Object = candidate, Kind = kind };
            pointed = underPointer;
            best = score;
        }
    }
}
