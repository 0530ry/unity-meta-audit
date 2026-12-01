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
            public string version = "0.3.0";
            public bool complete;
            public List<Finding> findings = new List<Finding>();
        }

        private Report report = new Report();
        private bool prefabs = true, scenes = true, references = true;
        private string filter = "", status = "Ready / 就绪";
        private Vector2 scroll;
        private int page;
        private const int PageSize = 50;

        [MenuItem("Tools/Unity Meta Audit")]
        private static void Open() => GetWindow<AuditWindow>("Meta Audit");

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Unity Meta Audit", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Read-only scan of prefab assets and open scenes. 不修改资源；不会打开其他场景。", MessageType.Info);
            prefabs = EditorGUILayout.ToggleLeft("Prefab assets / 预制体", prefabs);
            scenes = EditorGUILayout.ToggleLeft("Open scenes / 已打开场景", scenes);
            references = EditorGUILayout.ToggleLeft("Possible broken object references / 疑似丢失引用", references);
            var old = EditorPrefs.GetBool(BuildGuard.Key, false);
            var guard = EditorGUILayout.ToggleLeft("Block builds on missing scene scripts (local opt-in)", old);
            if (old != guard) EditorPrefs.SetBool(BuildGuard.Key, guard);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || (!prefabs && !scenes)))
                if (GUILayout.Button("Scan project / 开始扫描", GUILayout.Height(32))) Scan();
            EditorGUILayout.LabelField(status, EditorStyles.wordWrappedLabel);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Search / 搜索", GUILayout.Width(90));
            var newFilter = EditorGUILayout.TextField(filter);
            if (newFilter != filter) { filter = newFilter; page = 0; }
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
            report = new Report();
            page = 0;
            try
            {
                if (scenes)
                {
                    for (int i = 0; i < SceneManager.sceneCount; i++)
                        Scanner.ScanScene(SceneManager.GetSceneAt(i), report.findings, references, true);
                }
                var paths = prefabs ? Scanner.PrefabPaths() : Array.Empty<string>();
                for (int i = 0; i < paths.Length; i++)
                {
                    if (EditorUtility.DisplayCancelableProgressBar("Unity Meta Audit", paths[i],
                        (float)i / paths.Length))
                    {
                        status = "Cancelled / 已取消 — partial results: " + report.findings.Count;
                        return;
                    }
                    try { Scanner.ScanPrefab(paths[i], report.findings, references); }
                    catch (Exception ex)
                    {
                        report.findings.Add(new Finding { kind = "Scan error", asset = paths[i], detail = ex.Message });
                    }
                }
                report.complete = !report.findings.Any(f => f.kind == "Scan error");
                status = (report.complete ? "Complete / 完成" : "Incomplete / 存在扫描错误") +
                    " — " + report.findings.Count + " findings";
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
            try { File.WriteAllText(path, JsonUtility.ToJson(report, true)); }
            catch (Exception ex) { EditorUtility.DisplayDialog("Export failed", ex.Message, "OK"); }
        }
    }
}
