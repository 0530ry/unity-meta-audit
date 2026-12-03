using System.Security.Cryptography;
using UnityMetaAudit.Editor;

string project = Path.Combine(Path.GetTempPath(), "meta-audit-" + Guid.NewGuid().ToString("N"));
string root = Path.Combine(project, "Assets");
Directory.CreateDirectory(root);
int passed = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new Exception("FAIL: " + name);
    Console.WriteLine("PASS: " + name);
    passed++;
}
bool Throws<T>(Action action) where T : Exception
{
    try { action(); return false; }
    catch (T) { return true; }
}
try
{
    string path = Path.Combine(root, "file.bin");
    byte[] data = Enumerable.Range(0, 800000).Select(i => (byte)(i % 251)).ToArray();
    File.WriteAllBytes(path, data);
    Check(AuditFiles.ResolveAsset(root, "Assets/file.bin") == path, "valid source path");
    Check(Throws<IOException>(() => AuditFiles.ResolveAsset(root, "Assets/../outside.bin")), "reject traversal");
    Check(Throws<IOException>(() => AuditFiles.ResolveAsset(root, "Packages/test")), "reject non-Assets path");
    Check(AuditFiles.HashFile(path, null) == Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant(), "multi-block hash");
    Check(Throws<OperationCanceledException>(() => AuditFiles.HashFile(path, n => n >= 262144)), "mid-file cancellation");
    File.WriteAllBytes(Path.Combine(root, "empty"), Array.Empty<byte>());
    Check(AuditFiles.HashFile(Path.Combine(root, "empty"), null) == Convert.ToHexString(SHA256.HashData(Array.Empty<byte>())).ToLowerInvariant(), "empty hash");
    string report = Path.Combine(project, "report.json");
    AuditFiles.WriteNewReport(report, "{\"ok\":true}");
    Check(File.ReadAllText(report) == "{\"ok\":true}", "new report");
    Check(Throws<IOException>(() => AuditFiles.WriteNewReport(report, "overwrite")) && File.ReadAllText(report) == "{\"ok\":true}", "no overwrite");
    if (!OperatingSystem.IsWindows())
    {
        File.CreateSymbolicLink(Path.Combine(root, "link"), path);
        Check(Throws<IOException>(() => AuditFiles.ResolveAsset(root, "Assets/link")), "reject linked file");
    }
    Console.WriteLine($"{passed} checks passed.");
}
finally { Directory.Delete(project, true); }
