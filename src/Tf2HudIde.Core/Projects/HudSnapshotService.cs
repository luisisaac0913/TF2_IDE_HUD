using System.Text.Json;

namespace Tf2HudIde.Core.Projects;

public sealed record HudSnapshotInfo(string Id, string Label, DateTime CreatedUtc, string SnapshotPath, int FileCount);

/// <summary>
/// Full HUD workspace snapshots stored under AppData so creators can save and restore
/// multi-file visual experiments in 1 click without touching <c>templates/</c> or <c>.git/</c>.
/// </summary>
public sealed class HudSnapshotService
{
    private readonly string _snapshotsRoot;

    public HudSnapshotService(string? customRoot = null)
    {
        _snapshotsRoot = customRoot ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Tf2HudIde",
            "snapshots");
    }

    public List<HudSnapshotInfo> ListSnapshots(string projectRoot)
    {
        var dir = GetProjectSnapshotFolder(projectRoot);
        if (!Directory.Exists(dir)) return [];

        var list = new List<HudSnapshotInfo>();
        foreach (var snapDir in Directory.GetDirectories(dir))
        {
            var metaPath = Path.Combine(snapDir, ".snapshot.json");
            if (!File.Exists(metaPath)) continue;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(metaPath));
                var r = doc.RootElement;
                list.Add(new HudSnapshotInfo(
                    Path.GetFileName(snapDir),
                    r.TryGetProperty("label", out var l) ? l.GetString() ?? "Snapshot" : "Snapshot",
                    r.TryGetProperty("createdUtc", out var c) && DateTime.TryParse(c.GetString(), out var dt) ? dt : Directory.GetCreationTimeUtc(snapDir),
                    snapDir,
                    r.TryGetProperty("fileCount", out var fc) ? fc.GetInt32() : 0));
            }
            catch
            {
                // Ignore malformed metadata
            }
        }
        return [.. list.OrderByDescending(s => s.CreatedUtc)];
    }

    public (bool Success, HudSnapshotInfo? Snapshot, string Message) CreateSnapshot(string projectRoot, string label)
    {
        if (string.IsNullOrWhiteSpace(projectRoot) || !Directory.Exists(projectRoot))
            return (false, null, "No hay un proyecto HUD activo para guardar.");

        var cleanLabel = string.IsNullOrWhiteSpace(label) ? "Checkpoint visual" : label.Trim();
        var id = $"{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..4]}";
        var snapDir = Path.Combine(GetProjectSnapshotFolder(projectRoot), id);
        var filesDir = Path.Combine(snapDir, "files");
        Directory.CreateDirectory(filesDir);

        int count = CopyProjectTree(projectRoot, filesDir);
        var created = DateTime.UtcNow;
        var meta = JsonSerializer.Serialize(new
        {
            label = cleanLabel,
            createdUtc = created.ToString("O"),
            fileCount = count
        }, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(snapDir, ".snapshot.json"), meta);

        var info = new HudSnapshotInfo(id, cleanLabel, created, snapDir, count);
        return (true, info, $"Snapshot '{cleanLabel}' guardado ({count} archivos).");
    }

    public (bool Success, string Message) RestoreSnapshot(string projectRoot, HudSnapshotInfo snapshot)
    {
        var filesDir = Path.Combine(snapshot.SnapshotPath, "files");
        if (!Directory.Exists(filesDir) || !Directory.Exists(projectRoot))
            return (false, "El snapshot seleccionado ya no existe.");

        // Remove current non-.git files then restore snapshot cleanly
        foreach (var existing in Directory.GetFiles(projectRoot, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(projectRoot, existing).Replace('\\', '/');
            if (rel.StartsWith(".git/", StringComparison.OrdinalIgnoreCase) || rel.Equals(".git", StringComparison.OrdinalIgnoreCase))
                continue;
            File.SetAttributes(existing, FileAttributes.Normal);
            File.Delete(existing);
        }

        int restored = CopyProjectTree(filesDir, projectRoot);
        return (true, $"Snapshot '{snapshot.Label}' restaurado ({restored} archivos).");
    }

    private string GetProjectSnapshotFolder(string projectRoot)
    {
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(projectRoot).ToLowerInvariant())))[..12];
        var name = Path.GetFileName(projectRoot.TrimEnd('\\', '/'));
        return Path.Combine(_snapshotsRoot, $"{name}_{hash}");
    }

    private static int CopyProjectTree(string srcRoot, string dstRoot)
    {
        int count = 0;
        var fullSrc = Path.GetFullPath(srcRoot);
        foreach (var file in Directory.GetFiles(fullSrc, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(fullSrc, file).Replace('\\', '/');
            if (rel.StartsWith(".git/", StringComparison.OrdinalIgnoreCase) ||
                rel.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
                rel.StartsWith(".vs/", StringComparison.OrdinalIgnoreCase))
                continue;

            var dst = Path.Combine(dstRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            File.Copy(file, dst, overwrite: true);
            count++;
        }
        return count;
    }
}
