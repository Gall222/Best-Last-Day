using System;
using System.Collections.Generic;
using Components;
using UnityEngine;

namespace Settings
{
    [CreateAssetMenu(menuName = "Game/Settings/Item Catalog")]
    public sealed class ItemCatalog : ScriptableObject
    {
        [Serializable]
        private struct Entry
        {
            [Min(1)] public int id;
            public string displayName;
            public ItemCategory category;
            public ItemGrip grip;
            [Min(0)] public int capacity;
            public GameObject visual;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();

        // Only Bakers resolve this asset. Player simulation uses baked numeric data.
        internal static ItemCatalog ForBaking()
        {
#if UNITY_EDITOR
            const string path = "Assets/Settings/Items/ItemCatalog.asset";
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<ItemCatalog>(path);
            if (catalog) return catalog;
            throw new InvalidOperationException("Missing item catalog: " + path);
#else
            throw new InvalidOperationException("Item catalog must be baked in the Editor.");
#endif
        }

        internal ItemDefinition[] BuildDefinitions()
        {
            if (entries == null || entries.Length == 0)
                throw new InvalidOperationException("Empty item catalog.");

            var ids = new HashSet<int>();
            var definitions = new ItemDefinition[entries.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                bool valid = entry.category switch
                {
                    ItemCategory.Consumable => entry.grip == ItemGrip.None && entry.capacity >= 0,
                    ItemCategory.Melee or ItemCategory.Firearm or ItemCategory.Shield =>
                        entry.capacity == 0 && entry.grip is ItemGrip.OneHanded or ItemGrip.TwoHanded or ItemGrip.Either,
                    _ => false
                };
                if (!valid || entry.id <= 0 || !ids.Add(entry.id) || string.IsNullOrWhiteSpace(entry.displayName))
                    throw new InvalidOperationException($"Invalid item catalog entry {i}, ID {entry.id}.");

                definitions[i] = new ItemDefinition
                {
                    Id = entry.id, Category = entry.category,
                    Grip = entry.grip, DefaultCapacity = entry.capacity
                };
            }
            return definitions;
        }
    }
}
