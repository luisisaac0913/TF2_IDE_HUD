using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Tf2HudIde.Core.Scheme;
using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.Core.Vdf;

public sealed record HudAnimFrameState(
    IReadOnlyDictionary<string, (byte R, byte G, byte B, byte A)> FgColorOverrides,
    IReadOnlyDictionary<string, (byte R, byte G, byte B, byte A)> BgColorOverrides,
    IReadOnlyDictionary<string, double> AlphaOverrides
);

/// <summary>
/// Evaluates <c>scripts/toonhudanimations.txt</c> keyframes at time <c>t</c> for live preview
/// and performs lossless in-place edits of animation colors and durations.
/// </summary>
public static class HudAnimationSimulator
{
    public static readonly (string EventName, string DisplayName)[] SupportedEvents =
    [
        ("HudHealthDyingPulse", "Vida Crítica (Pulso)"),
        ("HudHealthBonusPulse", "Overheal (Pulso)"),
        ("HudMedicChargedBlink", "Über 100% (Brillo)"),
        ("HudLowAmmoPulse", "Baja Munición"),
        ("Hitmarker", "Hitmarker")
    ];

    public static double GetEventPeriodSeconds(HudAnimationsDocument doc, string eventName)
    {
        var ev = doc.Events.FirstOrDefault(e => e.Name.Equals(eventName, StringComparison.OrdinalIgnoreCase));
        if (ev == null) return 1.0;

        double maxTime = 0.4;
        foreach (var cmd in ev.Commands)
        {
            if (cmd.IsBlankOrCommentOnly || cmd.IsCommentedTemplate) continue;
            if (cmd.CommandType.Equals("RunEvent", StringComparison.OrdinalIgnoreCase) && cmd.Delay > 0.05)
                maxTime = Math.Max(maxTime, cmd.Delay);
            else if (cmd.CommandType.Equals("Animate", StringComparison.OrdinalIgnoreCase))
                maxTime = Math.Max(maxTime, cmd.Delay + Math.Max(0.05, cmd.Duration));
        }
        return Math.Clamp(maxTime, 0.25, 6.0);
    }

