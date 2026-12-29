using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LilHouses.Editor
{
    internal static class LilHousesCatalog
    {
        internal sealed class Item
        {
            public readonly string Name, Path;
            public readonly Category Category;
            public readonly Transform[] Parts;

            public Item(string name, Category category, Transform[] parts)
            {
                Name = name;
                Category = category;
                Parts = parts;
                string sub = category == Category.Buildings ? BuildingFolder(name) + "/" : "";
                Path = $"{LilHousesGeneratorSettings.Output}/{category}/{sub}{name}.prefab";
            }
        }

        private static readonly HashSet<string> Samples = new()
        {
            "Building_House_LowDensity_01", "Building_House_MediumDensity_07",
            "Streets_Simple", "Streets_SmallX", "Asset_Doors.001", "Asset_Windows",
            "CarSport1", "Airconditioner_Gigantic"
        };

        private static string BuildingFolder(string name)
        {
            if (name.StartsWith("Building_Office_")) return "Offices";
            if (name.Contains("_LowDensity_")) return "LowDensity";
            if (name.Contains("_MediumDensity_")) return "MediumDensity";
            if (name.Contains("_HighDensity_")) return "HighDensity";
            if (name.Contains("Commerce") || name.Contains("GasStation")) return "Commercial";
            return "Infrastructure";
        }

        private static Category Classify(string n)
        {
            if (n.StartsWith("Building_")) return Category.Buildings;
            if (n.StartsWith("Asset_Doors") || n.StartsWith("Asset_GarageDoors")) return Category.Doors;
            if (n.StartsWith("Asset_Windows")) return Category.Windows;
            if (n.StartsWith("Asset_")) return Category.Modular;
            if (n.StartsWith("Ground")) return Category.Ground;
            if (n.StartsWith("Streets_")) return Category.Roads;
            if (n.StartsWith("Rail_")) return Category.Rail;
            if (n.StartsWith("Sign")) return Category.Signs;
            if (n.StartsWith("Car") || n.StartsWith("Truck") || n.StartsWith("Metro") ||
                n.StartsWith("Train") || n is "PoliceCar" or "Ambulance" or "Firetruck" or "Helicopter")
                return Category.Vehicles;
            return Category.Props;
        }

        private static string Group(string n)
        {
            if (n == "Crane_Top") return "Crane_Base";
            if (!n.StartsWith("Building_")) return n;
            // Unnumbered floor shares the origin of house 06 in this FBX.
            if (n == "Building_House_MediumDensity_Floor") return "Building_House_MediumDensity_06";
            if (n.EndsWith("_Roof") || n.EndsWith("_Floor") || n.EndsWith("_Blinds"))
                return n.Substring(0, n.LastIndexOf('_'));
            return n;
        }

        internal static IEnumerable<Item> Collect(Transform source, Category categories, bool samples,
            List<string> notes)
        {
            var groups = source.Cast<Transform>().GroupBy(t => Group(t.name)).OrderBy(g => g.Key, StringComparer.Ordinal);
            foreach (var group in groups)
            {
                string name = group.Key;
                var category = Classify(name);
                if ((category & categories) == 0 || (samples && !Samples.Contains(name))) continue;
                if (name.StartsWith("Display_") || name.StartsWith("Plane.") ||
                    (category == Category.Buildings && name.Contains(".")))
                {
                    notes.Add("Skipped / review: " + name);
                    continue;
                }
                var parts = group.OrderByDescending(t => t.name == name).ThenBy(t => t.name, StringComparer.Ordinal).ToArray();
                if (parts[0].name != name || parts.Select(t => t.name).Distinct().Count() != parts.Length)
                    throw new InvalidOperationException("Missing or ambiguous group: " + name);
                yield return new Item(name, category, parts);
            }
        }
    }
}
