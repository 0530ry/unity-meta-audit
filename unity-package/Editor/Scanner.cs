using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnityMetaAudit.Editor
{
    [Serializable]
    internal sealed class Finding
    {
        public string kind, asset, hierarchy, detail;
        public int instanceId;
    }

    internal static class Scanner
    {
        internal static void ScanRoot(GameObject root, string asset, List<Finding> findings, bool inspectReferences, bool live)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == null) continue;
                var go = t.gameObject;
                string hierarchy = HierarchyPath(t);
                int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
                if (missing > 0)
                    findings.Add(new Finding { kind = "Missing script", asset = asset, hierarchy = hierarchy,
                        detail = missing + " missing component(s)", instanceId = live ? go.GetInstanceID() : 0 });
                if (!inspectReferences) continue;
                foreach (var component in go.GetComponents<Component>())
                {
                    if (component == null || component is Transform) continue;
                    try
                    {
                        using (var serialized = new SerializedObject(component))
                        {
                            var property = serialized.GetIterator();
                            while (property.Next(true))
                            {
                                if (property.propertyType != SerializedPropertyType.ObjectReference ||
                                    property.propertyPath == "m_Script") continue;
                                if (property.objectReferenceValue == null && property.objectReferenceInstanceIDValue != 0)
                                    findings.Add(new Finding { kind = "Possible missing reference", asset = asset,
                                        hierarchy = hierarchy, detail = component.GetType().Name + "." + property.propertyPath,
                                        instanceId = live ? go.GetInstanceID() : 0 });
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        findings.Add(new Finding { kind = "Scan error", asset = asset, hierarchy = hierarchy,
                            detail = component.GetType().Name + ": " + ex.Message });
                    }
                }
            }
        }

        internal static string HierarchyPath(Transform t)
        {
            var names = new Stack<string>();
            for (; t != null; t = t.parent) names.Push(t.name + "[" + t.GetSiblingIndex() + "]");
            return string.Join("/", names);
        }

        internal static void ScanScene(Scene scene, List<Finding> findings, bool refs, bool live)
        {
            if (!scene.IsValid() || !scene.isLoaded) return;
            string path = string.IsNullOrEmpty(scene.path) ? "(unsaved scene: " + scene.name + ")" : scene.path;
            foreach (var root in scene.GetRootGameObjects()) ScanRoot(root, path, findings, refs, live);
        }

        internal static string[] PrefabPaths()
        {
            return AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                .Distinct().OrderBy(p => p, StringComparer.Ordinal).ToArray();
        }

        internal static void ScanPrefab(string path, List<Finding> findings, bool refs)
        {
            // Inspect the persistent asset, not a loaded editable prefab scene.
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (root == null)
            {
                findings.Add(new Finding { kind = "Scan error", asset = path, detail = "Cannot load prefab" });
                return;
            }
            ScanRoot(root, path, findings, refs, false);
        }
    }
}
