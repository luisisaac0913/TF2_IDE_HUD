using Tf2HudIde.Core.Layout;
using Tf2HudIde.Core.Presets;
using Tf2HudIde.Core.Scheme;
using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.Core.Ai;

public sealed record AiExecutionResult(
    int AppliedCount,
    IReadOnlyList<string> TouchedRelativeFiles,
    IReadOnlyList<string> SummaryLogs
);

/// <summary>
/// Safely applies structured AI HUD actions inside the active project root using lossless CST edits.
/// </summary>
public static class AiHudActionExecutor
{
    public static AiExecutionResult ExecuteActions(
        string projectRoot,
        IReadOnlyList<AiProposedAction> actions,
        double aspectRatio = 16.0 / 9.0,
        bool minmode = false)
    {
        var canonicalRoot = Path.GetFullPath(projectRoot);
        if (!canonicalRoot.EndsWith(Path.DirectorySeparatorChar))
            canonicalRoot += Path.DirectorySeparatorChar;

        double vw = VguiLayoutSolver.GetVirtualWidth(aspectRatio);
        double vh = VguiLayoutSolver.VirtualHeight;

        int applied = 0;
        var touched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var logs = new List<string>();

        foreach (var action in actions)
        {
            switch (action.Type.Trim().ToLowerInvariant())
            {
                case "set_color_token":
                {
                    if (string.IsNullOrWhiteSpace(action.ColorToken) || string.IsNullOrWhiteSpace(action.Rgba))
                        break;
                    var count = HudThemePresets.ApplyColorTokens(projectRoot, new Dictionary<string, string>
                    {
                        [action.ColorToken.Trim()] = action.Rgba.Trim()
                    });
                    if (count > 0)
                    {
                        applied++;
                        touched.Add("resource/clientscheme_colors.res");
                        logs.Add($"Color {action.ColorToken} -> {action.Rgba}");
                    }
                    break;
                }

                case "set_primary_font":
                {
                    if (string.IsNullOrWhiteSpace(action.FontFamily)) break;
                    int slots = HudFontService.SetPrimaryHudFont(projectRoot, action.FontFamily.Trim());
                    if (slots > 0)
                    {
                        applied++;
                        touched.Add("resource/clientscheme_fonts.res");
                        logs.Add($"Fuente primaria -> {action.FontFamily} ({slots} ranuras)");
                    }
                    break;
                }

                case "move_group":
                {
                    var rel = ResolveTargetRelativeFile(action.TargetFile, action.ControlKey);
                    var full = ResolveSafePath(canonicalRoot, rel);
                    if (full == null || !File.Exists(full) || string.IsNullOrWhiteSpace(action.ControlKey)) break;

                    var doc = VdfParser.ParseFile(full);
                    var root = doc.PrimarySection;
                    if (root == null) break;

                    if (action.DeltaX.HasValue || action.DeltaY.HasValue)
                    {
                        double dx = action.DeltaX ?? 0;
                        double dy = action.DeltaY ?? 0;
                        if (double.IsNaN(dx) || double.IsInfinity(dx) || double.IsNaN(dy) || double.IsInfinity(dy))
                            break;

                        HudControlGrouping.MoveControlGroup(
                            root,
                            action.ControlKey.Trim(),
                            dx,
                            dy,
                            vw,
                            vh,
                            minmode);
                    }
                    else if (!string.IsNullOrWhiteSpace(action.XPos) || !string.IsNullOrWhiteSpace(action.YPos))
                    {
                        var sec = root.FindSectionRecursive(action.ControlKey.Trim());
                        if (sec == null) break;
                        double w = VguiLayoutSolver.ResolveAxisSize(sec.GetValue("wide", minmode), vw, 60);
                        double h = VguiLayoutSolver.ResolveAxisSize(sec.GetValue("tall", minmode), vh, 24);
                        double curX = VguiLayoutSolver.ResolveAxisPos(sec.GetValue("xpos", minmode), vw, w, 0);
                        double curY = VguiLayoutSolver.ResolveAxisPos(sec.GetValue("ypos", minmode), vh, h, 0);
                        double targetX = string.IsNullOrWhiteSpace(action.XPos) ? curX : VguiLayoutSolver.ResolveAxisPos(action.XPos, vw, w, curX);
                        double targetY = string.IsNullOrWhiteSpace(action.YPos) ? curY : VguiLayoutSolver.ResolveAxisPos(action.YPos, vh, h, curY);

                        HudControlGrouping.MoveControlGroup(
                            root,
                            action.ControlKey.Trim(),
                            targetX - curX,
                            targetY - curY,
                            vw,
                            vh,
                            minmode);
                    }

                    File.WriteAllText(full, doc.ToText());
                    applied++;
                    touched.Add(rel);
                    logs.Add($"Movido grupo {action.ControlKey} en {Path.GetFileName(rel)}");
                    break;
                }

                case "scale_group":
                {
                    var rel = ResolveTargetRelativeFile(action.TargetFile, action.ControlKey);
                    var full = ResolveSafePath(canonicalRoot, rel);
                    if (full == null || !File.Exists(full) || string.IsNullOrWhiteSpace(action.ControlKey) ||
                        !action.ScaleRatio.HasValue ||
                        double.IsNaN(action.ScaleRatio.Value) ||
                        double.IsInfinity(action.ScaleRatio.Value) ||
                        action.ScaleRatio.Value <= 0.1)
                        break;

                    var doc = VdfParser.ParseFile(full);
                    var root = doc.PrimarySection;
                    if (root == null) break;

                    HudControlGrouping.ScaleControlGroupAndFont(
                        projectRoot,
                        root,
                        action.ControlKey.Trim(),
                        action.ScaleRatio.Value,
                        vw,
                        vh,
                        minmode);

                    File.WriteAllText(full, doc.ToText());
                    applied++;
                    touched.Add(rel);
                    touched.Add("resource/clientscheme_fonts.res");
                    logs.Add($"Escalado grupo {action.ControlKey} x{action.ScaleRatio.Value:0.00}");
                    break;
                }

                case "set_control_property":
                {
                    var rel = ResolveTargetRelativeFile(action.TargetFile, action.ControlKey);
                    var full = ResolveSafePath(canonicalRoot, rel);
                    if (full == null || !File.Exists(full) ||
                        string.IsNullOrWhiteSpace(action.ControlKey) ||
                        string.IsNullOrWhiteSpace(action.PropertyKey) ||
                        action.PropertyValue == null) break;

                    var doc = VdfParser.ParseFile(full);
                    var sec = doc.PrimarySection?.FindSectionRecursive(action.ControlKey.Trim());
                    if (sec == null) break;

                    var cleanKey = SanitizeVdfToken(action.PropertyKey);
                    var cleanVal = SanitizeVdfToken(action.PropertyValue);
                    if (string.IsNullOrWhiteSpace(cleanKey)) break;

                    var existingProp = sec.GetProperty(cleanKey, minmode);
                    sec.SetOrAddProperty(cleanKey, cleanVal, existingProp?.Condition);
                    File.WriteAllText(full, doc.ToText());
                    applied++;
                    touched.Add(rel);
                    logs.Add($"{action.ControlKey}.{cleanKey} = \"{cleanVal}\"");
                    break;
                }
            }
        }

        return new AiExecutionResult(applied, touched.ToList(), logs);
    }

