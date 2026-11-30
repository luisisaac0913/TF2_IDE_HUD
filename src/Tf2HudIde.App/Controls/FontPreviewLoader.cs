using System.IO;
using System.Windows.Media;
using Tf2HudIde.Core.Layout;

namespace Tf2HudIde.App.Controls;

public enum HudMockState
{
    Normal,
    LowHealth,
    Overheal,
    UberReady
}

public sealed class FontPreviewLoader
{
    private readonly Dictionary<string, FontFamily> _customFamilies = new(StringComparer.OrdinalIgnoreCase);

    public static string? ExtractTtfFamilyName(string ttfPath)
    {
        try
        {
            var glyph = new GlyphTypeface(new Uri(ttfPath, UriKind.Absolute));
            return glyph.FamilyNames.Values.FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    public void LoadFromProject(string projectRoot)
    {
        _customFamilies.Clear();
        var fontsDir = Path.Combine(projectRoot, "resource", "fonts");
        if (!Directory.Exists(fontsDir)) return;

        foreach (var ttfPath in Directory.GetFiles(fontsDir, "*.ttf"))
        {
            try
            {
                var glyph = new GlyphTypeface(new Uri(ttfPath, UriKind.Absolute));
                var familyName = glyph.FamilyNames.Values.FirstOrDefault() ?? Path.GetFileNameWithoutExtension(ttfPath);
                var uriBase = new Uri(fontsDir.TrimEnd('\\', '/') + "/", UriKind.Absolute);
                var ff = new FontFamily(uriBase, $"./#{familyName}");
                _customFamilies[familyName] = ff;
                _customFamilies[Path.GetFileNameWithoutExtension(ttfPath)] = ff;
            }
            catch
            {
                // Ignore malformed font files gracefully
            }
        }
    }

    public FontFamily ResolveFontFamily(string? schemeFontFamilyName)
    {
        if (!string.IsNullOrWhiteSpace(schemeFontFamilyName))
        {
            if (_customFamilies.TryGetValue(schemeFontFamilyName.Trim(), out var ff))
                return ff;
            return new FontFamily(schemeFontFamilyName.Trim());
        }
        return new FontFamily("Segoe UI Variable Text, Segoe UI");
    }

    public static string GetMockDisplayText(SolvedControlBox box, HudMockState state = HudMockState.Normal)
    {
        var label = box.LabelText ?? string.Empty;
        var key = box.FieldName;

        if (key.Equals("HudDeathNotice", StringComparison.OrdinalIgnoreCase))
            return "Scout  ✦  Medic";
        if (key.Contains("DamageAccountValue", StringComparison.OrdinalIgnoreCase))
            return "-98";
        if (label.Contains("%Health%", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("HealthValue", StringComparison.OrdinalIgnoreCase))
        {
            return state switch
            {
                HudMockState.LowHealth => "35",
                HudMockState.Overheal => "185",
                _ => "125"
            };
        }
        if (label.Contains("%AmmoInReserve%", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("AmmoInReserve", StringComparison.OrdinalIgnoreCase))
            return state == HudMockState.LowHealth ? "4" : "24";
        if (label.Contains("%Ammo%", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("AmmoInClip", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("AmmoNoClip", StringComparison.OrdinalIgnoreCase))
            return state == HudMockState.LowHealth ? "1" : "4";
        if (label.Contains("%Charge%", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("ChargeLabel", StringComparison.OrdinalIgnoreCase))
            return state == HudMockState.UberReady ? "100%" : "68%";
        if (label.Contains("%targetname%", StringComparison.OrdinalIgnoreCase))
            return "Medic";
        if (label.Contains("%targetdata%", StringComparison.OrdinalIgnoreCase))
            return "150 HP · Über 84%";
        if (label.Contains("%Metal%", StringComparison.OrdinalIgnoreCase))
            return "200";
        if (label.Contains("%Time%", StringComparison.OrdinalIgnoreCase))
            return "04:32";

        if (!string.IsNullOrWhiteSpace(label) && !label.StartsWith('#') && !label.StartsWith('%'))
            return label;
        if (label.StartsWith('#'))
            return label.TrimStart('#').Replace("TF_", string.Empty).Replace("GameUI_", string.Empty);
        return box.FieldName;
    }
}
