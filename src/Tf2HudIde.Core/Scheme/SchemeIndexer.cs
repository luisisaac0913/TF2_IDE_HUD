using System.Globalization;
using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.Core.Scheme;

public sealed record HudColorDef(
    string Name,
    string RawValue,
    byte R,
    byte G,
    byte B,
    byte A,
    string FilePath,
    int Line,
    string Comment
);

public sealed record HudFontDef(
    string Name,
    string FontFamily,
    string Tall,
    string Weight,
    bool Antialias,
    bool Outline,
    bool Dropshadow,
    string FilePath,
    int Line
);

public sealed record HudBorderDef(
    string Name,
    string Inset,
    string BorderType,
    string FilePath,
    int Line,
    string? BackgroundType = null,
    string? ColorRaw = null,
    string? ImagePath = null,
    int SrcCornerHeight = 0,
    int SrcCornerWidth = 0,
    string? LineColorRaw = null,
    int LineThickness = 0
);

public sealed class SchemeIndex
{
    public Dictionary<string, HudColorDef> Colors { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, HudFontDef> Fonts { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, HudBorderDef> Borders { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> CustomFontFiles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> MaterialVmtPaths { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> LoadedSchemeFiles { get; } = [];
    public List<VdfDiagnostic> Diagnostics { get; } = [];
}

public static class SchemeIndexer
{
    private static readonly HashSet<string> BuiltInSourceColors = new(StringComparer.OrdinalIgnoreCase)
    {
        "White", "Black", "Red", "Green", "Blue", "Yellow", "Orange", "Blank", "TransparentBlack",
        "TanLight", "TanDark", "TanDarker", "HudOffWhite", "HudWhite", "HudBlack",
        "RedSolid", "BlueSolid", "Gray", "DarkGrey", "LightGrey", "ProgressOffWhite",
        "CreditsGreen", "QualityColorNormal", "QualityColorUnique", "QualityColorStrange",
        "QualityColorUnusual", "QualityColorVintage", "QualityColorGenuine", "QualityColorHaunted",
        "QualityColorCollectors", "QualityColorDecorated", "Panel.BgColor", "ControlBG"
    };

    private static readonly HashSet<string> BuiltInSourceFonts = new(StringComparer.OrdinalIgnoreCase)
    {
        "Default", "DefaultSmall", "DefaultLarge", "DefaultVerySmall", "UiBold",
        "HudFontGiant", "HudFontGiantBold", "HudFontBiggerBold", "HudFontBig", "HudFontMediumBig",
        "HudFontMediumBigBold", "HudFontMedium", "HudFontMediumBold", "HudFontMediumSmall",
        "HudFontMediumSmallBold", "HudFontSmall", "HudFontSmallishBold", "HudFontSmallBold",
        "HudFontSmallest", "HudFontSmallestBold", "ScoreboardSmall", "ScoreboardMedium",
        "ScoreboardMediumSmall", "ScoreboardTeamName", "ScoreboardTeamNameLarge", "ChatFont", "ChatMiniFont"
    };

    private static readonly string[] ColorPropertyKeys =
    [
        "fgcolor", "bgcolor", "fillcolor", "drawcolor",
        "fgcolor_override", "bgcolor_override",
        "defaultFgColor_override", "defaultBgColor_override",
        "armedFgColor_override", "armedBgColor_override",
        "depressedFgColor_override", "depressedBgColor_override",
        "selectedFgColor_override", "selectedBgColor_override",
        "disabledFgColor1_override", "disabledFgColor2_override"
    ];

    public static SchemeIndex Build(string hudRoot, string activePlatform = "WINDOWS")
    {
        var index = new SchemeIndex();

        var fontsDir = Path.Combine(hudRoot, "resource", "fonts");
        if (Directory.Exists(fontsDir))
        {
            foreach (var f in Directory.GetFiles(fontsDir, "*.*", SearchOption.AllDirectories))
                index.CustomFontFiles.Add(Path.GetRelativePath(hudRoot, f).Replace('\\', '/'));
        }

        var materialsDir = Path.Combine(hudRoot, "materials");
        if (Directory.Exists(materialsDir))
        {
            foreach (var f in Directory.GetFiles(materialsDir, "*.vmt", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(materialsDir, f).Replace('\\', '/');
                if (rel.EndsWith(".vmt", StringComparison.OrdinalIgnoreCase))
                    rel = rel[..^4];
                index.MaterialVmtPaths.Add(rel);
            }
        }

        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in new[] { "resource/clientscheme.res", "resource/sourcescheme.res", "resource/chatscheme.res" })
        {
            var full = Path.Combine(hudRoot, entry.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(full))
                LoadSchemeRecursive(hudRoot, full, visited, index, activePlatform);
        }

        return index;
    }

    private static void LoadSchemeRecursive(
        string hudRoot,
        string fullPath,
        HashSet<string> visited,
        SchemeIndex index,
        string activePlatform)
    {
        var canonical = Path.GetFullPath(fullPath);
        if (!visited.Add(canonical) || !File.Exists(canonical))
            return;

        index.LoadedSchemeFiles.Add(canonical);
        var doc = VdfParser.ParseFile(canonical);
        index.Diagnostics.AddRange(doc.Diagnostics);

        var dir = Path.GetDirectoryName(canonical) ?? hudRoot;
        foreach (var directive in doc.Directives)
        {
            if (!directive.Directive.Equals("#base", StringComparison.OrdinalIgnoreCase))
                continue;

            var target = ResolveBasePath(hudRoot, dir, directive.Path);
            if (target != null && File.Exists(target))
            {
                LoadSchemeRecursive(hudRoot, target, visited, index, activePlatform);
            }
            else
            {
                index.Diagnostics.Add(new VdfDiagnostic(
                    canonical,
                    directive.Line,
                    directive.Column,
                    VdfDiagnosticSeverity.Warning,
                    $"Archivo #base no encontrado localmente: '{directive.Path}'.",
                    "SCH001"));
            }
        }

        var root = doc.PrimarySection;
        if (root == null) return;

        var colorsSection = root.FindSection("Colors");
        if (colorsSection != null)
        {
            foreach (var prop in colorsSection.Properties)
            {
                if (!string.IsNullOrEmpty(prop.Condition) && !VdfSectionNode.MatchesCondition(prop.Condition, activePlatform))
                    continue;

                if (TryParseRgba(prop.Value, out byte r, out byte g, out byte b, out byte a))
                {
                    index.Colors[prop.Key] = new HudColorDef(
                        prop.Key,
                        prop.Value,
                        r, g, b, a,
                        canonical,
                        prop.Line,
                        prop.InlineTrivia.Trim());
                }
            }
        }

        var fontsSection = root.FindSection("Fonts");
        if (fontsSection != null)
        {
            foreach (var fontBlock in fontsSection.Sections)
            {
                var firstSub = fontBlock.Sections.FirstOrDefault() ?? fontBlock;
                var name = firstSub.GetValue("name", false, activePlatform) ?? string.Empty;
                var tall = firstSub.GetValue("tall", false, activePlatform) ?? "14";
                var weight = firstSub.GetValue("weight", false, activePlatform) ?? "400";
                var aa = firstSub.GetValue("antialias", false, activePlatform) == "1";
                var outline = firstSub.GetValue("outline", false, activePlatform) == "1";
                var shadow = firstSub.GetValue("dropshadow", false, activePlatform) == "1";

                index.Fonts[fontBlock.Key] = new HudFontDef(
                    fontBlock.Key, name, tall, weight, aa, outline, shadow, canonical, fontBlock.Line);
            }
        }

        var bordersSection = root.FindSection("Borders");
        if (bordersSection != null)
        {
            foreach (var borderBlock in bordersSection.Sections)
            {
                var inset = borderBlock.GetValue("inset", false, activePlatform) ?? "0 0 0 0";
                var bType = borderBlock.GetValue("bordertype", false, activePlatform) ?? "Standard";
                var bgType = borderBlock.GetValue("backgroundtype", false, activePlatform);
                var colorRaw = borderBlock.GetValue("color", false, activePlatform);
                var imagePath = borderBlock.GetValue("image", false, activePlatform);
                int srcH = int.TryParse(borderBlock.GetValue("src_corner_height", false, activePlatform), out var hVal) ? hVal : 0;
                int srcW = int.TryParse(borderBlock.GetValue("src_corner_width", false, activePlatform), out var wVal) ? wVal : 0;

                string? lineColorRaw = null;
                int lineThickness = 0;
                foreach (var edgeName in new[] { "Top", "Bottom", "Left", "Right" })
                {
                    var edgeSec = borderBlock.FindSection(edgeName);
                    if (edgeSec == null) continue;
                    lineThickness = Math.Max(lineThickness, edgeSec.Sections.Count());
                    foreach (var layerSec in edgeSec.Sections)
                    {
                        var layerColor = layerSec.GetValue("color", false, activePlatform);
                        if (!string.IsNullOrWhiteSpace(layerColor))
                            lineColorRaw ??= layerColor;
                    }
                }

                index.Borders[borderBlock.Key] = new HudBorderDef(
                    borderBlock.Key,
                    inset,
                    bType,
                    canonical,
                    borderBlock.Line,
                    bgType,
                    colorRaw,
                    imagePath,
                    srcH,
                    srcW,
                    lineColorRaw,
                    lineThickness);
            }
        }
    }

    public static string? ResolveBasePath(string hudRoot, string currentDir, string relativePath)
    {
        var normalized = relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        var fromCurrent = Path.GetFullPath(Path.Combine(currentDir, normalized));
        if (File.Exists(fromCurrent)) return fromCurrent;

        var fromRoot = Path.GetFullPath(Path.Combine(hudRoot, normalized));
        if (File.Exists(fromRoot)) return fromRoot;

        var fromUi = Path.GetFullPath(Path.Combine(hudRoot, "resource", "ui", normalized));
        if (File.Exists(fromUi)) return fromUi;

        return null;
    }

    public static List<VdfDiagnostic> LintUiDocument(string hudRoot, VdfDocument doc, SchemeIndex scheme)
    {
        var list = new List<VdfDiagnostic>(doc.Diagnostics);
        var currentDir = Path.GetDirectoryName(doc.FilePath) ?? hudRoot;

        foreach (var dir in doc.Directives)
        {
            if (dir.Directive.Equals("#base", StringComparison.OrdinalIgnoreCase))
            {
                if (ResolveBasePath(hudRoot, currentDir, dir.Path) == null)
                {
                    list.Add(new VdfDiagnostic(
                        doc.FilePath, dir.Line, dir.Column,
                        VdfDiagnosticSeverity.Info,
                        $"#base '{dir.Path}' apunta a un archivo base de TF2 (fuera del HUD custom).",
                        "HUD001"));
                }
            }
        }

        var root = doc.PrimarySection;
        if (root == null) return list;

        // Collect all sibling names inside root (and base files if present) for pin_to_sibling checks
        var siblingNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        CollectSectionNames(hudRoot, doc, siblingNames, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        LintSectionRecursive(root, doc.FilePath, scheme, siblingNames, list);

        var kf = root.FindSectionRecursive("HudDeathNotice");
        if (kf != null)
        {
            var xp = (kf.GetValue("xpos") ?? string.Empty).Trim();
            if (xp.StartsWith("r", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(xp[1..], out int rVal) && rVal > 1250)
            {
                list.Add(new VdfDiagnostic(
                    doc.FilePath, kf.Line, kf.Column,
                    VdfDiagnosticSeverity.Error,
                    $"Killfeed (HudDeathNotice) tiene xpos='{xp}', fuera de la pantalla en TF2.",
                    "HUD004"));
            }
        }
        return list;
    }

    private static void CollectSectionNames(string hudRoot, VdfDocument doc, HashSet<string> names, HashSet<string> visited)
    {
        if (!visited.Add(doc.FilePath)) return;
        var currentDir = Path.GetDirectoryName(doc.FilePath) ?? hudRoot;

        foreach (var dir in doc.Directives)
        {
            if (!dir.Directive.Equals("#base", StringComparison.OrdinalIgnoreCase)) continue;
            var basePath = ResolveBasePath(hudRoot, currentDir, dir.Path);
            if (basePath != null)
            {
                var baseDoc = VdfParser.ParseFile(basePath);
                CollectSectionNames(hudRoot, baseDoc, names, visited);
            }
        }

        if (doc.PrimarySection == null) return;
        foreach (var sec in doc.PrimarySection.Sections)
        {
            names.Add(sec.Key);
            var fn = sec.GetValue("fieldName");
            if (!string.IsNullOrWhiteSpace(fn)) names.Add(fn);
        }
    }

    private static void LintSectionRecursive(
        VdfSectionNode section,
        string filePath,
        SchemeIndex scheme,
        HashSet<string> siblingNames,
        List<VdfDiagnostic> list)
    {
        foreach (var prop in section.Properties)
        {
            if (ColorPropertyKeys.Contains(prop.Key, StringComparer.OrdinalIgnoreCase))
            {
                var v = prop.Value.Trim();
                if (!string.IsNullOrEmpty(v) &&
                    !TryParseRgba(v, out _, out _, out _, out _) &&
                    !scheme.Colors.ContainsKey(v) &&
                    !BuiltInSourceColors.Contains(v))
                {
                    list.Add(new VdfDiagnostic(
                        filePath, prop.Line, prop.Column,
                        VdfDiagnosticSeverity.Warning,
                        $"Token de color desconocido: '{v}'.",
                        "HUD002"));
                }
            }
            else if (prop.Key.Equals("font", StringComparison.OrdinalIgnoreCase) ||
                     prop.Key.Equals("textFont", StringComparison.OrdinalIgnoreCase))
            {
                var f = prop.Value.Trim();
                if (!string.IsNullOrEmpty(f) &&
                    !scheme.Fonts.ContainsKey(f) &&
                    !BuiltInSourceFonts.Contains(f))
                {
                    list.Add(new VdfDiagnostic(
                        filePath, prop.Line, prop.Column,
                        VdfDiagnosticSeverity.Warning,
                        $"Fuente no encontrada en scheme: '{f}'.",
                        "HUD003"));
                }
            }
            else if (prop.Key.Equals("pin_to_sibling", StringComparison.OrdinalIgnoreCase))
            {
                var sib = prop.Value.Trim();
                if (!string.IsNullOrEmpty(sib) && !siblingNames.Contains(sib))
                {
                    list.Add(new VdfDiagnostic(
                        filePath, prop.Line, prop.Column,
                        VdfDiagnosticSeverity.Warning,
                        $"pin_to_sibling '{sib}' no existe en este panel ni en su #base.",
                        "HUD004"));
                }
            }
        }

        foreach (var child in section.Sections)
            LintSectionRecursive(child, filePath, scheme, siblingNames, list);
    }

    public static bool TryParseRgba(string value, out byte r, out byte g, out byte b, out byte a)
    {
        r = g = b = 0;
        a = 255;
        var parts = value.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3 || parts.Length > 4) return false;
        if (!byte.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out r)) return false;
        if (!byte.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out g)) return false;
        if (!byte.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out b)) return false;
        if (parts.Length == 4 && !byte.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out a))
            return false;
        return true;
    }

    public static string FormatRgba(byte r, byte g, byte b, byte a) => $"{r} {g} {b} {a}";
}