    public static HudAnimFrameState Evaluate(
        HudAnimationsDocument doc,
        SchemeIndex? scheme,
        string eventName,
        double elapsedSeconds,
        (byte R, byte G, byte B, byte A)? previewColorOverride = null)
    {
        var fg = new Dictionary<string, (byte R, byte G, byte B, byte A)>(StringComparer.OrdinalIgnoreCase);
        var bg = new Dictionary<string, (byte R, byte G, byte B, byte A)>(StringComparer.OrdinalIgnoreCase);
        var alpha = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        var ev = doc.Events.FirstOrDefault(e => e.Name.Equals(eventName, StringComparison.OrdinalIgnoreCase));
        if (ev == null)
            return new HudAnimFrameState(fg, bg, alpha);

        double period = GetEventPeriodSeconds(doc, eventName);
        double t = period > 0 ? elapsedSeconds % period : elapsedSeconds;

        var animateCmds = ev.Commands
            .Where(c => !c.IsBlankOrCommentOnly && !c.IsCommentedTemplate &&
                        c.CommandType.Equals("Animate", StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c.Delay)
            .ToList();

        foreach (var cmd in animateCmds)
        {
            if (t < cmd.Delay) continue;
            double progress = cmd.Duration <= 0.001 ? 1.0 : Math.Clamp((t - cmd.Delay) / cmd.Duration, 0.0, 1.0);
            if (cmd.Interpolator.Equals("Accel", StringComparison.OrdinalIgnoreCase))
                progress *= progress;
            else if (cmd.Interpolator.Equals("Deaccel", StringComparison.OrdinalIgnoreCase))
                progress = 1.0 - Math.Pow(1.0 - progress, 2);

            var targetElement = NormalizeElementKey(cmd.Element);
            var prop = cmd.Property.ToLowerInvariant();

            if (prop is "fgcolor" or "fgcolor_override")
            {
                var targetColor = previewColorOverride.HasValue && IsHighlightKeyframe(cmd)
                    ? previewColorOverride.Value
                    : ResolveColorValue(cmd.TargetValue, scheme);

                if (targetColor.HasValue)
                {
                    if (!fg.TryGetValue(targetElement, out var startColor))
                        startColor = (255, 255, 255, 255);
                    fg[targetElement] = LerpColor(startColor, targetColor.Value, progress);
                }
            }
            else if (prop is "bgcolor" or "bgcolor_override" or "fillcolor")
            {
                var targetColor = ResolveColorValue(cmd.TargetValue, scheme);
                if (targetColor.HasValue)
                {
                    if (!bg.TryGetValue(targetElement, out var startColor))
                        startColor = (24, 24, 28, 200);
                    bg[targetElement] = LerpColor(startColor, targetColor.Value, progress);
                }
            }
            else if (prop == "alpha" &&
                     double.TryParse(cmd.TargetValue, NumberStyles.Float, CultureInfo.InvariantCulture, out double targetAlpha))
            {
                if (!alpha.TryGetValue(targetElement, out double startAlpha))
                    startAlpha = targetAlpha > 128 ? 50.0 : 255.0;
                alpha[targetElement] = Math.Clamp(startAlpha + (targetAlpha - startAlpha) * progress, 0.0, 255.0);
            }
        }

        // Alias G_PlayerStatusHealthValue -> PlayerStatusHealthValue & ChargeMeter -> ChargeLabel
        if (fg.TryGetValue("G_PlayerStatusHealthValue", out var hpCol))
            fg["PlayerStatusHealthValue"] = hpCol;
        if (bg.TryGetValue("G_PlayerStatusHealthValue", out var hpBg))
            bg["PlayerStatusHealthValue"] = hpBg;
        if (fg.TryGetValue("ChargeMeter", out var chargeCol))
        {
            fg["ChargeLabel"] = chargeCol;
            fg["ChargeLabelShadow"] = chargeCol;
        }

        return new HudAnimFrameState(fg, bg, alpha);
    }

    public static (string TargetValue, double TotalDuration) ReadPrimaryVisualSettings(
        HudAnimationsDocument doc,
        string eventName)
    {
        var ev = doc.Events.FirstOrDefault(e => e.Name.Equals(eventName, StringComparison.OrdinalIgnoreCase));
        if (ev == null) return ("255 80 80 255", 0.4);

        var firstHighlight = ev.Commands.FirstOrDefault(c =>
            !c.IsBlankOrCommentOnly && !c.IsCommentedTemplate &&
            c.CommandType.Equals("Animate", StringComparison.OrdinalIgnoreCase) &&
            c.Property.Contains("color", StringComparison.OrdinalIgnoreCase) &&
            IsHighlightKeyframe(c));
        var fallbackColor = ev.Commands.FirstOrDefault(c =>
            !c.IsBlankOrCommentOnly && !c.IsCommentedTemplate &&
            c.CommandType.Equals("Animate", StringComparison.OrdinalIgnoreCase) &&
            c.Property.Contains("color", StringComparison.OrdinalIgnoreCase));

        double period = GetEventPeriodSeconds(doc, eventName);
        return ((firstHighlight ?? fallbackColor)?.TargetValue ?? "255 255 255 255", Math.Round(period, 2));
    }

    /// <summary>
    /// Updates the highlight color and cycle duration inside <c>toonhudanimations.txt</c>
    /// while preserving all comments and formatting.
    /// </summary>
    public static bool UpdateEventColorAndSpeed(
        string animFilePath,
        string eventName,
        string? newTargetColorValue,
        double speedMultiplier)
    {
        if (!File.Exists(animFilePath)) return false;
        var doc = HudAnimationsParser.ParseFile(animFilePath);
        var ev = doc.Events.FirstOrDefault(e => e.Name.Equals(eventName, StringComparison.OrdinalIgnoreCase));
        if (ev == null) return false;

        double clampedScale = Math.Clamp(1.0 / Math.Max(0.25, speedMultiplier), 0.25, 4.0);
        bool changed = false;
        bool updatedColor = false;

        foreach (var cmd in ev.Commands)
        {
            if (cmd.IsBlankOrCommentOnly || cmd.IsCommentedTemplate) continue;

            if (!string.IsNullOrWhiteSpace(newTargetColorValue) &&
                !updatedColor &&
                cmd.CommandType.Equals("Animate", StringComparison.OrdinalIgnoreCase) &&
                cmd.Property.Contains("color", StringComparison.OrdinalIgnoreCase) &&
                IsHighlightKeyframe(cmd))
            {
                cmd.RawLine = ReplaceThirdQuotedToken(cmd.RawLine, newTargetColorValue.Trim());
                cmd.TargetValue = newTargetColorValue.Trim();
                updatedColor = true;
                changed = true;
            }

            if (Math.Abs(speedMultiplier - 1.0) > 0.01)
            {
                if (cmd.CommandType.Equals("Animate", StringComparison.OrdinalIgnoreCase) && (cmd.Duration > 0 || cmd.Delay > 0))
                {
                    double nextDelay = Math.Round(cmd.Delay * clampedScale, 2);
                    double nextDur = cmd.Duration > 0 ? Math.Max(0.05, Math.Round(cmd.Duration * clampedScale, 2)) : 0.0;
                    cmd.RawLine = RewriteTrailingNumbers(cmd.RawLine, nextDelay, nextDur);
                    cmd.Delay = nextDelay;
                    cmd.Duration = nextDur;
                    changed = true;
                }
                else if (cmd.CommandType.Equals("RunEvent", StringComparison.OrdinalIgnoreCase) && cmd.Delay > 0.05)
                {
                    double nextDelay = Math.Max(0.1, Math.Round(cmd.Delay * clampedScale, 2));
                    cmd.RawLine = RewriteSingleTrailingNumber(cmd.RawLine, nextDelay);
                    cmd.Delay = nextDelay;
                    changed = true;
                }
            }
        }

        if (!changed) return false;
        File.WriteAllText(animFilePath, doc.ToText());
        return true;
    }

    private static string NormalizeElementKey(string element) => element.Trim();

    private static bool IsHighlightKeyframe(HudAnimCommand cmd) =>
        !cmd.TargetValue.Equals("G_White", StringComparison.OrdinalIgnoreCase) &&
        !cmd.TargetValue.Equals("G_HealthValue", StringComparison.OrdinalIgnoreCase) &&
        !cmd.TargetValue.Equals("G_AmmoClipValue", StringComparison.OrdinalIgnoreCase) &&
        !cmd.TargetValue.Equals("G_AmmoReserveValue", StringComparison.OrdinalIgnoreCase);

    private static (byte R, byte G, byte B, byte A)? ResolveColorValue(string raw, SchemeIndex? scheme)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (SchemeIndexer.TryParseRgba(raw, out byte r, out byte g, out byte b, out byte a))
            return (r, g, b, a);
        if (scheme != null && scheme.Colors.TryGetValue(raw.Trim(), out var def))
            return (def.R, def.G, def.B, def.A);
        return null;
    }