    private static string ResolveTargetRelativeFile(string? targetFile, string? controlKey)
    {
        if (!string.IsNullOrWhiteSpace(targetFile))
            return targetFile.Trim().Replace('\\', '/');

        var k = controlKey ?? string.Empty;
        if (k.Contains("Health", StringComparison.OrdinalIgnoreCase)) return "resource/ui/hudplayerhealth.res";
        if (k.Contains("Ammo", StringComparison.OrdinalIgnoreCase)) return "resource/ui/hudammoweapons.res";
        if (k.Contains("Charge", StringComparison.OrdinalIgnoreCase)) return "resource/ui/hudmediccharge.res";
        if (k.Contains("Target", StringComparison.OrdinalIgnoreCase)) return "resource/ui/targetid.res";
        if (k.Contains("Damage", StringComparison.OrdinalIgnoreCase)) return "resource/ui/huddamageaccount.res";
        if (k.Contains("DeathNotice", StringComparison.OrdinalIgnoreCase) || k.Contains("Crosshair", StringComparison.OrdinalIgnoreCase))
            return "scripts/hudlayout.res";

        return "resource/ui/hudplayerhealth.res";
    }

    private static string SanitizeVdfToken(string raw) =>
        raw.Replace("\r", string.Empty)
           .Replace("\n", " ")
           .Replace("\"", string.Empty)
           .Replace("{", string.Empty)
           .Replace("}", string.Empty)
           .Trim();

    private static string? ResolveSafePath(string canonicalRootWithSep, string relativePath)
    {
        if (Path.IsPathRooted(relativePath)) return null;
        var combined = Path.GetFullPath(Path.Combine(canonicalRootWithSep, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        return combined.StartsWith(canonicalRootWithSep, StringComparison.OrdinalIgnoreCase) ? combined : null;
    }
}
