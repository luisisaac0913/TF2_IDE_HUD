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
        if (translucent)
            sb.AppendLine("\t\"$translucent\"\t\t\"1\"");
        else
            sb.AppendLine("\t\"$nolod\"\t\t\t\"1\"");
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
        var root = doc.PrimarySection;
        var bg = root?.FindSection("Background");
        if (root == null || bg == null) return false;

        // Convert to full-viewport ImagePanel so TF2 stretches cleanly without 9-slice distortion
        bg.SetOrAddProperty("ControlName", "ImagePanel");
        bg.SetOrAddProperty("xpos", "0");
        bg.SetOrAddProperty("ypos", "0");
        bg.SetOrAddProperty("zpos", "-200");
        bg.SetOrAddProperty("wide", "f0");
        bg.SetOrAddProperty("tall", "480");
        bg.SetOrAddProperty("visible", "1");
        bg.SetOrAddProperty("enabled", "1");
        bg.SetOrAddProperty("scaleImage", "1");
        bg.SetOrAddProperty("image", hudRelativeImageRef);

        // Override seasonal (if_christmas_1, if_halloween_*, if_fullmoon) and aspect (if_wider/if_taller)
        // sub-blocks so TF2 never swaps the custom PNG back to Smissmas/Halloween artwork in-game.
        foreach (var cond in bg.Sections)
        {
            if (cond.Key.StartsWith("if_wider", StringComparison.OrdinalIgnoreCase) ||
                cond.Key.StartsWith("if_taller", StringComparison.OrdinalIgnoreCase))
            {
                cond.SetOrAddProperty("wide", "f0");
                cond.SetOrAddProperty("tall", "480");
                if (cond.FindProperties("image").Any())
                    cond.SetOrAddProperty("image", hudRelativeImageRef);
            }
            else if (cond.Key.StartsWith("if_", StringComparison.OrdinalIgnoreCase))
            {
                cond.SetOrAddProperty("image", hudRelativeImageRef);
            }
        }

        // Dedicated CustomMenuBackground layer (zpos -198) without if_* conditionals so TF2's seasonal C++
        // Smissmas/Halloween logic cannot reset the background image back to stock artwork in-game.
        UpsertCustomMenuBackgroundSection(root, bg, hudRelativeImageRef);

        // Hide and push off-screen so TF2 C++ PerformLayout cannot re-show TFCharacterImage/Friends panels
        HidePanelOffscreen(root.FindSection("TFCharacterImage"));
        HidePanelOffscreen(root.FindSection("G_FriendsPanel"));
        HidePanelOffscreen(root.FindSection("FriendsContainer"));

        File.WriteAllText(menuFile, doc.ToText());

        // Clear dark overlay & sidebar wall shader so the custom background isn't dimmed out
        SetSchemeColorTokenAlphaZero(projectRoot, "G_MainMenuOverlay");
        SetSchemeColorTokenAlphaZero(projectRoot, "G_MainMenuShader");
        return true;
    }

    public static VdfSectionNode UpsertCustomMenuBackgroundSection(
        VdfSectionNode root,
        VdfSectionNode anchorBg,
        string hudRelativeImageRef)
    {
        var customBg = root.FindSection("CustomMenuBackground");
        if (customBg == null)
        {
            customBg = new VdfSectionNode
            {
                Key = "CustomMenuBackground",
                KeyRaw = "\"CustomMenuBackground\"",
                LeadingTrivia = "\r\n\t",
                BeforeOpenBraceTrivia = "\r\n\t",
                ClosingLeadingTrivia = "\r\n\t",
                Parent = root
            };
            int bgIdx = root.Children.IndexOf(anchorBg);
            root.Children.Insert(bgIdx >= 0 ? bgIdx + 1 : 0, customBg);
        }
        customBg.SetOrAddProperty("ControlName", "ImagePanel");
        customBg.SetOrAddProperty("fieldName", "CustomMenuBackground");
        customBg.SetOrAddProperty("xpos", "0");
        customBg.SetOrAddProperty("ypos", "0");
        customBg.SetOrAddProperty("zpos", "-198");
        customBg.SetOrAddProperty("wide", "f0");
        customBg.SetOrAddProperty("tall", "480");
        customBg.SetOrAddProperty("visible", "1");
        customBg.SetOrAddProperty("enabled", "1");
        customBg.SetOrAddProperty("scaleImage", "1");
        customBg.SetOrAddProperty("image", hudRelativeImageRef);
        customBg.SetOrAddProperty("mouseinputenabled", "0");
        return customBg;
    }

    private static void HidePanelOffscreen(VdfSectionNode? panel)
    {
        if (panel == null) return;
        panel.SetOrAddProperty("visible", "0");
        panel.SetOrAddProperty("enabled", "0");
        panel.SetOrAddProperty("xpos", "9999");
        panel.SetOrAddProperty("ypos", "9999");
        panel.SetOrAddProperty("wide", "0");
        panel.SetOrAddProperty("tall", "0");
    }

    private static void SetSchemeColorTokenAlphaZero(string projectRoot, string tokenName)
    {
        var colorsPath = Path.Combine(projectRoot, "resource", "clientscheme_colors.res");
        if (!File.Exists(colorsPath)) return;
        var doc = VdfParser.ParseFile(colorsPath);
        var colors = doc.PrimarySection?.FindSection("Colors");
        var prop = colors?.FindProperties(tokenName).FirstOrDefault();
        if (colors == null || prop == null) return;
        colors.SetOrAddProperty(prop.Key, "0 0 0 0", prop.Condition);
        File.WriteAllText(colorsPath, doc.ToText());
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