    private static (byte R, byte G, byte B, byte A) LerpColor(
        (byte R, byte G, byte B, byte A) from,
        (byte R, byte G, byte B, byte A) to,
        double t)
    {
        return (
            (byte)Math.Clamp((int)Math.Round(from.R + (to.R - from.R) * t), 0, 255),
            (byte)Math.Clamp((int)Math.Round(from.G + (to.G - from.G) * t), 0, 255),
            (byte)Math.Clamp((int)Math.Round(from.B + (to.B - from.B) * t), 0, 255),
            (byte)Math.Clamp((int)Math.Round(from.A + (to.A - from.A) * t), 0, 255)
        );
    }

    private static string ReplaceThirdQuotedToken(string rawLine, string newValue)
    {
        var matches = Regex.Matches(rawLine, "\"([^\"]*)\"");
        if (matches.Count >= 1)
        {
            var m = matches[^1];
            return rawLine[..m.Index] + $"\"{newValue}\"" + rawLine[(m.Index + m.Length)..];
        }
        return rawLine;
    }

    private static string RewriteTrailingNumbers(string rawLine, double delay, double duration)
    {
        var ending = rawLine.EndsWith("\r\n") ? "\r\n" : rawLine.EndsWith("\n") ? "\n" : string.Empty;
        var core = rawLine.TrimEnd('\r', '\n');
        var m = Regex.Match(core, @"^(.+?\s)(\d+(?:\.\d+)?|\.\d+)\s+(\d+(?:\.\d+)?|\.\d+)(\s*(?://.*)?)$");
        if (!m.Success) return rawLine;

        return string.Create(CultureInfo.InvariantCulture,
            $"{m.Groups[1].Value}{delay:0.0#} {duration:0.0#}{m.Groups[4].Value}{ending}");
    }

    private static string RewriteSingleTrailingNumber(string rawLine, double delay)
    {
        var ending = rawLine.EndsWith("\r\n") ? "\r\n" : rawLine.EndsWith("\n") ? "\n" : string.Empty;
        var core = rawLine.TrimEnd('\r', '\n');
        var m = Regex.Match(core, @"^(.+?\s)(\d+(?:\.\d+)?|\.\d+)(\s*(?://.*)?)$");
        if (!m.Success) return rawLine;

        return string.Create(CultureInfo.InvariantCulture,
            $"{m.Groups[1].Value}{delay:0.0#}{m.Groups[3].Value}{ending}");
    }
}
