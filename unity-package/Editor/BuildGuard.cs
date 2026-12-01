using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine.SceneManagement;

namespace UnityMetaAudit.Editor
{
    public sealed class BuildGuard : IProcessSceneWithReport
    {
        internal const string Key = "UnityMetaAudit.BlockBuildMissingScripts";
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null || !EditorPrefs.GetBool(Key, false)) return;
            var findings = new List<Finding>();
            Scanner.ScanScene(scene, findings, false, false);
            if (findings.Count == 0) return;
            var first = findings[0];
            throw new BuildFailedException("Unity Meta Audit: " + findings.Count +
                " object(s) with missing scripts in " + scene.path + ". First: " + first.hierarchy +
                ". Fix the scripts or disable the local build guard under Tools/Unity Meta Audit.");
        }
    }
}
