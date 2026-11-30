using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.Core.Scheme;

public sealed record HudFontOption(
    string DisplayName,
    string FontFamilyName,
    string? RelativeTtfPath,
    bool IsBundled
)
{
    public override string ToString() => DisplayName;
}

/// <summary>
/// Manages primary HUD typography across <c>resource/clientscheme_fonts.res</c>
/// and registers custom imported <c>.ttf</c> font files into <c>CustomFontFiles</c>.
/// </summary>
public static class HudFontService
{
    private static readonly (string Display, string Family, string File)[] KnownToonHudFonts =
    [
        ("Komika Axis (ToonHUD)", "Komika Axis", "resource/fonts/ToonHUD KOMIKAX.ttf"),
        ("Dimbo", "Dimbo", "resource/fonts/ToonHUD Dimbo.ttf"),
        ("Prototype", "Prototype", "resource/fonts/Prototype.ttf"),
        ("Prototype Capital", "Prototype Capital", "resource/fonts/Prototype Capital.ttf"),
        ("Hemi Head", "Hemi Head", "resource/fonts/ToonHUD Hemi Head.ttf"),
        ("Montserrat", "Montserrat", "resource/fonts/ToonHUD Montserrat.ttf"),
        ("Lato", "Lato", "resource/fonts/Lato.ttf"),
        ("Karla", "Karla", "resource/fonts/Karla.ttf"),
        ("Gobold", "Gobold", "resource/fonts/Gobold.ttf"),
        ("TF2 Build (Clásico)", "TF2 Build", "resource/TF2Build.ttf"),
        ("TF2 Secondary", "TF2 Secondary", "resource/TF2Secondary.ttf")
    ];

    public static List<HudFontOption> ListAvailableFonts(string projectRoot)
    {
        var list = new List<HudFontOption>();
        var seenFamilies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (display, family, rel) in KnownToonHudFonts)
        {
            var full = Path.Combine(projectRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(full) || family.StartsWith("TF2", StringComparison.OrdinalIgnoreCase))
            {
                list.Add(new HudFontOption(display, family, File.Exists(full) ? rel : null, true));
                seenFamilies.Add(family);
            }
        }

