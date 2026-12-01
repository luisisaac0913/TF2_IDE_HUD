using System.Text;
using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.Core.Assets;

/// <summary>
/// Pure .NET encoder that writes Source Engine VTF v7.2 textures (BGRA8888) and matching .VMT materials
/// without external tools like VTFEdit.
/// </summary>
public static class VtfEncoder
{
    public const int VtfFormatBgra8888 = 12;
    private const int HeaderSize = 80; // Standard VTF v7.2 header

    public static int NearestPowerOfTwoClamped(int value, int max = 2048)
    {
        int clamped = Math.Clamp(value, 16, max);
        int pow = 16;
        while (pow * 2 <= max && pow < clamped)
            pow *= 2;
        return pow;
    }

    public static byte[] EncodeBgra8888(int width, int height, byte[] bgra32Pixels)
    {
        if (width <= 0 || height <= 0 || width > 4096 || height > 4096)
            throw new ArgumentOutOfRangeException(nameof(width), "VTF dimensions must be between 1 and 4096.");
        if (bgra32Pixels.Length < width * height * 4)
            throw new ArgumentException("Pixel buffer is smaller than width * height * 4.", nameof(bgra32Pixels));

        int pixelByteCount = width * height * 4;
        var output = new byte[HeaderSize + pixelByteCount];

        // Signature "VTF\0"
        Encoding.ASCII.GetBytes("VTF\0", output.AsSpan(0, 4));
        BitConverter.TryWriteBytes(output.AsSpan(4, 4), 7u);  // version major
        BitConverter.TryWriteBytes(output.AsSpan(8, 4), 2u);  // version minor (7.2)
        BitConverter.TryWriteBytes(output.AsSpan(12, 4), (uint)HeaderSize);
        BitConverter.TryWriteBytes(output.AsSpan(16, 2), (ushort)width);
        BitConverter.TryWriteBytes(output.AsSpan(18, 2), (ushort)height);

        // Flags: CLAMP_S (0x04) | CLAMP_T (0x08) | NOMIP (0x100) | NOLOD (0x200) | EIGHTBITALPHA (0x2000)
        const uint flags = 0x04u | 0x08u | 0x100u | 0x200u | 0x2000u;
        BitConverter.TryWriteBytes(output.AsSpan(20, 4), flags);
        BitConverter.TryWriteBytes(output.AsSpan(24, 2), (ushort)1); // frames
        BitConverter.TryWriteBytes(output.AsSpan(26, 2), (ushort)0); // firstFrame

        // Reflectivity (float3 at 32..43)
        BitConverter.TryWriteBytes(output.AsSpan(32, 4), 0.5f);
        BitConverter.TryWriteBytes(output.AsSpan(36, 4), 0.5f);
        BitConverter.TryWriteBytes(output.AsSpan(40, 4), 0.5f);

        // Bumpmap scale (float at 48..51)
        BitConverter.TryWriteBytes(output.AsSpan(48, 4), 1.0f);

        // Format + Mipmaps + LowRes (-1 = NONE)
        BitConverter.TryWriteBytes(output.AsSpan(52, 4), VtfFormatBgra8888);
        output[56] = 1; // mipmapCount
        BitConverter.TryWriteBytes(output.AsSpan(57, 4), -1); // IMAGE_FORMAT_NONE
        output[61] = 0;
        output[62] = 0;
        BitConverter.TryWriteBytes(output.AsSpan(63, 2), (ushort)1); // depth = 1 in v7.2

        Buffer.BlockCopy(bgra32Pixels, 0, output, HeaderSize, pixelByteCount);
        return output;
    }

    public static string GenerateUnlitVmt(string basetexturePath, bool translucent = true)
    {
        var cleanBase = basetexturePath.Replace('\\', '/').TrimStart('/');
        if (cleanBase.StartsWith("materials/", StringComparison.OrdinalIgnoreCase))
            cleanBase = cleanBase["materials/".Length..];
        if (cleanBase.EndsWith(".vtf", StringComparison.OrdinalIgnoreCase))
            cleanBase = cleanBase[..^4];

        var sb = new StringBuilder();
        sb.AppendLine("\"UnlitGeneric\"");
        sb.AppendLine("{");
        sb.AppendLine($"\t\"$basetexture\"\t\t\"{cleanBase}\"");
        sb.AppendLine($"\t\"$translucent\"\t\t\"{(translucent ? "1" : "0")}\"");
        sb.AppendLine("\t\"$vertexcolor\"\t\t\"1\"");
        sb.AppendLine("\t\"$vertexalpha\"\t\t\"1\"");
        sb.AppendLine("\t\"$no_fullbright\"\t\"1\"");
        sb.AppendLine("\t\"$ignorez\"\t\t\t\"1\"");
        sb.AppendLine("}");
        return sb.ToString();
    }

    public static (string VtfPath, string VmtPath, string HudRelativeImageRef) WriteTextureAndMaterial(
        string projectRoot,
        string materialsSubFolder,
        string assetBaseName,
        int width,
        int height,
        byte[] bgra32Pixels,
        bool translucent = true)
    {
        var safeName = SanitizeAssetName(assetBaseName);
        var cleanSub = materialsSubFolder.Replace('\\', '/').Trim('/');
        if (cleanSub.StartsWith("materials/", StringComparison.OrdinalIgnoreCase))
            cleanSub = cleanSub["materials/".Length..];

        var materialsBase = Path.GetFullPath(Path.Combine(projectRoot, "materials"));
        var targetDir = Path.GetFullPath(Path.Combine(materialsBase, cleanSub.Replace('/', Path.DirectorySeparatorChar)));
        if (!targetDir.StartsWith(materialsBase + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Subcarpeta fuera de materials/: '{materialsSubFolder}'.");

        Directory.CreateDirectory(targetDir);

        var vtfPath = Path.Combine(targetDir, $"{safeName}.vtf");
        var vmtPath = Path.Combine(targetDir, $"{safeName}.vmt");

        var vtfBytes = EncodeBgra8888(width, height, bgra32Pixels);
        File.WriteAllBytes(vtfPath, vtfBytes);

        var basetexture = $"{cleanSub}/{safeName}";
        File.WriteAllText(vmtPath, GenerateUnlitVmt(basetexture, translucent));

        // Inside resource/ui/*.res, paths are relative to materials/vgui/ -> "../console/<name>" or "replay/thumbnails/<name>"
        var hudRef = cleanSub.StartsWith("vgui/", StringComparison.OrdinalIgnoreCase)
            ? cleanSub["vgui/".Length..] + "/" + safeName
            : $"../{cleanSub}/{safeName}";

        return (vtfPath, vmtPath, hudRef);
    }

    public static bool ApplyMainMenuBackground(string projectRoot, string hudRelativeImageRef)
    {
        var menuFile = Path.Combine(projectRoot, "resource", "ui", "mainmenuoverride.res");
        if (!File.Exists(menuFile)) return false;

        var doc = VdfParser.ParseFile(menuFile);
        var bg = doc.PrimarySection?.FindSection("Background");
        if (bg == null) return false;

        bg.SetOrAddProperty("visible", "1");
        bg.SetOrAddProperty("image", hudRelativeImageRef);
        File.WriteAllText(menuFile, doc.ToText());
        return true;
    }

    public static string SanitizeAssetName(string raw)
    {
        var chars = (raw ?? string.Empty).Trim().ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_')
            .ToArray();
        var s = new string(chars).Trim('_');
        return string.IsNullOrEmpty(s) ? "custom_bg" : s;
    }
}
