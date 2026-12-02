using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace UnityMetaAudit.Editor
{
    internal sealed class StorageAuditWindow : EditorWindow
    {
        [Serializable]
        private sealed class AssetFile
        {
            public string path;
            public long bytes;
            public string sha256;
        }

        [Serializable]
        private sealed class DuplicateGroup
        {
            public long bytesPerFile, extraSourceBytes;
            public List<AssetFile> files = new List<AssetFile>();
        }

        [Serializable]
        private sealed class Report
        {
            public string version = "0.5.0";
            public bool complete;
            public int indexedFiles, hashedFiles;
            public long indexedSourceBytes, duplicateSourceBytes;
            public List<AssetFile> largest = new List<AssetFile>();
            public List<DuplicateGroup> duplicates = new List<DuplicateGroup>();
            public List<string> errors = new List<string>();
        }

        private Report report;
        private Vector2 scroll;
        private int tab, page;
        private const int PageSize = 25;

        [MenuItem("Tools/Unity Meta Audit - Storage")]
        private static void Open() => GetWindow<StorageAuditWindow>("Asset Storage");

        private static string Size(long bytes) => bytes >= 1073741824
            ? (bytes / 1073741824d).ToString("0.00") + " GiB"
            : bytes >= 1048576 ? (bytes / 1048576d).ToString("0.00") + " MiB"
            : bytes >= 1024 ? (bytes / 1024d).ToString("0.0") + " KiB" : bytes + " B";

        private void OnGUI()
        {
            EditorGUILayout.HelpBox("Read-only source-file audit. Identical bytes do not mean identical import settings or safe deletion. 仅分析源文件，不删除资源。", MessageType.Info);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button("Scan Assets / 扫描资源", GUILayout.Height(32))) Scan();
            if (report == null) return;
            EditorGUILayout.LabelField(report.complete ? "Complete / 完成" : "Partial / 未完成");
            EditorGUILayout.LabelField("Indexed files / 文件数", report.indexedFiles.ToString());
            EditorGUILayout.LabelField("Source bytes / 源文件大小", Size(report.indexedSourceBytes));
            EditorGUILayout.LabelField("Hashed candidates / 哈希文件数", report.hashedFiles.ToString());
            EditorGUILayout.LabelField("Extra identical source bytes / 重复文件额外占用", Size(report.duplicateSourceBytes));
            if (GUILayout.Button("Export JSON / 导出")) Export();
            int next = GUILayout.Toolbar(tab, new[] { "Largest / 大文件", "Duplicates / 重复", "Errors / 错误" });
            if (next != tab) { tab = next; page = 0; scroll = Vector2.zero; }
            int count = tab == 0 ? report.largest.Count : tab == 1 ? report.duplicates.Count : report.errors.Count;
            int pages = Math.Max(1, (count + PageSize - 1) / PageSize);
            page = Mathf.Clamp(page, 0, pages - 1);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(page == 0))
                if (GUILayout.Button("Previous")) page--;
            GUILayout.Label((page + 1) + "/" + pages + " | " + count);
            using (new EditorGUI.DisabledScope(page + 1 >= pages))
                if (GUILayout.Button("Next")) page++;
            EditorGUILayout.EndHorizontal();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (tab == 0)
                foreach (var file in report.largest.Skip(page * PageSize).Take(PageSize)) DrawFile(file);
            else if (tab == 1)
                foreach (var group in report.duplicates.Skip(page * PageSize).Take(PageSize))
                {
                    EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                    EditorGUILayout.LabelField(group.files.Count + " copies, extra " + Size(group.extraSourceBytes), EditorStyles.boldLabel);
                    foreach (var file in group.files) DrawFile(file);
                    EditorGUILayout.EndVertical();
                }
            else
                foreach (var error in report.errors.Skip(page * PageSize).Take(PageSize))
                    EditorGUILayout.LabelField(error, EditorStyles.wordWrappedLabel);
            EditorGUILayout.EndScrollView();
        }

        private static void DrawFile(AssetFile file)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(file.path, EditorStyles.wordWrappedLabel);
            GUILayout.Label(Size(file.bytes), GUILayout.Width(86));
            if (GUILayout.Button("Locate", GUILayout.Width(60)))
            {
                var asset = AssetDatabase.LoadMainAssetAtPath(file.path);
                if (asset != null) { Selection.activeObject = asset; EditorGUIUtility.PingObject(asset); }
                else EditorUtility.DisplayDialog("Asset Storage", "Asset not available in Project view. Rescan.", "OK");
            }
            EditorGUILayout.EndHorizontal();
        }

        private static bool SafePath(string full, string root)
        {
            var current = full;
            while (!string.Equals(current, root, StringComparison.Ordinal))
            {
                if (string.IsNullOrEmpty(current)) return false;
                var attrs = File.GetAttributes(current);
                if ((attrs & FileAttributes.ReparsePoint) != 0) return false;
                current = Path.GetDirectoryName(current);
            }
            return (File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0;
        }

        private void Scan()
        {
            report = new Report();
            page = 0;
            var indexed = new List<AssetFile>();
            var root = Path.GetFullPath(Application.dataPath);
            var project = Path.GetDirectoryName(root);
            try
            {
                var paths = AssetDatabase.GetAllAssetPaths()
                    .Where(p => p.StartsWith("Assets/", StringComparison.Ordinal) &&
                        !p.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) && !AssetDatabase.IsValidFolder(p))
                    .Distinct(StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal).ToArray();
                for (int i = 0; i < paths.Length; i++)
                {
                    var path = paths[i];
                    if (EditorUtility.DisplayCancelableProgressBar("Asset Storage: inventory", path, (float)i / paths.Length)) return;
                    try
                    {
                        var full = Path.GetFullPath(Path.Combine(project, path));
                        if (!SafePath(full, root)) { report.errors.Add(path + ": linked path skipped"); continue; }
                        var info = new FileInfo(full);
                        if (!info.Exists) { report.errors.Add(path + ": source file unavailable"); continue; }
                        indexed.Add(new AssetFile { path = path, bytes = info.Length });
                        report.indexedFiles++;
                        report.indexedSourceBytes += info.Length;
                    }
                    catch (Exception ex) { report.errors.Add(path + ": " + ex.Message); }
                }

                var candidates = indexed.Where(f => f.bytes > 0).GroupBy(f => f.bytes)
                    .Where(g => g.Count() > 1).SelectMany(g => g).ToArray();
                using (var sha = SHA256.Create())
                {
                    for (int i = 0; i < candidates.Length; i++)
                    {
                        var file = candidates[i];
                        if (EditorUtility.DisplayCancelableProgressBar("Asset Storage: SHA-256", file.path, (float)i / candidates.Length)) return;
                        try
                        {
                            var full = Path.GetFullPath(Path.Combine(project, file.path));
                            if (!SafePath(full, root)) throw new IOException("Linked path skipped");
                            var before = new FileInfo(full);
                            var length = before.Length;
                            var stamp = before.LastWriteTimeUtc;
                            string hash;
                            using (var stream = File.OpenRead(full))
                                hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
                            before.Refresh();
                            if (length != file.bytes || before.Length != length || before.LastWriteTimeUtc != stamp)
                                throw new IOException("File changed during scan; rescan");
                            file.sha256 = hash;
                            report.hashedFiles++;
                        }
                        catch (Exception ex) { report.errors.Add(file.path + ": " + ex.Message); }
                    }
                }
                report.complete = report.errors.Count == 0;
            }
            catch (Exception ex) { report.errors.Add(ex.Message); }
            finally
            {
                report.largest = indexed.OrderByDescending(f => f.bytes).ThenBy(f => f.path, StringComparer.Ordinal).Take(100).ToList();
                report.duplicates = indexed.Where(f => !string.IsNullOrEmpty(f.sha256))
                    .GroupBy(f => f.sha256 + ":" + f.bytes).Where(g => g.Count() > 1)
                    .Select(g => new DuplicateGroup { bytesPerFile = g.First().bytes,
                        extraSourceBytes = g.First().bytes * (g.Count() - 1L), files = g.ToList() })
                    .OrderByDescending(g => g.extraSourceBytes).ToList();
                report.duplicateSourceBytes = report.duplicates.Sum(g => g.extraSourceBytes);
                EditorUtility.ClearProgressBar();
                Repaint();
            }
        }

        private void Export()
        {
            var path = EditorUtility.SaveFilePanel("Export local storage report", "", "unity-storage-audit", "json");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                // Avoid overwriting existing files, including source assets.
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                using (var writer = new StreamWriter(stream))
                    writer.Write(JsonUtility.ToJson(report, true));
            }
            catch (Exception ex) { EditorUtility.DisplayDialog("Export failed", ex.Message, "OK"); }
        }
    }
}
