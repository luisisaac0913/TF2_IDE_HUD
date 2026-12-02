using System.Globalization;
using Tf2HudIde.Core.Layout;
using Tf2HudIde.Core.Scheme;
using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.Core.Presets;

public sealed record HudMasterPalette(
    string AccentRgba,
    string NormalTextRgba,
    string AlertRgba,
    string HealRgba
);

/// <summary>
/// Powers the Zero-Code Basic Designer by unifying companion VGUI controls (e.g., Shadow/BG) into
/// single logical canvas blocks and translating 4 human-friendly Master Colors into ToonHUD G_* tokens.
/// </summary>
public static class HudUnifiedBlocksService
{
    public static List<SolvedControlBox> FilterUnifiedBasicBlocks(IReadOnlyList<SolvedControlBox> boxes, double aspectRatio = 16.0 / 9.0)
    {
        double vw = VguiLayoutSolver.GetVirtualWidth(aspectRatio);
        var result = new List<SolvedControlBox>(boxes.Count);
        var primaryNames = boxes
            .Where(b => !HudControlGrouping.IsShadowOrBgKey(b.SectionKey))
            .Select(b => b.SectionKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var box in boxes)
        {
            if (box.SectionKey.Equals("RecIndicator", StringComparison.OrdinalIgnoreCase))
                continue;

            bool isContainer = box.Width >= vw * 0.9 && box.Height >= 440;
            if (isContainer)
                continue;

            if (HudControlGrouping.IsShadowOrBgKey(box.SectionKey))
            {
                // Hide redundant shadow/BG wrappers when their primary logical block is present
                var suffixes = new[] { "BonusImageBG", "BonusImage", "Shadow", "BG", "ImageBG" };
                bool hasPrimary = false;
                foreach (var suf in suffixes)
                {
                    if (!box.SectionKey.EndsWith(suf, StringComparison.OrdinalIgnoreCase)) continue;
                    var stem = box.SectionKey[..^suf.Length];
                    if (primaryNames.Contains(stem) || primaryNames.Contains("G_" + stem))
                    {
                        hasPrimary = true;
                        break;
                    }
                }
                if (hasPrimary)
                    continue;
            }

            result.Add(box);
        }

        return result;
    }

    public static HudMasterPalette ReadMasterColors(string projectRoot)
    {
        var scheme = SchemeIndexer.Build(projectRoot);
        string ReadOrDefault(string fallback, params string[] keys)
        {
            foreach (var k in keys)
            {
                if (scheme.Colors.TryGetValue(k, out var c))
                    return $"{c.R} {c.G} {c.B} {c.A}";
            }
            return fallback;
        }

        return new HudMasterPalette(
            ReadOrDefault("28 176 246 255", "G_Uber", "G_Highlight", "G_MainMenuButtonHover"),
            ReadOrDefault("255 255 255 255", "G_HealthValue", "G_AmmoInClip", "G_White"),
            ReadOrDefault("255 75 75 255", "G_LowHealthValue", "G_LowAmmo", "G_DmgRed"),
            ReadOrDefault("88 204 2 255", "G_Overheal", "G_Heal"));
    }

    public static void ApplyMasterColors(string projectRoot, HudMasterPalette palette)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["G_Uber"] = palette.AccentRgba,
            ["G_Highlight"] = palette.AccentRgba,
            ["G_MainMenuButtonHover"] = palette.AccentRgba,
            ["G_HealthValue"] = palette.NormalTextRgba,
            ["G_AmmoInClip"] = palette.NormalTextRgba,
            ["G_AmmoInReserve"] = palette.NormalTextRgba,
            ["G_LowHealthValue"] = palette.AlertRgba,
            ["G_LowAmmo"] = palette.AlertRgba,
            ["G_DmgRed"] = palette.AlertRgba,
            ["G_Overheal"] = palette.HealRgba,
            ["G_Heal"] = palette.HealRgba
        };

        HudThemePresets.ApplyColorTokens(projectRoot, map);
    }

    public static bool ApplyUnifiedVisibility(string filePath, string sectionKey, bool visible, bool minmode = false)
    {
        if (!File.Exists(filePath)) return false;
        var doc = VdfParser.ParseFile(filePath);
        var root = doc.PrimarySection;
        if (root == null) return false;

        string visVal = visible ? "1" : "0";
        bool updated = false;
        foreach (var k in HudControlGrouping.FindLinkedGroupKeys(root, sectionKey))
        {
            var sec = root.FindSectionRecursive(k);
            if (sec == null) continue;
            updated = true;

            if (minmode || sec.FindProperties("visible_minmode").Any())
                sec.SetOrAddProperty("visible_minmode", visVal);
            sec.SetOrAddProperty("visible", visVal);
            if (sec.FindProperties("enabled").Any() || visible)
                sec.SetOrAddProperty("enabled", visVal);

            // DamageAccountValue is invisible in base ToonHUD (TF2 toggles it on damage), so Alpha marks user visibility
            if (k.Equals("DamageAccountValue", StringComparison.OrdinalIgnoreCase) ||
                (visible && string.Equals(sec.GetValue("Alpha"), "0", StringComparison.Ordinal)))
            {
                sec.SetOrAddProperty("Alpha", visible ? "255" : "0");
            }
        }

        if (updated)
            File.WriteAllText(filePath, doc.ToText());
        return updated;
    }

    public static string NormalizeRgbaOrFallback(string? raw, string fallback = "255 255 255 255")
    {
        if (!string.IsNullOrWhiteSpace(raw) && SchemeIndexer.TryParseRgba(raw, out byte r, out byte g, out byte b, out byte a))
            return string.Create(CultureInfo.InvariantCulture, $"{r} {g} {b} {a}");
        return fallback;
    }

    public static bool RepairOffscreenKillfeedIfBroken(string hudRoot, double aspectRatio = 16.0 / 9.0)
    {
        var layoutPath = Path.Combine(hudRoot, "scripts", "hudlayout.res");
        if (!File.Exists(layoutPath)) return false;

        var doc = VdfParser.ParseFile(layoutPath);
        var kf = doc.PrimarySection?.FindSectionRecursive("HudDeathNotice");
        if (kf == null) return false;

        double vw = VguiLayoutSolver.GetVirtualWidth(aspectRatio);
        double w = VguiLayoutSolver.ResolveAxisSize(kf.GetValue("wide"), vw, 628);
        double x = VguiLayoutSolver.ResolveAxisPos(kf.GetValue("xpos"), vw, w, vw - 640);
        double y = VguiLayoutSolver.ResolveAxisPos(kf.GetValue("ypos"), VguiLayoutSolver.VirtualHeight, 468, 12);

        if (x + w < 40 || x > vw - 40 || y < -20 || y > VguiLayoutSolver.VirtualHeight - 20)
        {
            var xp = kf.GetProperty("xpos");
            var yp = kf.GetProperty("ypos");
            kf.SetOrAddProperty("xpos", "r640", xp?.Condition);
            kf.SetOrAddProperty("ypos", "12", yp?.Condition);
            File.WriteAllText(layoutPath, doc.ToText());
            return true;
        }
        return false;
    }
}
