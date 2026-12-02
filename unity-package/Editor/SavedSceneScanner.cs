using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace UnityMetaAudit.Editor
{
    internal static class SavedSceneScanner
    {
        private static readonly Regex Header = new Regex(
            @"^--- !u!(\d+) &(-?\d+)(?:\s|$)", RegexOptions.CultureInvariant);
        private static readonly Regex Script = new Regex(
            @"^  m_Script:\s*\{\s*fileID:\s*(-?\d+)(?:\s*,\s*guid:\s*([0-9a-fA-F]{32})\s*,\s*type:\s*\d+)?\s*\}\s*$",
            RegexOptions.CultureInvariant);

        internal static string[] Paths(bool buildOnly)
        {
            IEnumerable<string> paths = buildOnly
                ? EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path)
                : AssetDatabase.FindAssets("t:Scene", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath);
            return paths.Where(p => !string.IsNullOrEmpty(p) &&
                    p.StartsWith("Assets/", StringComparison.Ordinal) &&
                    p.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal).ToArray();
        }

        // Inspect saved text only. Never open scenes or execute scene scripts.
        internal static void Scan(string path, List<Finding> findings)
        {
            var fullPath = Path.Combine(Path.GetDirectoryName(Application.dataPath), path);
            var cache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            using (var stream = File.OpenRead(fullPath))
            {
                var prefix = new byte[32];
                int count = stream.Read(prefix, 0, prefix.Length);
                var start = Encoding.UTF8.GetString(prefix, 0, count).TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
                if (!start.StartsWith("%YAML", StringComparison.Ordinal) &&
                    !start.StartsWith("--- !u!", StringComparison.Ordinal))
                {
                    findings.Add(new Finding { kind = "Scan skipped", asset = path,
                        detail = "Not a supported Unity text scene. Use open-scene scan or save as Force Text." });
                    return;
                }
                stream.Position = 0;
                using (var reader = new StreamReader(stream, new UTF8Encoding(false, true), true))
                {
                    bool mono = false, sawHeader = false;
                    string objectId = "";
                    int lineNumber = 0;
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        lineNumber++;
                        if (line.StartsWith("---", StringComparison.Ordinal))
                        {
                            var header = Header.Match(line);
                            mono = header.Success && header.Groups[1].Value == "114";
                            sawHeader |= header.Success;
                            objectId = header.Success ? header.Groups[2].Value : "";
                            continue;
                        }
                        if (!mono || !line.StartsWith("  m_Script:", StringComparison.Ordinal)) continue;
                        var match = Script.Match(line);
                        if (!match.Success)
                        {
                            findings.Add(new Finding { kind = "Scan skipped", asset = path,
                                detail = "Unsupported m_Script format at line " + lineNumber });
                            continue;
                        }
                        string fileId = match.Groups[1].Value;
                        string guid = match.Groups[2].Value;
                        bool missing = fileId == "0";
                        if (!missing && guid.Length == 0)
                        {
                            findings.Add(new Finding { kind = "Scan skipped", asset = path,
                                detail = "Local script reference not resolved at line " + lineNumber });
                            continue;
                        }
                        if (!missing)
                        {
                            if (!cache.TryGetValue(guid, out bool found))
                            {
                                found = !string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(guid));
                                cache[guid] = found;
                            }
                            missing = !found;
                        }
                        if (missing)
                            findings.Add(new Finding { kind = "Possible missing scene script", asset = path,
                                hierarchy = "Serialized object &" + objectId,
                                detail = "Line " + lineNumber + ", script GUID: " +
                                    (guid.Length == 0 ? "(null)" : guid) });
                    }
                    if (!sawHeader)
                        findings.Add(new Finding { kind = "Scan skipped", asset = path,
                            detail = "No supported Unity YAML object headers found." });
                }
            }
        }
    }
}
