using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Generator = LilHouses.Editor.LilHousesPrefabGenerator;

namespace LilHouses.Editor
{
    internal sealed class LilHousesGeneratorWindow : EditorWindow
    {
        [SerializeField] private Category categories = (Category)(-1);
        [SerializeField] private bool samples = true;
        private LilHousesGeneratorSettings settings;
        private Vector2 scroll;
        private string report = "";

        [MenuItem("Tools/LilHouses/Prefab Generator")]
        private static void Open() => GetWindow<LilHousesGeneratorWindow>("LilHouses");

        private void OnEnable() => settings = AssetDatabase.LoadAssetAtPath<LilHousesGeneratorSettings>(LilHousesGeneratorSettings.Location);

        private void OnGUI()
        {
            if (!settings)
            {
                if (GUILayout.Button("Create / Load Settings")) settings = Generator.Initialize();
                return;
            }
            EditorGUI.BeginChangeCheck();
            var data = new SerializedObject(settings);
            foreach (var key in new[] { "source", "baseScale", "vehicleMultiplier", "propMultiplier" })
                EditorGUILayout.PropertyField(data.FindProperty(key));
            data.ApplyModifiedProperties();
            categories = (Category)EditorGUILayout.EnumFlagsField("Categories", categories);
            samples = EditorGUILayout.ToggleLeft("Control samples only (8)", samples);
            if (EditorGUI.EndChangeCheck()) report = "";

            EditorGUILayout.HelpBox($"Base ×{settings.baseScale:G5}     Vehicles ×{settings.Scale(Category.Vehicles):G5}     Props ×{settings.Scale(Category.Props):G5}\n{LilHousesGeneratorSettings.Output}", MessageType.Info);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || categories == 0))
            {
                if (GUILayout.Button("Analyze")) Execute(false, false);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Generate Missing")) Execute(true, false);
                    if (GUILayout.Button("Update Unmodified")) Execute(true, true);
                }
            }
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField(report, EditorStyles.wordWrappedLabel);
            EditorGUILayout.EndScrollView();
        }

        private void Execute(bool write, bool update)
        {
            try
            {
                string header = "";
                if (write)
                {
                    if (!samples && !EditorUtility.DisplayDialog("LilHouses", "Process all models in the selected categories?", "Proceed", "Cancel")) return;
                    AssetDatabase.SaveAssetIfDirty(settings);
                    header = $"Written: {Generator.Generate(settings, categories, samples, update)}\n";
                }
                var notes = new List<string>();
                var plans = Generator.Analyze(settings, categories, samples, notes);
                report = header + $"Found: {plans.Count}\n" +
                    string.Join("\n", plans.Select(p => $"{p.State}   {p.Item.Category} / {p.Item.Name}   ×{p.Scale:G5}   {p.Reason}").Concat(notes));
                scroll = Vector2.zero;
            }
            catch (Exception error) { report = error.Message; Debug.LogException(error); }
        }
    }
}
