using System.Globalization;
using Tf2HudIde.Core.Layout;
using Tf2HudIde.Core.Scheme;

namespace Tf2HudIde.Core.Presets;

public sealed record PropertyIntersectionResult(
    int SelectionCount,
    bool HasSelection,
    bool CanEditPosition,
    bool CanEditSize,
    bool CanEditVisibility,
    bool CanEditFgColor,
    bool CanEditBgColor,
    bool CanEditText,
    bool CanEditFont,
    bool CanDuplicate,
    bool CanDeleteCustom,
    bool? SharedVisible,
    string WidthDisplay,
    string HeightDisplay,
    string FgColorDisplay,
    string BgColorDisplay,
    string LabelTextDisplay,
    string FontDisplay
);

/// <summary>
/// Implements Visual Studio Form Designer-style property intersection:
/// when multiple controls are selected, exposes only properties supported by EVERY control in the set
/// and indicates mixed values cleanly.
/// </summary>
public static class PropertyIntersectionService
{
    public static PropertyIntersectionResult Compute(IReadOnlyList<SolvedControlBox> boxes, SchemeIndex? scheme = null)
    {
        if (boxes == null || boxes.Count == 0)
        {
            return new PropertyIntersectionResult(
                0, false, false, false, false, false, false, false, false, false, false,
                null, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
        }

        static bool IsTextControl(SolvedControlBox b) =>
            b.ControlName.Contains("Label", StringComparison.OrdinalIgnoreCase) ||
            b.ControlName.Contains("Button", StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrWhiteSpace(b.LabelText) ||
            b.SectionKey.StartsWith("CustomLabel_", StringComparison.OrdinalIgnoreCase);

        static bool IsNonForegroundPanel(SolvedControlBox b) =>
            (b.ControlName.Contains("Image", StringComparison.OrdinalIgnoreCase) ||
             b.ControlName.Equals("EditablePanel", StringComparison.OrdinalIgnoreCase)) &&
            !b.ControlName.Contains("Button", StringComparison.OrdinalIgnoreCase) &&
            string.IsNullOrWhiteSpace(b.LabelText) &&
            string.IsNullOrWhiteSpace(b.FgColorRaw);

        bool allTextCapable = boxes.All(IsTextControl);
        bool anyCustom = boxes.All(b => HudCustomElementsService.IsCustomElementKey(b.SectionKey));
        bool single = boxes.Count == 1;
        bool allSupportFg = boxes.All(b => !IsNonForegroundPanel(b));

        // Shared Visible
        bool firstVis = boxes[0].Visible;
        bool? sharedVisible = boxes.All(b => b.Visible == firstVis) ? firstVis : null;

        string SharedMetric(Func<SolvedControlBox, double> selector)
        {
            double first = Math.Round(selector(boxes[0]));
            return boxes.All(b => Math.Abs(Math.Round(selector(b)) - first) < 0.5)
                ? first.ToString(CultureInfo.InvariantCulture)
                : "(Varios valores)";
        }

        string SharedText(Func<SolvedControlBox, string?> selector)
        {
            var first = selector(boxes[0]) ?? string.Empty;
            return boxes.All(b => string.Equals(selector(b) ?? string.Empty, first, StringComparison.OrdinalIgnoreCase))
                ? first
                : string.Empty;
        }

        return new PropertyIntersectionResult(
            boxes.Count,
            true,
            CanEditPosition: true,
            CanEditSize: true,
            CanEditVisibility: true,
            CanEditFgColor: allSupportFg,
            CanEditBgColor: true,
            CanEditText: allTextCapable,
            CanEditFont: allTextCapable,
            CanDuplicate: single && anyCustom,
            CanDeleteCustom: anyCustom,
            SharedVisible: sharedVisible,
            WidthDisplay: SharedMetric(b => b.Width),
            HeightDisplay: SharedMetric(b => b.Height),
            FgColorDisplay: SharedText(b => ResolveRawColor(b.FgColorRaw, scheme)),
            BgColorDisplay: SharedText(b => ResolveRawColor(b.FillColorRaw ?? b.BgColorRaw, scheme)),
            LabelTextDisplay: allTextCapable ? SharedText(b => b.LabelText) : string.Empty,
            FontDisplay: allTextCapable ? SharedText(b => b.FontName) : string.Empty);
    }

    private static string? ResolveRawColor(string? raw, SchemeIndex? scheme)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (scheme != null && scheme.Colors.TryGetValue(raw.Trim(), out var c))
            return $"{c.R} {c.G} {c.B} {c.A}";
        return raw.Trim();
    }
}
