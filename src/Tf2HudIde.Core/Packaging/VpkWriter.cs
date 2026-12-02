using System.Text;

namespace Tf2HudIde.Core.Packaging;

/// <summary>
/// Pure .NET single-file Valve VPK v1 writer (<c>archiveIndex = 0x7FFF</c>) for packaging TF2 HUDs
/// cleanly into a single <c>.vpk</c> ready for <c>tf/custom/</c>.
/// </summary>
public static class VpkWriter
{
    private const uint VpkSignature = 0x55AA1234;

    public static (bool Success, int FileCount, string Message) ExportToVpk(string projectRoot, string destinationVpkPath)
    {
        if (string.IsNullOrWhiteSpace(projectRoot) || !Directory.Exists(projectRoot))
            return (false, 0, "No existe la carpeta del proyecto HUD.");

        var fullRoot = Path.GetFullPath(projectRoot);
        var entries = new List<(string Ext, string Dir, string Name, byte[] Data, uint Crc)>();

        foreach (var file in Directory.GetFiles(fullRoot, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(fullRoot, file).Replace('\\', '/');
            if (rel.StartsWith(".git/", StringComparison.OrdinalIgnoreCase) ||
                rel.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
                rel.StartsWith(".vs/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var data = File.ReadAllBytes(file);
            uint crc = ComputeCrc32(data);

            int slash = rel.LastIndexOf('/');
            string dir = slash >= 0 ? rel[..slash] : " ";
            string fileName = slash >= 0 ? rel[(slash + 1)..] : rel;
            int dot = fileName.LastIndexOf('.');
            string name = dot > 0 ? fileName[..dot] : fileName;
            string ext = dot > 0 && dot < fileName.Length - 1 ? fileName[(dot + 1)..] : " ";

            entries.Add((ext, string.IsNullOrEmpty(dir) ? " " : dir, name, data, crc));
        }

        if (entries.Count == 0)
            return (false, 0, "El HUD no contiene archivos para empaquetar.");

        var destDir = Path.GetDirectoryName(Path.GetFullPath(destinationVpkPath));
        if (!string.IsNullOrEmpty(destDir)) Directory.CreateDirectory(destDir);

        // Build directory tree in memory to compute exact TreeSize + sequential payload offsets
        using var treeMs = new MemoryStream();
        using var treeBw = new BinaryWriter(treeMs, Encoding.UTF8, leaveOpen: true);

        uint currentOffset = 0;
        var orderedPayloads = new List<byte[]>(entries.Count);

        foreach (var extGroup in entries.GroupBy(e => e.Ext, StringComparer.OrdinalIgnoreCase))
        {
            WriteNullUtf8(treeBw, extGroup.Key);
            foreach (var dirGroup in extGroup.GroupBy(e => e.Dir, StringComparer.OrdinalIgnoreCase))
            {
                WriteNullUtf8(treeBw, dirGroup.Key);
                foreach (var entry in dirGroup)
                {
                    WriteNullUtf8(treeBw, entry.Name);
                    treeBw.Write(entry.Crc);                  // CRC32
                    treeBw.Write((ushort)0);                  // PreloadBytes
                    treeBw.Write((ushort)0x7FFF);             // ArchiveIndex (same VPK file)
                    treeBw.Write(currentOffset);              // EntryOffset (relative to tree end)
                    treeBw.Write((uint)entry.Data.Length);    // EntryLength
                    treeBw.Write((ushort)0xFFFF);             // Entry terminator

                    orderedPayloads.Add(entry.Data);
                    currentOffset += (uint)entry.Data.Length;
                }
                treeBw.Write((byte)0); // end of dir
            }
            treeBw.Write((byte)0); // end of ext
        }
        treeBw.Write((byte)0); // end of tree
        treeBw.Flush();

        var treeBytes = treeMs.ToArray();
        using var outFs = new FileStream(destinationVpkPath, FileMode.Create, FileAccess.Write, FileShare.None);
        using var outBw = new BinaryWriter(outFs, Encoding.UTF8, leaveOpen: false);

        outBw.Write(VpkSignature);
        outBw.Write(1u); // VPK v1
        outBw.Write((uint)treeBytes.Length);
        outBw.Write(treeBytes);
        foreach (var payload in orderedPayloads)
            outBw.Write(payload);

        return (true, entries.Count, $"VPK exportado ({entries.Count} archivos) en {Path.GetFileName(destinationVpkPath)}");
    }

    private static void WriteNullUtf8(BinaryWriter bw, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        bw.Write(bytes);
        bw.Write((byte)0);
    }

    private static uint ComputeCrc32(byte[] data)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in data)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        return ~crc;
    }
}
