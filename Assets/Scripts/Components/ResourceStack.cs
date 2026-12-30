using Unity.Entities;

namespace Components
{
    [InternalBufferCapacity(5)] // Inline storage for the initial catalog, not a gameplay limit.
    public struct ResourceStack : IBufferElementData
    {
        [field: UnityEngine.SerializeField] public int DefinitionId { get; private set; }
        [field: UnityEngine.SerializeField] public int Count { get; private set; }
        [field: UnityEngine.SerializeField] public int Capacity { get; private set; }

        private static int Find(DynamicBuffer<ResourceStack> stocks, int id)
        {
            for (int i = 0; i < stocks.Length; i++)
                if (stocks[i].DefinitionId == id) return i;
            return -1;
        }

        internal static void InitializeType(DynamicBuffer<ResourceStack> stocks, ItemDefinition type)
        {
            if (type.Category != ItemCategory.Consumable) return;
            if (type.Id <= 0 || type.DefaultCapacity < 0 || Find(stocks, type.Id) >= 0)
                throw new System.ArgumentException("Invalid or duplicate resource definition.");
            stocks.Add(new ResourceStack { DefinitionId = type.Id, Capacity = type.DefaultCapacity });
        }

        public static int Quantity(DynamicBuffer<ResourceStack> stocks, int id)
        {
            int i = Find(stocks, id);
            return i < 0 ? 0 : stocks[i].Count;
        }

        public static int RemainingCapacity(DynamicBuffer<ResourceStack> stocks, int id)
        {
            int i = Find(stocks, id);
            return i < 0 ? 0 : stocks[i].Capacity - stocks[i].Count;
        }

        // Exact transfers only. A failed request leaves the buffer intact.
        public static bool TryAdd(DynamicBuffer<ResourceStack> stocks, int id, int amount) =>
            amount > 0 && TryChange(stocks, id, amount);

        public static bool TrySpend(DynamicBuffer<ResourceStack> stocks, int id, int amount) =>
            amount > 0 && TryChange(stocks, id, -amount);

        private static bool TryChange(DynamicBuffer<ResourceStack> stocks, int id, int delta)
        {
            int i = Find(stocks, id);
            if (i < 0) return false;
            var entry = stocks[i];
            if (delta < -entry.Count || delta > entry.Capacity - entry.Count) return false;
            entry.Count += delta;
            stocks[i] = entry;
            return true;
        }

        public static bool TrySetCapacity(DynamicBuffer<ResourceStack> stocks, int id, int capacity)
        {
            int i = Find(stocks, id);
            if (i < 0 || capacity < stocks[i].Count) return false;
            var entry = stocks[i];
            entry.Capacity = capacity;
            stocks[i] = entry;
            return true;
        }
    }
}
