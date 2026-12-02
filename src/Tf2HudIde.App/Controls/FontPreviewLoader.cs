using System.IO;
using System.Windows.Media;
using Tf2HudIde.Core.Layout;
using Tf2HudIde.Core.Scheme;

namespace Tf2HudIde.App.Controls;

public enum HudMockState
{
    Normal,
    LowHealth,
    Overheal,
    UberReady
}

public enum HudTeamPreview
{
    Red,
    Blue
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

    public void LoadFromProject(string projectRoot, string? tf2Dir = null)
    {
        _customFamilies.Clear();
        RegisterTtfFolder(Path.Combine(projectRoot, "resource", "fonts"));
        RegisterTtfFolder(Path.Combine(projectRoot, "resource"));

        if (!string.IsNullOrWhiteSpace(tf2Dir))
            RegisterTtfFolder(Path.Combine(tf2Dir, "resource"));
    }

    private void RegisterTtfFolder(string folder)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var ttfPath in Directory.GetFiles(folder, "*.ttf"))
        {
            try
            {
                var glyph = new GlyphTypeface(new Uri(ttfPath, UriKind.Absolute));
                var familyName = glyph.FamilyNames.Values.FirstOrDefault() ?? Path.GetFileNameWithoutExtension(ttfPath);
                var uriBase = new Uri(folder.TrimEnd('\\', '/') + "/", UriKind.Absolute);
                var ff = new FontFamily(uriBase, $"./#{familyName}");
                _customFamilies.TryAdd(familyName, ff);
                _customFamilies.TryAdd(Path.GetFileNameWithoutExtension(ttfPath), ff);

                // Register space/no-space aliases (e.g. "TF2Build" -> "TF2 Build")
                var compact = familyName.Replace(" ", string.Empty, StringComparison.Ordinal);
                _customFamilies.TryAdd(compact, ff);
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
            var trimmed = schemeFontFamilyName.Trim();
            if (_customFamilies.TryGetValue(trimmed, out var ff))
                return ff;

            var compact = trimmed.Replace(" ", string.Empty, StringComparison.Ordinal);
            if (_customFamilies.TryGetValue(compact, out var ffCompact))
                return ffCompact;

            return new FontFamily(trimmed);
        }
        return new FontFamily("Segoe UI Variable Text, Segoe UI");
    }

    public static string GetMockDisplayText(
        SolvedControlBox box,
        HudMockState state = HudMockState.Normal,
        HudTeamPreview team = HudTeamPreview.Red)
    {
        var label = box.LabelText ?? string.Empty;
        var key = box.FieldName;

        if (key.Equals("HudDeathNotice", StringComparison.OrdinalIgnoreCase))
            return "Scout  ✦  Medic";
        if (key.Contains("ItemEffectMeterLabel", StringComparison.OrdinalIgnoreCase) &&
            (string.IsNullOrWhiteSpace(label) || label.StartsWith('#')))
        {
            return label.StartsWith('#')
                ? (Tf2LocalizationTokens.Resolve(label) ?? "CLOAK")
                : "CLOAK";
        }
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
            return team == HudTeamPreview.Red ? "Medic (RED)" : "Medic (BLU)";
        if (label.Contains("%targetdata%", StringComparison.OrdinalIgnoreCase))
            return "150 HP · Über 84%";
        if (label.Contains("%blueteamname%", StringComparison.OrdinalIgnoreCase))
            return "BLU";
        if (label.Contains("%redteamname%", StringComparison.OrdinalIgnoreCase))
            return "RED";
        if (label.Contains("%blueteamscore%", StringComparison.OrdinalIgnoreCase))
            return "2";
        if (label.Contains("%redteamscore%", StringComparison.OrdinalIgnoreCase))
            return "3";
        if (label.Contains("%server%", StringComparison.OrdinalIgnoreCase))
            return "cp_badlands · 24/24";
        if (label.Contains("%Metal%", StringComparison.OrdinalIgnoreCase))
            return "200";
        if (label.Contains("%Time%", StringComparison.OrdinalIgnoreCase))
            return "04:32";

        if (!string.IsNullOrWhiteSpace(label) && !label.StartsWith('#') && !label.StartsWith('%'))
            return label;
        if (label.StartsWith('#'))
            return Tf2LocalizationTokens.Resolve(label) ?? label;
        if (box.ControlName.Contains("ImageButton", StringComparison.OrdinalIgnoreCase))
            return Tf2LocalizationTokens.Resolve("#GameMenu_" + box.FieldName.Replace("Button", string.Empty, StringComparison.OrdinalIgnoreCase))
                   ?? box.FieldName;
        return box.FieldName;
    }
}
