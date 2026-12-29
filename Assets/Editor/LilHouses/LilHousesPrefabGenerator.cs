using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using Item = LilHouses.Editor.LilHousesCatalog.Item;

namespace LilHouses.Editor
{
    internal static class LilHousesPrefabGenerator
    {
        internal enum Status { Missing, Current, Changed, Protected }
        internal sealed class Plan
        {
            public Item Item;
            public float Scale;
            public string Inputs;
            public Status State;
            public string Reason;
        }

        internal static LilHousesGeneratorSettings Initialize()
        {
            var settings = AssetDatabase.LoadAssetAtPath<LilHousesGeneratorSettings>(LilHousesGeneratorSettings.Location);
            if (settings) return settings;
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(LilHousesGeneratorSettings.Root + "/source/Lil Houses.fbx");
            if (!source) throw new FileNotFoundException("Lil Houses.fbx");
            EnsureFolder(LilHousesGeneratorSettings.Data);
            settings = ScriptableObject.CreateInstance<LilHousesGeneratorSettings>();
            settings.source = source;
            Create(settings, LilHousesGeneratorSettings.Location);
            return settings;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int split = path.LastIndexOf('/');
            string parent = path.Substring(0, split);
            EnsureFolder(parent);
            if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, path.Substring(split + 1))) ||
                !AssetDatabase.IsValidFolder(path)) throw new IOException(path);
        }

        private static void Create(ScriptableObject data, string path)
        {
            if (File.Exists(path) || File.Exists(path + ".meta")) throw new IOException("Occupied: " + path);
            AssetDatabase.CreateAsset(data, path);
            if (!AssetDatabase.Contains(data)) throw new IOException(path);
        }

        private static string FileHash(string path)
        {
            using var sha = SHA256.Create();
            using var stream = File.OpenRead(path);
            return Convert.ToBase64String(sha.ComputeHash(stream));
        }

        private static void AppendId(StringBuilder s, Object obj)
        {
            if (!obj || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj, out string guid, out long id))
                throw new InvalidOperationException("Missing or non-persistent mesh/material: " + obj);
            s.Append('|').Append(guid).Append(':').Append(id);
        }

        private static string Inputs(Item item, float scale)
        {
            if (!(scale > 0) || !float.IsFinite(scale)) throw new ArgumentException("Invalid scale");
            var s = new StringBuilder("v1|").Append(scale.ToString("R", CultureInfo.InvariantCulture));
            foreach (var part in item.Parts)
            foreach (var t in part.GetComponentsInChildren<Transform>(true))
            {
                s.Append('|').Append(t.name).Append(':').Append(t.childCount)
                    .Append(t.localPosition.ToString("R", CultureInfo.InvariantCulture))
                    .Append(t.localRotation.ToString("R", CultureInfo.InvariantCulture))
                    .Append(t.localScale.ToString("R", CultureInfo.InvariantCulture));
                var filter = t.GetComponent<MeshFilter>();
                var renderer = t.GetComponent<MeshRenderer>();
                if (!filter || !filter.sharedMesh || !renderer || renderer.sharedMaterials.Length != filter.sharedMesh.subMeshCount)
                    throw new InvalidOperationException("Invalid mesh or slots: " + t.name);
                AppendId(s, filter.sharedMesh);
                s.Append(filter.sharedMesh.bounds.ToString("R", CultureInfo.InvariantCulture));
                foreach (var material in renderer.sharedMaterials) AppendId(s, material);
            }
            return s.ToString();
        }

        private static Status Inspect(Plan plan, LilHousesManifest.Entry entry)
        {
            string path = plan.Item.Path;
            if (entry == null)
            {
                if (!File.Exists(path) && !File.Exists(path + ".meta") && !AssetDatabase.LoadMainAssetAtPath(path))
                    return Status.Missing;
                plan.Reason = "unregistered file";
            }
            else if (AssetDatabase.GUIDToAssetPath(entry.guid) != path || !File.Exists(path))
                plan.Reason = "moved, removed or replaced";
            else if (PrefabStageUtility.GetCurrentPrefabStage()?.assetPath == path)
                plan.Reason = "open in Prefab Mode";
            else if (entry.fileHash != FileHash(path))
                plan.Reason = "prefab edited";
            else
            {
                var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (root && !root.GetComponentsInChildren<Component>(true).Any(c =>
                    !c || EditorUtility.IsDirty(c) || EditorUtility.IsDirty(c.gameObject)))
                    return entry.inputs == plan.Inputs ? Status.Current : Status.Changed;
                plan.Reason = "dirty or invalid prefab";
            }
            return Status.Protected;
        }

        internal static List<Plan> Analyze(LilHousesGeneratorSettings settings, Category categories, bool samples, List<string> notes)
        {
            if (!settings || !settings.source || !PrefabUtility.IsPartOfModelPrefab(settings.source))
                throw new ArgumentException("Select the source FBX.");
            var manifest = AssetDatabase.LoadAssetAtPath<LilHousesManifest>(LilHousesManifest.Location);
            var entries = manifest ? manifest.entries : new List<LilHousesManifest.Entry>();
            var lookup = entries.ToDictionary(e => e.path, StringComparer.OrdinalIgnoreCase);
            var result = new List<Plan>();
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in LilHousesCatalog.Collect(settings.source.transform, categories, samples, notes))
            {
                if (!paths.Add(item.Path)) throw new InvalidOperationException("Duplicate: " + item.Path);
                float scale = settings.Scale(item.Category);
                var plan = new Plan { Item = item, Scale = scale, Inputs = Inputs(item, scale) };
                lookup.TryGetValue(item.Path, out var entry);
                plan.State = Inspect(plan, entry);
                result.Add(plan);
            }
            if (!samples)
                foreach (var entry in entries)
                    if ((entry.category & categories) != 0 && !paths.Contains(entry.path))
                        notes.Add("Obsolete, kept: " + entry.path);
            return result;
        }

        internal static int Generate(LilHousesGeneratorSettings settings, Category categories, bool samples, bool update)
        {
            var plans = Analyze(settings, categories, samples, new List<string>());
            var manifest = AssetDatabase.LoadAssetAtPath<LilHousesManifest>(LilHousesManifest.Location);
            int count = 0;
            foreach (var plan in plans.Where(p => p.State == (update ? Status.Changed : Status.Missing)))
            {
                if (!manifest)
                {
                    manifest = ScriptableObject.CreateInstance<LilHousesManifest>();
                    Create(manifest, LilHousesManifest.Location);
                }
                string path = plan.Item.Path;
                var entry = manifest.entries.Find(e => e.path == path);
                EnsureFolder(path.Substring(0, path.LastIndexOf('/')));
                if (Inspect(plan, entry) != plan.State) throw new IOException("State changed: " + path);
                Save(plan);
                string guid = AssetDatabase.AssetPathToGUID(path);
                if (string.IsNullOrEmpty(guid) || (entry != null && entry.guid != guid)) throw new IOException(path);
                if (entry == null)
                {
                    entry = new LilHousesManifest.Entry { path = path, guid = guid, category = plan.Item.Category };
                    manifest.entries.Add(entry);
                }
                entry.inputs = plan.Inputs;
                entry.fileHash = FileHash(path);
                EditorUtility.SetDirty(manifest);
                AssetDatabase.SaveAssetIfDirty(manifest);
                count++;
            }
            return count;
        }

        private static void Save(Plan plan)
        {
            var item = plan.Item;
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject(item.Name + " Root");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
                var visual = new GameObject("Visual").transform;
                visual.SetParent(root.transform, false);
                Vector3 origin = item.Parts[0].localPosition;
                foreach (var part in item.Parts) Copy(part, visual, part.localPosition - origin);

                // Rebase the complete assembly once. Roads and kit pieces retain their mounting origin.
                if (item.Category is Category.Buildings or Category.Vehicles)
                {
                    var renderers = visual.GetComponentsInChildren<MeshRenderer>();
                    Bounds bounds = renderers[0].bounds;
                    foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                    Vector3 anchor = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                    foreach (Transform child in visual) child.localPosition -= anchor;
                }
                visual.localScale = Vector3.one * plan.Scale;
                PrefabUtility.SaveAsPrefabAsset(root, item.Path, out bool success);
                if (!success) throw new IOException(item.Path);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        private static void Copy(Transform source, Transform parent, Vector3 position)
        {
            var child = new GameObject(source.name).transform;
            child.SetParent(parent, false);
            child.SetLocalPositionAndRotation(position, source.localRotation);
            child.localScale = source.localScale;
            child.gameObject.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            child.gameObject.AddComponent<MeshRenderer>().sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials;
            foreach (Transform part in source) Copy(part, child, part.localPosition);
        }
    }
}