        var fontsDir = Path.Combine(projectRoot, "resource", "fonts");
        if (Directory.Exists(fontsDir))
        {
            foreach (var ttf in Directory.GetFiles(fontsDir, "*.ttf").OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                var rel = Path.GetRelativePath(projectRoot, ttf).Replace('\\', '/');
                if (list.Any(o => string.Equals(o.RelativeTtfPath, rel, StringComparison.OrdinalIgnoreCase)))
                    continue;

                var stem = Path.GetFileNameWithoutExtension(ttf);
                if (stem.Contains("Icons", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (seenFamilies.Add(stem))
                    list.Add(new HudFontOption(stem, stem, rel, false));
            }
        }

        return list;
    }

    public static string? GetCurrentPrimaryFont(string projectRoot, string platform = "WINDOWS")
    {
        var fontsFile = Path.Combine(projectRoot, "resource", "clientscheme_fonts.res");
        if (!File.Exists(fontsFile)) return null;

        var doc = VdfParser.ParseFile(fontsFile);
        var fontsSection = doc.PrimarySection?.FindSection("Fonts");
        if (fontsSection == null) return null;

        foreach (var fontBlock in fontsSection.Sections)
        {
            var sub = fontBlock.Sections.FirstOrDefault() ?? fontBlock;
            foreach (var prop in sub.FindProperties("name"))
            {
                if (!string.IsNullOrEmpty(prop.Condition) && !VdfSectionNode.MatchesCondition(prop.Condition, platform))
                    continue;
                if (prop.InlineTrivia.Contains("Primary font", StringComparison.OrdinalIgnoreCase))
                    return prop.Value.Trim();
            }
        }

        var medium = fontsSection.FindSection("G_FontMedium");
        var mSub = medium?.Sections.FirstOrDefault() ?? medium;
        return mSub?.GetValue("name", false, platform);
    }

    public static int SetPrimaryHudFont(string projectRoot, string fontFamilyName, string platform = "WINDOWS")
    {
        if (string.IsNullOrWhiteSpace(fontFamilyName)) return 0;
        var fontsFile = Path.Combine(projectRoot, "resource", "clientscheme_fonts.res");
        if (!File.Exists(fontsFile)) return 0;

        var doc = VdfParser.ParseFile(fontsFile);
        var fontsSection = doc.PrimarySection?.FindSection("Fonts");
        if (fontsSection == null) return 0;

        int updated = 0;
        foreach (var fontBlock in fontsSection.Sections)
        {
            if (fontBlock.Key.Contains("Icon", StringComparison.OrdinalIgnoreCase) ||
                fontBlock.Key.Contains("Arrow", StringComparison.OrdinalIgnoreCase) ||
                fontBlock.Key.Contains("Slash", StringComparison.OrdinalIgnoreCase))
                continue;

            var sub = fontBlock.Sections.FirstOrDefault() ?? fontBlock;
            foreach (var prop in sub.FindProperties("name"))
            {
                if (!string.IsNullOrEmpty(prop.Condition) && !VdfSectionNode.MatchesCondition(prop.Condition, platform))
                    continue;

                bool isPrimaryTagged = prop.InlineTrivia.Contains("Primary font", StringComparison.OrdinalIgnoreCase);
                bool isMainHudFont = fontBlock.Key.StartsWith("G_Font", StringComparison.OrdinalIgnoreCase)
                                     && !prop.Value.Equals("ToonHUD Icons", StringComparison.OrdinalIgnoreCase);

                if (isPrimaryTagged || isMainHudFont)
                {
                    prop.UpdateValue(fontFamilyName.Trim());
                    updated++;
                }
            }
        }

        if (updated > 0)
            File.WriteAllText(fontsFile, doc.ToText());

        return updated;
    }

    public static (string RelativePath, int UpdatedSlots) ImportAndApplyCustomTtf(
        string projectRoot,
        string sourceTtfPath,
        string resolvedFamilyName,
        string platform = "WINDOWS")
    {
        if (!File.Exists(sourceTtfPath))
            throw new FileNotFoundException("Archivo .ttf no encontrado.", sourceTtfPath);

        var fontsDir = Path.Combine(projectRoot, "resource", "fonts");
        Directory.CreateDirectory(fontsDir);

        var fileName = Path.GetFileName(sourceTtfPath);
        var destPath = Path.Combine(fontsDir, fileName);
        if (!string.Equals(Path.GetFullPath(sourceTtfPath), Path.GetFullPath(destPath), StringComparison.OrdinalIgnoreCase))
            File.Copy(sourceTtfPath, destPath, overwrite: true);

        var rel = $"resource/fonts/{fileName}";
        EnsureRegisteredInCustomFontFiles(projectRoot, rel);

        var family = string.IsNullOrWhiteSpace(resolvedFamilyName)
            ? Path.GetFileNameWithoutExtension(fileName)
            : resolvedFamilyName.Trim();

        int slots = SetPrimaryHudFont(projectRoot, family, platform);
        return (rel, slots);
    }

    private static void EnsureRegisteredInCustomFontFiles(string projectRoot, string relativeFontPath)
    {
        var fontsFile = Path.Combine(projectRoot, "resource", "clientscheme_fonts.res");
        if (!File.Exists(fontsFile)) return;

        var doc = VdfParser.ParseFile(fontsFile);
        var customFiles = doc.PrimarySection?.FindSection("CustomFontFiles");
        if (customFiles == null) return;

        foreach (var prop in customFiles.Properties)
        {
            if (string.Equals(prop.Value.Replace('\\', '/'), relativeFontPath, StringComparison.OrdinalIgnoreCase))
                return;
        }
        foreach (var sec in customFiles.Sections)
        {
            var fVal = sec.GetValue("font");
            if (!string.IsNullOrEmpty(fVal) && string.Equals(fVal.Replace('\\', '/'), relativeFontPath, StringComparison.OrdinalIgnoreCase))
                return;
        }

        int maxIdx = 0;
        foreach (var prop in customFiles.Properties)
        {
            if (int.TryParse(prop.Key, out int n) && n > maxIdx) maxIdx = n;
        }
        foreach (var sec in customFiles.Sections)
        {
            if (int.TryParse(sec.Key, out int n) && n > maxIdx) maxIdx = n;
        }

        customFiles.SetOrAddProperty((maxIdx + 1).ToString(), relativeFontPath);
        File.WriteAllText(fontsFile, doc.ToText());
    }
}
