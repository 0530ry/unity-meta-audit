using System;
using System.IO;
using System.Security.Cryptography;

namespace UnityMetaAudit.Editor
{
    internal static class AuditFiles
    {
        // Reject paths outside Assets before inspecting filesystem attributes.
        internal static string ResolveAsset(string root, string relativePath)
        {
            root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.IsNullOrEmpty(relativePath) || !relativePath.StartsWith("Assets/", StringComparison.Ordinal))
                throw new IOException("Expected a project-relative Assets path");
            string full = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(root), relativePath));
            var comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, comparison))
                throw new IOException("Asset path is outside Assets");
            for (string current = full; ; current = Path.GetDirectoryName(current))
            {
                if (string.IsNullOrEmpty(current)) throw new IOException("Cannot resolve asset path");
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Linked path skipped");
                if (string.Equals(current, root, comparison)) break;
            }
            return full;
        }

        internal static string HashFile(string full, Func<long, bool> cancel)
        {
            using (var sha = SHA256.Create())
            using (var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                byte[] buffer = new byte[256 * 1024];
                long done = 0;
                int count;
                while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (cancel != null && cancel(done)) throw new OperationCanceledException();
                    sha.TransformBlock(buffer, 0, count, buffer, 0);
                    done += count;
                }
                sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                return BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
            }
        }

        internal static void WriteNewReport(string path, string json)
        {
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(stream))
                writer.Write(json);
        }
    }
}
