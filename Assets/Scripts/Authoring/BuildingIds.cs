#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Systems.Movement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Authoring
{
    [InitializeOnLoad]
    internal static class BuildingIds
    {
        // Existing owners win over newly duplicated objects, regardless of hierarchy order.
        private static readonly HashSet<Component> Known = new();

        static BuildingIds()
        {
            EditorApplication.delayCall += Refresh;
            EditorApplication.hierarchyChanged += Refresh;
            Undo.undoRedoPerformed += Refresh;
            EditorSceneManager.sceneSaving += OnSaving;
            PrefabStage.prefabSaving += OnPrefabSaving;
        }

        private static void OnSaving(Scene scene, string path) => Refresh();
        private static void OnPrefabSaving(GameObject root) => Refresh();

        internal static void Refresh()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer ||
                AssetDatabase.IsAssetImportWorkerProcess())
                return;

            var buildings = UnityEngine.Object.FindObjectsByType<BuildingAuthoring>(FindObjectsInactive.Include);
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var current = new HashSet<Component>();
            foreach (bool existing in new[] { true, false })
            foreach (var building in buildings)
            {
                if (Known.Contains(building) != existing || EditorSceneManager.IsPreviewScene(building.gameObject.scene))
                    continue;
                var source = PrefabUtility.GetCorrespondingObjectFromSource(building);
                bool inherited = source != null && source.BuildingId == building.BuildingId;
                Ensure(building, "buildingId", inherited ? null : building.BuildingId, ids);
                current.Add(building);
                CheckDoors(building, current);
            }

            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null && stage.prefabContentsRoot != null)
                foreach (var building in stage.prefabContentsRoot.GetComponentsInChildren<BuildingAuthoring>(true))
                    CheckDoors(building, current);

            Known.Clear();
            Known.UnionWith(current);
        }

        private static void CheckDoors(BuildingAuthoring building, HashSet<Component> current)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var doors = building.GetComponentsInChildren<BuildingEntranceAuthoring>(true);
            foreach (bool existing in new[] { true, false })
            foreach (var door in doors)
            {
                if (Known.Contains(door) != existing || door.GetComponentInParent<BuildingAuthoring>(true) != building)
                    continue;
                Ensure(door, "entranceId", door.EntranceId, ids);
                current.Add(door);
            }
        }

        private static void Ensure(Component owner, string field, string value, HashSet<string> used)
        {
            bool valid = BuildingAuthoring.ValidId(value);
            if (valid && used.Add(value))
                return;

            if (valid)
                Debug.LogWarning($"Duplicate {field} {value}. Assigning a new ID to {owner.name}.", owner);
            string id;
            do id = Guid.NewGuid().ToString("N"); while (!used.Add(id));
            using var serialized = new SerializedObject(owner);
            serialized.FindProperty(field).stringValue = id;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.RecordPrefabInstancePropertyModifications(owner);
            EditorUtility.SetDirty(owner);
            EditorSceneManager.MarkSceneDirty(owner.gameObject.scene);
        }
    }

    [CustomEditor(typeof(BuildingAuthoring))]
    internal sealed class BuildingInspector : Editor
    {
        public override void OnInspectorGUI()
        {
            var building = (BuildingAuthoring)target;
            EditorGUILayout.LabelField("Building ID", string.IsNullOrEmpty(building.BuildingId)
                ? "Assigned on scene instance" : building.BuildingId);
            DrawDefaultInspector();
            string error = building.ValidationError();
            if (error != null && !string.IsNullOrEmpty(building.BuildingId))
                EditorGUILayout.HelpBox(error, MessageType.Error);
        }
    }

    [CustomEditor(typeof(BuildingEntranceAuthoring))]
    internal sealed class EntranceInspector : Editor
    {
        public override void OnInspectorGUI()
        {
            var door = (BuildingEntranceAuthoring)target;
            var owner = door.GetComponentInParent<BuildingAuthoring>(true);
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.ObjectField("Building", owner, typeof(BuildingAuthoring), true);
                EditorGUILayout.TextField("Entrance ID", door.EntranceId);
            }
            DrawDefaultInspector();
            if (owner == null || owner.gameObject == door.gameObject)
                EditorGUILayout.HelpBox("Use a separate child of a building.", MessageType.Error);
            if (!door.TryGeometry(door.transform, out var area))
            {
                EditorGUILayout.HelpBox("Keep the area horizontal, at least 0.6 m wide and the approach at least 0.32 m outside.", MessageType.Error);
                return;
            }

            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.Vector3Field("World approach", area.ApproachPoint);

            var scene = door.gameObject.scene;
            if (!scene.IsValid() || !scene.isLoaded)
                return;

            var body = MovementCapsule.Default;
            Vector3 point = area.ApproachPoint;
            var physics = scene.GetPhysicsScene();
            if (physics.OverlapCapsule(point + Vector3.up * (body.GroundClearance + body.Radius),
                    point + Vector3.up * (body.Height - body.Radius), body.Radius + body.ContactSkin,
                    new Collider[1], Physics.AllLayers, QueryTriggerInteraction.Ignore) > 0)
                EditorGUILayout.HelpBox("A collider overlaps the approach capsule. Move the marker or adjust the approach.", MessageType.Warning);
        }
    }
}
#endif
