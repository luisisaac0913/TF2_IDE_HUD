using System.Text.Json;
using Tf2HudIde.Core.Scheme;
using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.Core.Presets;

public enum HudColorPaletteKind
{
    Tf2Classic,
    EsportsHighContrast,
    CyberNeon,
    DarkMinimal,
    CleanPastel
}

public sealed record HudPaletteInfo(
    HudColorPaletteKind Kind,
    string Name,
    string AccentHex,
    IReadOnlyDictionary<string, string> ColorTokens
);

public sealed record HudThemeSnapshot(
    string FormatVersion,
    string Name,
    string? PrimaryFont,
    Dictionary<string, string> ColorTokens
);

/// <summary>
/// Manages one-click ToonHUD color palettes and lightweight JSON theme import/export
/// using lossless CST edits on <c>resource/clientscheme_colors.res</c>.
/// </summary>
public static class HudThemePresets
{
    private static readonly string[] ExportedTokenKeys =
    [
        "G_Highlight",
        "G_PanelBg",
        "G_OpaquePanelBg",
        "G_HealthValue",
        "G_Overheal",
        "G_LowHealthValue",
        "G_AmmoClipValue",
        "G_AmmoReserveValue",
        "G_LowAmmo",
        "G_Hit",
        "G_Heal",
        "G_Warning",
        "G_CenteredUberchargeBg",
        "G_Killfeed_Base",
        "G_Killfeed_Local",
        "G_CustomTargetID"
    ];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static IReadOnlyList<HudPaletteInfo> GetAllPalettes() =>
    [
        new(HudColorPaletteKind.Tf2Classic, "TF2 Clásico", "#9C3533", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["G_Highlight"] = "156 53 51 255",
            ["G_PanelBg"] = "40 40 40 200",
            ["G_OpaquePanelBg"] = "40 40 40 255",
            ["G_HealthValue"] = "255 255 255 255",
            ["G_Overheal"] = "127 224 74 255",
            ["G_LowHealthValue"] = "255 70 70 255",
            ["G_AmmoClipValue"] = "255 255 255 255",
            ["G_AmmoReserveValue"] = "220 220 220 255",
            ["G_LowAmmo"] = "255 60 60 255",
            ["G_Hit"] = "235 220 50 255",
            ["G_Heal"] = "127 224 74 255",
            ["G_Warning"] = "255 45 45 255",
            ["G_CenteredUberchargeBg"] = "0 0 0 110",
            ["G_Killfeed_Base"] = "0 0 0 120",
            ["G_Killfeed_Local"] = "235 235 235 240",
            ["G_CustomTargetID"] = "0 0 0 110"
        }),
        new(HudColorPaletteKind.EsportsHighContrast, "Esports Contraste", "#00D4FF", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["G_Highlight"] = "0 212 255 255",
            ["G_PanelBg"] = "14 18 24 215",
            ["G_OpaquePanelBg"] = "14 18 24 255",
            ["G_HealthValue"] = "255 255 255 255",
            ["G_Overheal"] = "56 239 125 255",
            ["G_LowHealthValue"] = "255 59 92 255",
            ["G_AmmoClipValue"] = "255 255 255 255",
            ["G_AmmoReserveValue"] = "0 212 255 255",
            ["G_LowAmmo"] = "255 85 0 255",
            ["G_Hit"] = "255 214 0 255",
            ["G_Heal"] = "56 239 125 255",
            ["G_Warning"] = "255 59 92 255",
            ["G_CenteredUberchargeBg"] = "10 14 20 165",
            ["G_Killfeed_Base"] = "14 18 24 185",
            ["G_Killfeed_Local"] = "240 248 255 245",
            ["G_CustomTargetID"] = "14 18 24 175"
        }),
        new(HudColorPaletteKind.CyberNeon, "Cyber Neón", "#D946EF", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["G_Highlight"] = "217 70 239 255",
            ["G_PanelBg"] = "18 12 34 210",
            ["G_OpaquePanelBg"] = "18 12 34 255",
            ["G_HealthValue"] = "103 232 249 255",
            ["G_Overheal"] = "74 222 128 255",
            ["G_LowHealthValue"] = "251 113 133 255",
            ["G_AmmoClipValue"] = "240 171 252 255",
            ["G_AmmoReserveValue"] = "192 132 252 255",
            ["G_LowAmmo"] = "244 63 94 255",
            ["G_Hit"] = "250 204 21 255",
            ["G_Heal"] = "52 211 153 255",
            ["G_Warning"] = "244 63 94 255",
            ["G_CenteredUberchargeBg"] = "24 12 44 150",
            ["G_Killfeed_Base"] = "18 12 34 175",
            ["G_Killfeed_Local"] = "250 245 255 240",
            ["G_CustomTargetID"] = "18 12 34 160"
        }),
        new(HudColorPaletteKind.DarkMinimal, "Oscuro Minimal", "#64748B", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["G_Highlight"] = "100 116 139 255",
            ["G_PanelBg"] = "22 24 28 190",
            ["G_OpaquePanelBg"] = "22 24 28 255",
            ["G_HealthValue"] = "241 245 249 255",
            ["G_Overheal"] = "167 243 208 255",
            ["G_LowHealthValue"] = "248 113 113 255",
            ["G_AmmoClipValue"] = "241 245 249 255",
            ["G_AmmoReserveValue"] = "148 163 184 255",
            ["G_LowAmmo"] = "239 68 68 255",
            ["G_Hit"] = "253 224 71 255",
            ["G_Heal"] = "134 239 172 255",
            ["G_Warning"] = "239 68 68 255",
            ["G_CenteredUberchargeBg"] = "15 17 21 120",
            ["G_Killfeed_Base"] = "15 17 21 150",
            ["G_Killfeed_Local"] = "226 232 240 235",
            ["G_CustomTargetID"] = "15 17 21 130"
        }),
        new(HudColorPaletteKind.CleanPastel, "Pastel Limpio", "#60A5FA", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["G_Highlight"] = "96 165 250 255",
            ["G_PanelBg"] = "38 42 56 185",
            ["G_OpaquePanelBg"] = "38 42 56 245",
            ["G_HealthValue"] = "254 249 239 255",
            ["G_Overheal"] = "167 243 208 255",
            ["G_LowHealthValue"] = "253 164 175 255",
            ["G_AmmoClipValue"] = "191 219 254 255",
            ["G_AmmoReserveValue"] = "221 214 254 255",
            ["G_LowAmmo"] = "251 113 133 255",
            ["G_Hit"] = "253 230 138 255",
            ["G_Heal"] = "167 243 208 255",
            ["G_Warning"] = "251 113 133 255",
            ["G_CenteredUberchargeBg"] = "30 34 46 130",
            ["G_Killfeed_Base"] = "30 34 46 155",
            ["G_Killfeed_Local"] = "248 250 252 240",
            ["G_CustomTargetID"] = "30 34 46 140"
        })
    ];

    public static string ApplyColorPalette(string projectRoot, HudColorPaletteKind kind)
    {
        var palette = GetAllPalettes().FirstOrDefault(p => p.Kind == kind)
            ?? throw new ArgumentOutOfRangeException(nameof(kind));

        int updated = ApplyColorTokens(projectRoot, palette.ColorTokens);
        return $"Paleta '{palette.Name}' aplicada ({updated} tokens actualizados)";
    }

    public static int ApplyColorTokens(string projectRoot, IReadOnlyDictionary<string, string> tokens)
    {
        var colorsPath = Path.Combine(projectRoot, "resource", "clientscheme_colors.res");
        if (!File.Exists(colorsPath)) return 0;

        int updated = UpdateColorFile(colorsPath, tokens, addIfMissing: true);

        // Sync existing matching G_* tokens in companion scheme files (e.g. sourcescheme.res / chatscheme.res)
        foreach (var extra in new[] { "resource/sourcescheme.res", "resource/chatscheme.res" })
        {
            var extraPath = Path.Combine(projectRoot, extra.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(extraPath))
                UpdateColorFile(extraPath, tokens, addIfMissing: false);
        }

        return updated;
    }

    private static int UpdateColorFile(string filePath, IReadOnlyDictionary<string, string> tokens, bool addIfMissing)
    {
        var doc = VdfParser.ParseFile(filePath);
        var colorsSection = doc.PrimarySection?.FindSection("Colors");
        if (colorsSection == null) return 0;

        int updated = 0;
        foreach (var (key, rgba) in tokens)
        {
            if (!SchemeIndexer.TryParseRgba(rgba, out _, out _, out _, out _))
                continue;

            var prop = colorsSection.GetProperty(key);
            if (prop != null)
            {
                prop.UpdateValue(rgba);
                updated++;
            }
            else if (addIfMissing)
            {
                colorsSection.SetOrAddProperty(key, rgba);
                updated++;
            }
        }

        if (updated > 0)
            File.WriteAllText(filePath, doc.ToText());

        return updated;
    }

    public static string ExportThemeJson(string projectRoot, string outputJsonPath, string? themeName = null)
    {
        var scheme = SchemeIndexer.Build(projectRoot);
        var colors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var key in ExportedTokenKeys)
        {
            if (scheme.Colors.TryGetValue(key, out var def))
                colors[key] = def.RawValue;
        }

        var primaryFont = HudFontService.GetCurrentPrimaryFont(projectRoot);
        var name = string.IsNullOrWhiteSpace(themeName)
            ? Path.GetFileNameWithoutExtension(outputJsonPath)
            : themeName;

        var snapshot = new HudThemeSnapshot("tf2-hud-theme/v1", name, primaryFont, colors);
        var dir = Path.GetDirectoryName(outputJsonPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        File.WriteAllText(outputJsonPath, JsonSerializer.Serialize(snapshot, JsonOptions));
        return $"Tema '{name}' exportado en {Path.GetFileName(outputJsonPath)}";
    }

    public static string ImportThemeJson(string projectRoot, string inputJsonPath)
    {
        if (!File.Exists(inputJsonPath))
            throw new FileNotFoundException("Archivo de tema .json no encontrado.", inputJsonPath);

        var snapshot = JsonSerializer.Deserialize<HudThemeSnapshot>(File.ReadAllText(inputJsonPath), JsonOptions)
            ?? throw new InvalidDataException("El archivo .json no tiene un formato de tema válido.");

        int updatedColors = snapshot.ColorTokens != null
            ? ApplyColorTokens(projectRoot, snapshot.ColorTokens)
            : 0;

        int updatedFonts = 0;
        if (!string.IsNullOrWhiteSpace(snapshot.PrimaryFont))
            updatedFonts = HudFontService.SetPrimaryHudFont(projectRoot, snapshot.PrimaryFont);

        return $"Tema '{snapshot.Name}' importado ({updatedColors} colores, {updatedFonts} definiciones de fuente)";
    }
}
