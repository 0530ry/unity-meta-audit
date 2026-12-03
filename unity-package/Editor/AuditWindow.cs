using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnityMetaAudit.Editor
{
    internal sealed class AuditWindow : EditorWindow
    {
        [Serializable]
        private sealed class Report
        {
            public string version = "0.5.1";
            public string savedSceneScope;
            public bool scanPrefabs, scanOpenScenes, inspectReferences;
            public int scannedItems, plannedItems;
            public bool complete;
            public List<Finding> findings = new List<Finding>();
        }

        private Report report = new Report();
        private bool prefabs = true, scenes = true, references = true;
        private int savedSceneScope;
        private string filter = "", status = "Ready / 就绪";
        private Vector2 scroll;
        private int page;
        private const int PageSize = 50;

        [MenuItem("Tools/Unity Meta Audit")]
        private static void Open() => GetWindow<AuditWindow>("Meta Audit");

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Unity Meta Audit", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Read-only scan. Saved scenes are checked on disk, never opened. 只读扫描，不修改资源。", MessageType.Info);
            prefabs = EditorGUILayout.ToggleLeft("Prefab assets / 预制体", prefabs);
            scenes = EditorGUILayout.ToggleLeft("Open scenes / 已打开场景", scenes);
            savedSceneScope = EditorGUILayout.Popup("Saved scenes / 已保存场景", savedSceneScope,
                new[] { "Off / 关闭", "Enabled build settings / 构建设置", "All Assets scenes / 全部场景" });
            references = EditorGUILayout.ToggleLeft("Possible broken object references (loaded objects) / 疑似丢失引用", references);
            var old = EditorPrefs.GetBool(BuildGuard.Key, false);
            var guard = EditorGUILayout.ToggleLeft("Block builds on missing scene scripts (local opt-in)", old);
            if (old != guard) EditorPrefs.SetBool(BuildGuard.Key, guard);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || (!prefabs && !scenes && savedSceneScope == 0)))
                if (GUILayout.Button("Scan project / 开始扫描", GUILayout.Height(32))) Scan();
            EditorGUILayout.LabelField(status, EditorStyles.wordWrappedLabel);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Search / 搜索", GUILayout.Width(90));
            var newFilter = EditorGUILayout.TextField(filter);
            if (newFilter != filter) { filter = newFilter; page = 0; }
            using (new EditorGUI.DisabledScope(report.savedSceneScope == null))
                if (GUILayout.Button("Export JSON", GUILayout.Width(100))) Export();
            EditorGUILayout.EndHorizontal();

            var rows = report.findings.Where(f =>
                (f.kind + " " + f.asset + " " + f.hierarchy + " " + f.detail)
                    .IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            int pages = Math.Max(1, (rows.Count + PageSize - 1) / PageSize);
            page = Mathf.Clamp(page, 0, pages - 1);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(page == 0))
                if (GUILayout.Button("Previous")) page--;
            GUILayout.Label((page + 1) + "/" + pages + " | " + rows.Count + " results");
            using (new EditorGUI.DisabledScope(page + 1 >= pages))
                if (GUILayout.Button("Next")) page++;
            EditorGUILayout.EndHorizontal();

            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var f in rows.Skip(page * PageSize).Take(PageSize))
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.LabelField(f.kind, EditorStyles.boldLabel);
                EditorGUILayout.LabelField(f.asset, EditorStyles.wordWrappedLabel);
                EditorGUILayout.LabelField(f.hierarchy ?? "", EditorStyles.wordWrappedLabel);
                EditorGUILayout.LabelField(f.detail ?? "", EditorStyles.wordWrappedLabel);
                if (GUILayout.Button("Locate / 定位", GUILayout.Width(100))) Locate(f);
                EditorGUILayout.EndVertical();
            }
            EditorGUILayout.EndScrollView();
        }

        private void Scan()
        {
            report = new Report { scanPrefabs = prefabs, scanOpenScenes = scenes, inspectReferences = references,
                savedSceneScope = new[] { "off", "build-settings", "all-assets" }[savedSceneScope] };
            page = 0;
            try
            {
                var jobs = new List<KeyValuePair<string, Action>>();
                var openPaths = new HashSet<string>(StringComparer.Ordinal);
                if (scenes)
                {
                    for (int i = 0; i < SceneManager.sceneCount; i++)
                    {
                        var scene = SceneManager.GetSceneAt(i);
                        if (!scene.IsValid() || !scene.isLoaded) continue;
                        if (!string.IsNullOrEmpty(scene.path)) openPaths.Add(scene.path);
                        jobs.Add(new KeyValuePair<string, Action>(scene.name,
                            () => Scanner.ScanScene(scene, report.findings, references, true)));
                    }
                }
                if (prefabs)
                    foreach (var path in Scanner.PrefabPaths())
                        jobs.Add(new KeyValuePair<string, Action>(path,
                            () => Scanner.ScanPrefab(path, report.findings, references)));
                if (savedSceneScope != 0)
                    foreach (var path in SavedSceneScanner.Paths(savedSceneScope == 1))
                        if (!openPaths.Contains(path))
                            jobs.Add(new KeyValuePair<string, Action>(path,
                                () => SavedSceneScanner.Scan(path, report.findings)));
                report.plannedItems = jobs.Count;
                for (int i = 0; i < jobs.Count; i++)
                {
                    var job = jobs[i];
                    if (EditorUtility.DisplayCancelableProgressBar("Unity Meta Audit", job.Key,
                        (float)i / jobs.Count))
                    {
                        status = "Cancelled / 已取消 — " + report.scannedItems + "/" + report.plannedItems;
                        return;
                    }
                    try { job.Value(); }
                    catch (Exception ex)
                    {
                        report.findings.Add(new Finding { kind = "Scan error", asset = job.Key, detail = ex.Message });
                    }
                    report.scannedItems++;
                }
                report.complete = !report.findings.Any(f => f.kind == "Scan error" || f.kind == "Scan skipped");
                status = (report.complete ? "Complete / 完成" : "Incomplete / 存在跳过或错误") +
                    " — " + report.scannedItems + "/" + report.plannedItems + " items, " + report.findings.Count + " findings";
            }
            catch (Exception ex) { status = "Incomplete: " + ex.Message; }
            finally { EditorUtility.ClearProgressBar(); Repaint(); }
        }

        private static void Locate(Finding f)
        {
            var obj = f.instanceId == 0 ? null : EditorUtility.InstanceIDToObject(f.instanceId) as GameObject;
            // Instance IDs can become stale after scene edits; verify hierarchy and scene.
            if (obj != null && Scanner.HierarchyPath(obj.transform) == f.hierarchy &&
                (obj.scene.path == f.asset || (string.IsNullOrEmpty(obj.scene.path) &&
                    f.asset == "(unsaved scene: " + obj.scene.name + ")")))
            {
                Selection.activeGameObject = obj;
                EditorGUIUtility.PingObject(obj);
                return;
            }
            var asset = AssetDatabase.LoadMainAssetAtPath(f.asset);
            if (asset != null) { Selection.activeObject = asset; EditorGUIUtility.PingObject(asset); }
            else EditorUtility.DisplayDialog("Unity Meta Audit", "Location no longer exists. Rescan the project.", "OK");
        }

        private void Export()
        {
            var path = EditorUtility.SaveFilePanel("Export local audit report", "", "unity-audit", "json");
            if (string.IsNullOrEmpty(path)) return;
            try { AuditFiles.WriteNewReport(path, JsonUtility.ToJson(report, true)); }
            catch (Exception ex) { EditorUtility.DisplayDialog("Export failed", ex.Message, "OK"); }
        }
    }
}
