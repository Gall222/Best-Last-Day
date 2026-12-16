using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public enum PanicRoutePhase : byte
    {
        None,
        Entering,
        Following,
        Fallback,
        Turning,
        Finishing
    }

    public struct FailedPanicConnection
    {
        public Entity FromNode;
        public Entity ToNode;
        public float RemainingTime;
    }

    public struct CitizenPanicNavigation : IComponentData
    {
        public Entity FromNode;
        public Entity ToNode;
        public Entity NextNode;
        // Signed lateral position of the physically checked exit, including a reduced offset.
        public float ExitOffset;
        public float LateralPreference;
        public float RetryRemaining;
        public PanicRoutePhase Phase;
        public byte Revision;
        public byte ResetAvoidance;
        public byte NoAlternative;
        public FixedList64Bytes<FailedPanicConnection> FailedConnections;

        public void Changed(bool forced)
        {
            Revision = unchecked((byte)(Revision + 1));
            ResetAvoidance = (byte)(forced ? 1 : 0);
            NoAlternative = 0;
        }

        public bool IsExcluded(Entity from, Entity to)
        {
            for (int i = 0; i < FailedConnections.Length; i++)
            {
                var edge = FailedConnections[i];
                if (edge.FromNode == from && edge.ToNode == to)
                    return true;
            }
            return false;
        }

        public void Exclude(Entity from, Entity to, float delay)
        {
            var entry = new FailedPanicConnection { FromNode = from, ToNode = to, RemainingTime = delay };
            int oldest = 0;
            for (int i = 0; i < FailedConnections.Length; i++)
            {
                var edge = FailedConnections[i];
                if (edge.FromNode == from && edge.ToNode == to)
                {
                    FailedConnections[i] = entry;
                    return;
                }
                if (edge.RemainingTime < FailedConnections[oldest].RemainingTime)
                    oldest = i;
            }
            if (FailedConnections.Length < FailedConnections.Capacity)
                FailedConnections.Add(entry);
            else
                FailedConnections[oldest] = entry;
        }

        public void TickFailures(float dt, in ComponentLookup<PanicPoint> points)
        {
            for (int i = FailedConnections.Length - 1; i >= 0; i--)
            {
                var edge = FailedConnections[i];
                edge.RemainingTime -= dt;
                if (edge.RemainingTime <= 0f || !points.HasComponent(edge.FromNode) ||
                    !points.HasComponent(edge.ToNode))
                    FailedConnections.RemoveAtSwapBack(i);
                else
                    FailedConnections[i] = edge;
            }
        }

        public void EndPanic()
        {
            this = new CitizenPanicNavigation { LateralPreference = LateralPreference };
        }

        public static CitizenPanicNavigation Create(ref Random random) =>
            new CitizenPanicNavigation { LateralPreference = random.NextFloat(-1f, 1f) };

        public void ClearExit()
        {
            NextNode = Entity.Null;
            ExitOffset = 0f;
        }

        public void ClearRoute()
        {
            ClearExit();
            FromNode = ToNode = Entity.Null;
            RetryRemaining = 0f;
            Phase = PanicRoutePhase.None;
        }
    }
}
