using System.Collections.Generic;
using Authoring;
using Components;
using Settings;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(ItemAuthoring))]
public sealed class ItemAuthoringEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        var id = serializedObject.FindProperty("definitionId");
        var ammo = serializedObject.FindProperty("loadedAmmo");
        var catalog = ItemCatalog.ForBaking();
        var definitions = catalog.BuildDefinitions();
        var names = new List<string>();
        var ids = new List<int>();
        for (int i = 0; i < definitions.Length; i++)
        {
            if (definitions[i].Category == ItemCategory.Consumable) continue;
            names.Add(catalog.DisplayNameAt(i));
            ids.Add(definitions[i].Id);
        }

        int selected = EditorGUILayout.IntPopup("Definition", id.intValue, names.ToArray(), ids.ToArray());
        if (selected != id.intValue)
        {
            id.intValue = selected;
            ammo.intValue = 0;
        }
        var type = System.Array.Find(definitions, d => d.Id == selected);
        if (type.Category == ItemCategory.Firearm)
            EditorGUILayout.IntSlider(ammo, 0, type.MagazineCapacity, new GUIContent("Loaded Ammo"));
        EditorGUILayout.HelpBox("Definition must match the Visual model. Use the matching item prefab.", MessageType.Info);
        serializedObject.ApplyModifiedProperties();
    }
}
