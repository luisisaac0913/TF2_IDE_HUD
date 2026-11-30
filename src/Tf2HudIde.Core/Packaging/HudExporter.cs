using System.IO.Compression;

namespace Tf2HudIde.Core.Packaging;

public enum DiffLineKind
{
    Unchanged,
    Added,
    Removed
}

public sealed record DiffLineEntry(int? BaseLine, int? CurrentLine, DiffLineKind Kind, string Text);

public static class HudExporter
{
    public static (bool Success, int FileCount, string Message) ExportToZip(string projectRoot, string zipOutputPath)
    {
        if (!Directory.Exists(projectRoot))
            return (false, 0, $"No existe la carpeta del HUD: {projectRoot}");

        var hudFolderName = Path.GetFileName(projectRoot.TrimEnd('\\', '/'));
        if (string.IsNullOrWhiteSpace(hudFolderName)) hudFolderName = "tf2_hud";

        if (File.Exists(zipOutputPath))
            File.Delete(zipOutputPath);

        int count = 0;
        using var zip = ZipFile.Open(zipOutputPath, ZipArchiveMode.Create);
        foreach (var file in Directory.GetFiles(projectRoot, "*.*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(projectRoot, file).Replace('\\', '/');
            if (rel.StartsWith('.') || rel.Contains("/.")) continue;
            zip.CreateEntryFromFile(file, $"{hudFolderName}/{rel}", CompressionLevel.Optimal);
            count++;
        }

        return (true, count, $"Exportado {count} archivos a '{zipOutputPath}'.");
    }

    public static List<DiffLineEntry> ComputeLineDiff(string baseText, string currentText)
    {
        var a = baseText.Replace("\r\n", "\n").Split('\n');
        var b = currentText.Replace("\r\n", "\n").Split('\n');

        // Compact LCS-based line diff (bounded cleanly for HUD files)
        int n = a.Length;
        int m = b.Length;
        if (n * m > 4_000_000)
            return ComputeSimpleDiff(a, b);

        var dp = new int[n + 1, m + 1];
        for (int i = n - 1; i >= 0; i--)
        {
            for (int j = m - 1; j >= 0; j--)
            {
                dp[i, j] = string.Equals(a[i], b[j], StringComparison.Ordinal)
                    ? dp[i + 1, j + 1] + 1
                    : Math.Max(dp[i + 1, j], dp[i, j + 1]);
            }
        }

        var result = new List<DiffLineEntry>();
        int x = 0, y = 0;
        while (x < n && y < m)
        {
            if (string.Equals(a[x], b[y], StringComparison.Ordinal))
            {
                result.Add(new DiffLineEntry(x + 1, y + 1, DiffLineKind.Unchanged, a[x]));
                x++; y++;
            }
            else if (dp[x + 1, y] >= dp[x, y + 1])
            {
                result.Add(new DiffLineEntry(x + 1, null, DiffLineKind.Removed, a[x]));
                x++;
            }
            else
            {
                result.Add(new DiffLineEntry(null, y + 1, DiffLineKind.Added, b[y]));
                y++;
            }
        }
        while (x < n) { result.Add(new DiffLineEntry(x + 1, null, DiffLineKind.Removed, a[x])); x++; }
        while (y < m) { result.Add(new DiffLineEntry(null, y + 1, DiffLineKind.Added, b[y])); y++; }
        return result;
    }

    private static List<DiffLineEntry> ComputeSimpleDiff(string[] a, string[] b)
    {
        var list = new List<DiffLineEntry>();
        int max = Math.Max(a.Length, b.Length);
        for (int i = 0; i < max; i++)
        {
            if (i < a.Length && i < b.Length && a[i] == b[i])
                list.Add(new DiffLineEntry(i + 1, i + 1, DiffLineKind.Unchanged, a[i]));
            else
            {
                if (i < a.Length) list.Add(new DiffLineEntry(i + 1, null, DiffLineKind.Removed, a[i]));
                if (i < b.Length) list.Add(new DiffLineEntry(null, i + 1, DiffLineKind.Added, b[i]));
            }
        }
        return list;
    }
}
