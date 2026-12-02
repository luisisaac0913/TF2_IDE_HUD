using System.Text;
using System.Text.Json;
using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.Core.Assets;

/// <summary>
/// Pure .NET reader for Source Engine VPK archives (v1/v2) and persistent TF2 installation path resolver.
/// Keeps copyrighted Valve game assets local to the user's machine and caches extracted textures in AppData.
/// </summary>
public static class VpkArchiveReader
{
    public const string DefaultTf2Dir = @"C:\Program Files (x86)\Steam\steamapps\common\Team Fortress 2\tf";
    private const uint VpkSignature = 0x55AA1234;

    private static string SettingsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tf2HudIde", "tf2-settings.json");

    public static string LocalAssetCacheDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tf2HudIde", "tf2-assets");

    public static string ResolveTf2Dir(string? explicitDir = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir) && Directory.Exists(explicitDir))
            return explicitDir;

        var saved = LoadSavedTf2Dir();
        if (!string.IsNullOrWhiteSpace(saved) && Directory.Exists(saved))
            return saved;

        return Directory.Exists(DefaultTf2Dir) ? DefaultTf2Dir : string.Empty;
    }

    public static string? LoadSavedTf2Dir()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(SettingsPath));
            if (doc.RootElement.TryGetProperty("tf2Dir", out var prop))
                return prop.GetString();
        }
        catch
        {
            // Ignore malformed local settings
        }
        return null;
    }

    public static void SaveTf2Dir(string tf2Dir)
    {
        try
        {
            var dir = Path.GetDirectoryName(SettingsPath)!;
            Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(new { tf2Dir = tf2Dir.Trim() }, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsPath, json);
        }
        catch
        {
            // Best-effort settings save
        }
    }

    public static bool IsValidTf2Dir(string? tf2Dir) =>
        !string.IsNullOrWhiteSpace(tf2Dir) &&
        Directory.Exists(tf2Dir) &&
        (File.Exists(Path.Combine(tf2Dir, "tf2_textures_dir.vpk")) ||
         File.Exists(Path.Combine(tf2Dir, "gameinfo.txt")));

    public static byte[]? ExtractEntryBytes(string dirVpkPath, string relativeAssetPath)
    {
        if (!File.Exists(dirVpkPath) || string.IsNullOrWhiteSpace(relativeAssetPath))
            return null;

        var target = relativeAssetPath.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
        var dirFolder = Path.GetDirectoryName(dirVpkPath) ?? string.Empty;
        var dirName = Path.GetFileName(dirVpkPath);
        var prefix = dirName.EndsWith("_dir.vpk", StringComparison.OrdinalIgnoreCase)
            ? dirName[..^8]
            : Path.GetFileNameWithoutExtension(dirVpkPath);

        using var fs = new FileStream(dirVpkPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var br = new BinaryReader(fs, Encoding.UTF8, leaveOpen: true);

        if (fs.Length < 12) return null;
        uint sig = br.ReadUInt32();
        if (sig != VpkSignature) return null;

        uint version = br.ReadUInt32();
        uint treeSize = br.ReadUInt32();
        int headerSize = version switch
        {
            1 => 12,
            2 => 28,
            _ => -1
        };
        if (headerSize < 0 || fs.Length < headerSize + treeSize)
            return null;

        fs.Position = headerSize;
        long treeEnd = headerSize + treeSize;

        while (fs.Position < treeEnd)
        {
            var ext = ReadNullTerminatedUtf8(br);
            if (string.IsNullOrEmpty(ext))
                break;

            while (fs.Position < treeEnd)
            {
                var path = ReadNullTerminatedUtf8(br);
                if (string.IsNullOrEmpty(path))
                    break;

                while (fs.Position < treeEnd)
                {
                    var name = ReadNullTerminatedUtf8(br);
                    if (string.IsNullOrEmpty(name))
                        break;

                    _ = br.ReadUInt32(); // CRC
                    ushort preloadBytes = br.ReadUInt16();
                    ushort archiveIndex = br.ReadUInt16();
                    uint entryOffset = br.ReadUInt32();
                    uint entryLength = br.ReadUInt32();
                    ushort terminator = br.ReadUInt16();

                    if (terminator != 0xFFFF)
                        return null;

                    var cleanPath = path == " " ? string.Empty : path.Trim('/');
                    var fullKey = string.IsNullOrEmpty(cleanPath)
                        ? $"{name}.{ext}".ToLowerInvariant()
                        : $"{cleanPath}/{name}.{ext}".ToLowerInvariant();

                    byte[]? preload = preloadBytes > 0 ? br.ReadBytes(preloadBytes) : null;
                    if (!string.Equals(fullKey, target, StringComparison.Ordinal))
                        continue;
                    if (entryLength > 64 * 1024 * 1024)
                        return null;

                    var result = new byte[preloadBytes + entryLength];
                    if (preload != null && preload.Length > 0)
                        Buffer.BlockCopy(preload, 0, result, 0, preload.Length);

                    if (entryLength > 0)
                    {
                        if (archiveIndex == 0x7FFF)
                        {
                            fs.Position = treeEnd + entryOffset;
                            fs.ReadExactly(result, preloadBytes, (int)entryLength);
                        }
                        else
                        {
                            var partPath = Path.Combine(dirFolder, $"{prefix}_{archiveIndex:D3}.vpk");
                            if (!File.Exists(partPath)) return null;
                            using var partFs = new FileStream(partPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                            partFs.Position = entryOffset;
                            partFs.ReadExactly(result, preloadBytes, (int)entryLength);
                        }
                    }

                    return result;
                }
            }
        }

        return null;
    }

    public static VtfImage? TryLoadTf2Backdrop(string tf2Dir, string backdropKey, out string? sourceNote)
    {
        sourceNote = null;
        if (string.IsNullOrWhiteSpace(tf2Dir) || !Directory.Exists(tf2Dir))
            return null;

        string[] candidateVtfPaths = backdropKey switch
        {
            "MapUpward" =>
            [
                "materials/console/background_upward_widescreen.vtf",
                "materials/console/background_upward.vtf"
            ],
            "MapBadlands" =>
            [
                "materials/vgui/maps/menu_photos_cp_badlands.vtf",
                "materials/console/background_gravelpit_widescreen.vtf"
            ],
            _ => []
        };

        if (candidateVtfPaths.Length == 0)
            return null;

        // 1. Check local cache first so UI switches are instantaneous
        Directory.CreateDirectory(LocalAssetCacheDir);
        var cacheFile = Path.Combine(LocalAssetCacheDir, $"{backdropKey}.vtf");
        if (File.Exists(cacheFile))
        {
            var cached = VtfDecoder.DecodeFile(cacheFile);
            if (cached != null)
            {
                sourceNote = "TF2 VPK Cache";
                return cached;
            }
        }

        // 2. Check loose override under tf/materials/
        foreach (var rel in candidateVtfPaths)
        {
            var loose = Path.Combine(tf2Dir, rel.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(loose))
            {
                var decoded = VtfDecoder.DecodeFile(loose);
                if (decoded != null)
                {
                    sourceNote = "TF2 Materials";
                    return decoded;
                }
            }
        }

        // 3. Extract directly from tf2_textures_dir.vpk and cache locally
        var vpkDir = Path.Combine(tf2Dir, "tf2_textures_dir.vpk");
        if (!File.Exists(vpkDir))
            return null;

        foreach (var rel in candidateVtfPaths)
        {
            var bytes = ExtractEntryBytes(vpkDir, rel);
            if (bytes == null) continue;
            var decoded = VtfDecoder.Decode(bytes);
            if (decoded == null) continue;

            try { File.WriteAllBytes(cacheFile, bytes); } catch { /* ignore cache write issues */ }
            sourceNote = $"TF2 VPK ({Path.GetFileName(rel)})";
            return decoded;
        }

        return null;
    }

    public static VtfImage? TryLoadTf2VtfSprite(string? tf2Dir, string? relativeMaterialPath)
    {
        if (string.IsNullOrWhiteSpace(relativeMaterialPath))
            return null;

        var norm = relativeMaterialPath.Trim().Replace('\\', '/');
        while (norm.StartsWith("../", StringComparison.Ordinal) || norm.StartsWith("./", StringComparison.Ordinal))
            norm = norm.StartsWith("../", StringComparison.Ordinal) ? norm[3..] : norm[2..];
        norm = norm.TrimStart('/');
        if (!norm.StartsWith("materials/", StringComparison.OrdinalIgnoreCase))
        {
            if (!norm.StartsWith("vgui/", StringComparison.OrdinalIgnoreCase) &&
                !norm.StartsWith("hud/", StringComparison.OrdinalIgnoreCase) &&
                !norm.StartsWith("replay/", StringComparison.OrdinalIgnoreCase) &&
                !norm.StartsWith("console/", StringComparison.OrdinalIgnoreCase))
            {
                norm = "vgui/" + norm;
            }
            norm = "materials/" + norm;
        }
        if (!norm.EndsWith(".vtf", StringComparison.OrdinalIgnoreCase))
            norm += ".vtf";

        var spriteCacheDir = Path.Combine(LocalAssetCacheDir, "sprites");
        var cacheFile = Path.Combine(spriteCacheDir, norm.Replace('/', '_').ToLowerInvariant());
        if (File.Exists(cacheFile))
        {
            var cached = VtfDecoder.DecodeFile(cacheFile);
            if (cached != null)
                return cached;
        }

        var resolvedTf2Dir = ResolveTf2Dir(tf2Dir);
        if (string.IsNullOrWhiteSpace(resolvedTf2Dir) || !Directory.Exists(resolvedTf2Dir))
            return null;

        var loose = Path.Combine(resolvedTf2Dir, norm.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(loose))
        {
            var decoded = VtfDecoder.DecodeFile(loose);
            if (decoded != null)
                return decoded;
        }

        var vpkDir = Path.Combine(resolvedTf2Dir, "tf2_textures_dir.vpk");
        if (!File.Exists(vpkDir))
            return null;

        var bytes = ExtractEntryBytes(vpkDir, norm);
        if (bytes == null)
            return null;

        var vtf = VtfDecoder.Decode(bytes);
        if (vtf == null)
            return null;

        try
        {
            Directory.CreateDirectory(spriteCacheDir);
            File.WriteAllBytes(cacheFile, bytes);
        }
        catch
        {
            // ignore cache write issues
        }

        return vtf;
    }

    public static VtfImage? TryLoadTf2KillfeedIcon(string? tf2Dir, string iconName = "d_scattergun")
    {
        if (string.IsNullOrWhiteSpace(iconName))
            return null;

        var resolvedTf2Dir = ResolveTf2Dir(tf2Dir);
        if (string.IsNullOrWhiteSpace(resolvedTf2Dir) || !Directory.Exists(resolvedTf2Dir))
            return null;

        Directory.CreateDirectory(LocalAssetCacheDir);
        var modTexCache = Path.Combine(LocalAssetCacheDir, "mod_textures.txt");
        string? modTexContent = null;
        if (File.Exists(modTexCache))
        {
            try { modTexContent = File.ReadAllText(modTexCache); } catch { /* ignore */ }
        }

        if (string.IsNullOrEmpty(modTexContent))
        {
            var looseModTex = Path.Combine(resolvedTf2Dir, "scripts", "mod_textures.txt");
            if (File.Exists(looseModTex))
            {
                modTexContent = File.ReadAllText(looseModTex);
            }
            else
            {
                var miscVpk = Path.Combine(resolvedTf2Dir, "tf2_misc_dir.vpk");
                var bytes = File.Exists(miscVpk) ? ExtractEntryBytes(miscVpk, "scripts/mod_textures.txt") : null;
                if (bytes != null)
                {
                    modTexContent = Encoding.UTF8.GetString(bytes);
                    try { File.WriteAllBytes(modTexCache, bytes); } catch { /* ignore */ }
                }
            }
        }

        if (string.IsNullOrEmpty(modTexContent))
            return null;

        var doc = VdfParser.Parse(modTexContent, "mod_textures.txt");
        var texData = doc.PrimarySection?.FindSection("TextureData")
                      ?? doc.PrimarySection;
        var entry = texData?.FindSection(iconName)
                    ?? (iconName.StartsWith("d_", StringComparison.OrdinalIgnoreCase)
                        ? texData?.FindSection(iconName[2..])
                        : null);
        if (entry == null)
            return null;

        var atlasRel = entry.GetValue("dfile") ?? entry.GetValue("file");
        if (string.IsNullOrWhiteSpace(atlasRel))
            return null;

        if (!int.TryParse(entry.GetValue("x"), out int rx) ||
            !int.TryParse(entry.GetValue("y"), out int ry) ||
            !int.TryParse(entry.GetValue("width"), out int rw) ||
            !int.TryParse(entry.GetValue("height"), out int rh) ||
            rw <= 0 || rh <= 0)
        {
            return null;
        }

        var atlas = TryLoadTf2VtfSprite(resolvedTf2Dir, atlasRel);
        if (atlas == null || atlas.Width <= 0 || atlas.Height <= 0)
            return null;

        // VTF resolution might scale UV coordinates when atlas width differs from 512/1024; clamp safely
        int sx = Math.Clamp(rx, 0, Math.Max(0, atlas.Width - 1));
        int sy = Math.Clamp(ry, 0, Math.Max(0, atlas.Height - 1));
        int cw = Math.Clamp(rw, 1, atlas.Width - sx);
        int ch = Math.Clamp(rh, 1, atlas.Height - sy);

        var cropped = new byte[cw * ch * 4];
        int atlasStride = atlas.Width * 4;
        int cropStride = cw * 4;
        for (int row = 0; row < ch; row++)
        {
            Buffer.BlockCopy(atlas.Bgra32Pixels, (sy + row) * atlasStride + sx * 4, cropped, row * cropStride, cropStride);
        }

        return new VtfImage(cw, ch, atlas.Format, cropped);
    }

    private static string ReadNullTerminatedUtf8(BinaryReader br)
    {
        var bytes = new List<byte>(32);
        int b;
        while ((b = br.BaseStream.ReadByte()) > 0)
            bytes.Add((byte)b);
        return bytes.Count == 0 ? string.Empty : Encoding.UTF8.GetString(bytes.ToArray());
    }
}
