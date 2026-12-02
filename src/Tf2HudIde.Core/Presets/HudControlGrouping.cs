using System.Globalization;
using Tf2HudIde.Core.Layout;
using Tf2HudIde.Core.Scheme;
using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.Core.Presets;

public static class HudControlGrouping
{
    private static readonly Dictionary<string, string> FriendlyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["G_PlayerStatusHealthValue"] = "Número de Vida",
        ["PlayerStatusHealthValue"] = "Número de Vida",
        ["PlayerStatusHealthImage"] = "Cruz de Vida",
        ["PlayerStatusHealthImageBG"] = "Fondo Cruz de Vida",
        ["PlayerStatusMaxHealthValue"] = "Vida Máxima",
        ["AmmoInClip"] = "Munición (Cargador)",
        ["AmmoInReserve"] = "Munición (Reserva)",
        ["AmmoNoClip"] = "Munición (Única)",
        ["HudWeaponAmmoBG"] = "Fondo de Munición",
        ["ChargeLabel"] = "Porcentaje de Über",
        ["ChargeMeter"] = "Barra de Über",
        ["IndividualChargesLabel"] = "Cargas (Vaccinator)",
        ["Crosshair1"] = "Mira Principal",
        ["Crosshair2"] = "Mira Secundaria",
        ["Crosshair3"] = "Mira Terciaria",
        ["Hitmarker"] = "Hitmarker",
        ["TargetNameLabel"] = "Nombre del Objetivo",
        ["TargetDataLabel"] = "Datos del Objetivo",
        ["TargetIDBG"] = "Fondo TargetID",
        ["SpectatorGUIHealth"] = "Vida del Objetivo",
        ["DamageAccountValue"] = "Números de Daño",
        ["HudDeathNotice"] = "Killfeed (Bajas)",
        ["Background"] = "Fondo Menú Principal",
        ["ColorOverlay"] = "Tinte del Menú",
        ["G_MenuPanel"] = "Botones Menú Principal",
        ["G_FriendsPanel"] = "Panel de Amigos",
        ["G_Wall"] = "Barra Lateral del Menú",
        ["BackgroundFooter"] = "Barra Inferior (Footer)",
        ["TFLogoImage"] = "Logo TF2",
        ["TFCharacterImage"] = "Personaje 3D Menú",
        ["RankModelPanel"] = "Medalla de Rango",
        ["HudMatchStatus"] = "Panel Match Status",
        ["CountdownLabel"] = "Cuenta Regresiva",
        ["BlueTeamPanel"] = "Equipo BLU (Match)",
        ["RedTeamPanel"] = "Equipo RED (Match)",
        ["HudItemEffectMeter"] = "Medidor de Clase",
        ["ItemEffectMeter"] = "Barra del Medidor",
        ["ItemEffectMeterLabel"] = "Etiqueta del Medidor",
        ["FreezePanel"] = "Panel FreezeCam",
        ["FreezePanelBase"] = "Tarjeta FreezeCam",
        ["FreezeLabel"] = "Texto FreezeCam"
    };

    private static readonly string[] LinkSuffixes =
    [
        "Shadow",
        "BG",
        "ImageBG",
        "BonusImage",
        "BonusImageBG"
    ];

    public static string GetFriendlyName(string sectionKey, string? fallbackFieldName = null)
    {
        if (sectionKey.StartsWith("CustomBox_", StringComparison.OrdinalIgnoreCase)) return "Caja Decorativa";
        if (sectionKey.StartsWith("CustomLabel_", StringComparison.OrdinalIgnoreCase)) return "Texto Libre";
        if (sectionKey.StartsWith("CustomBar_", StringComparison.OrdinalIgnoreCase)) return "Barra de Color";
        if (sectionKey.StartsWith("CustomImage_", StringComparison.OrdinalIgnoreCase)) return "Imagen VTF";
        if (FriendlyNames.TryGetValue(sectionKey, out var friendly))
            return friendly;
        if (!string.IsNullOrEmpty(fallbackFieldName) && FriendlyNames.TryGetValue(fallbackFieldName, out var f2))
            return f2;
        return fallbackFieldName ?? sectionKey;
    }

    public static bool IsShadowOrBgKey(string key)
    {
        return key.EndsWith("Shadow", StringComparison.OrdinalIgnoreCase) ||
               key.EndsWith("ImageBG", StringComparison.OrdinalIgnoreCase) ||
               key.EndsWith("BonusImage", StringComparison.OrdinalIgnoreCase) ||
               key.EndsWith("BonusImageBG", StringComparison.OrdinalIgnoreCase);
    }

    public static string FindPrimaryControlKey(VdfSectionNode root, string clickedKey)
    {
        var clickedSec = root.FindSectionRecursive(clickedKey);
        if (clickedSec == null) return clickedKey;
        var scope = clickedSec.Parent ?? root;

        foreach (var suffix in LinkSuffixes)
        {
            if (clickedKey.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                var stem = clickedKey[..^suffix.Length];
                if (scope.FindSection(stem) != null) return stem;
                if (scope.FindSection("G_" + stem) != null) return "G_" + stem;
                if (stem.StartsWith("G_", StringComparison.OrdinalIgnoreCase) && scope.FindSection(stem[2..]) != null)
                    return stem[2..];
            }
        }
        return clickedKey;
    }

    public static List<string> FindLinkedGroupKeys(VdfSectionNode root, string primaryKey)
    {
        var primary = FindPrimaryControlKey(root, primaryKey);
        var result = new List<string> { primary };
        if (!string.Equals(primary, primaryKey, StringComparison.OrdinalIgnoreCase) &&
            root.FindSectionRecursive(primaryKey) != null)
        {
            result.Add(primaryKey);
        }

        var primarySec = root.FindSectionRecursive(primary);
        var scope = primarySec?.Parent ?? root;

        var stems = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { primary };
        if (primary.StartsWith("G_", StringComparison.OrdinalIgnoreCase))
            stems.Add(primary[2..]);
        else
            stems.Add("G_" + primary);

        // Special case: PlayerStatusHealthImage -> PlayerStatusHealthImageBG & PlayerStatusHealthBonusImage
        if (primary.Equals("PlayerStatusHealthImage", StringComparison.OrdinalIgnoreCase))
        {
            stems.Add("PlayerStatusHealthImage");
            stems.Add("PlayerStatusHealth");
        }

        foreach (var sec in scope.Sections)
        {
            if (string.Equals(sec.Key, primary, StringComparison.OrdinalIgnoreCase))
                continue;

            foreach (var stem in stems)
            {
                foreach (var suffix in LinkSuffixes)
                {
                    if (string.Equals(sec.Key, stem + suffix, StringComparison.OrdinalIgnoreCase) &&
                        !result.Contains(sec.Key, StringComparer.OrdinalIgnoreCase))
                    {
                        result.Add(sec.Key);
                    }
                }
            }
        }

        return result;
    }

    public static void MoveControlGroup(
        VdfSectionNode root,
        string primaryOrClickedKey,
        double deltaX,
        double deltaY,
        double parentW,
        double parentH,
        bool minmode,
        string platform = "WINDOWS")
    {
        var keys = FindLinkedGroupKeys(root, primaryOrClickedKey);
        foreach (var key in keys)
        {
            var sec = root.FindSectionRecursive(key);
            if (sec == null) continue;

            string xKey = minmode && sec.FindProperties("xpos_minmode").Any() ? "xpos_minmode" : "xpos";
            string yKey = minmode && sec.FindProperties("ypos_minmode").Any() ? "ypos_minmode" : "ypos";
            string wKey = minmode && sec.FindProperties("wide_minmode").Any() ? "wide_minmode" : "wide";
            string hKey = minmode && sec.FindProperties("tall_minmode").Any() ? "tall_minmode" : "tall";

            double effParentW = parentW;
            double effParentH = parentH;
            if (sec.Parent != null && sec.Parent != root)
            {
                effParentW = VguiLayoutSolver.ResolveAxisSize(sec.Parent.GetValue("wide", minmode, platform), parentW, parentW);
                effParentH = VguiLayoutSolver.ResolveAxisSize(sec.Parent.GetValue("tall", minmode, platform), parentH, parentH);
            }

            double w = VguiLayoutSolver.ResolveAxisSize(sec.GetValue(wKey, false, platform), effParentW, 60);
            double h = VguiLayoutSolver.ResolveAxisSize(sec.GetValue(hKey, false, platform), effParentH, 24);
            var oldXProp = sec.GetProperty(xKey, false, platform);
            var oldYProp = sec.GetProperty(yKey, false, platform);
            var oldX = oldXProp?.Value;
            var oldY = oldYProp?.Value;
            double x = VguiLayoutSolver.ResolveAxisPos(oldX, effParentW, w, 0);
            double y = VguiLayoutSolver.ResolveAxisPos(oldY, effParentH, h, 0);

            bool hasPin = !string.IsNullOrWhiteSpace(sec.GetValue("pin_to_sibling", minmode, platform));
            double nextX = hasPin ? (x - deltaX) : (x + deltaX);
            double nextY = hasPin ? (y - deltaY) : (y + deltaY);

            if (key.Equals("HudDeathNotice", StringComparison.OrdinalIgnoreCase))
            {
                double minX = Math.Min(0.0, 240.0 - w);
                double maxX = Math.Max(minX, effParentW - w);
                nextX = Math.Clamp(nextX, minX, maxX);
                nextY = Math.Clamp(nextY, 0.0, Math.Max(0.0, effParentH - 40.0));
            }

            if (hasPin)
            {
                sec.SetOrAddProperty(xKey, ((int)Math.Round(nextX)).ToString(CultureInfo.InvariantCulture), oldXProp?.Condition);
                sec.SetOrAddProperty(yKey, ((int)Math.Round(nextY)).ToString(CultureInfo.InvariantCulture), oldYProp?.Condition);
            }
            else
            {
                sec.SetOrAddProperty(xKey, VguiLayoutSolver.FormatCoordinatePreservingAnchor(oldX, nextX, effParentW, w), oldXProp?.Condition);
                sec.SetOrAddProperty(yKey, VguiLayoutSolver.FormatCoordinatePreservingAnchor(oldY, nextY, effParentH, h), oldYProp?.Condition);
            }
        }
    }

    public static void ScaleControlGroupAndFont(
        string projectRoot,
        VdfSectionNode root,
        string primaryOrClickedKey,
        double scaleRatio,
        double parentW,
        double parentH,
        bool minmode,
        string platform = "WINDOWS")
    {
        if (scaleRatio <= 0.1 || double.IsNaN(scaleRatio) || double.IsInfinity(scaleRatio))
            return;

        var keys = FindLinkedGroupKeys(root, primaryOrClickedKey);
        var fontsToScale = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var key in keys)
        {
            var sec = root.FindSectionRecursive(key);
            if (sec == null) continue;

            string wKey = minmode && sec.FindProperties("wide_minmode").Any() ? "wide_minmode" : "wide";
            string hKey = minmode && sec.FindProperties("tall_minmode").Any() ? "tall_minmode" : "tall";

            var oldWProp = sec.GetProperty(wKey, false, platform);
            var oldHProp = sec.GetProperty(hKey, false, platform);
            var oldWExpr = oldWProp?.Value;
            var oldHExpr = oldHProp?.Value;

            if (oldWExpr == null || !oldWExpr.Trim().StartsWith('f'))
            {
                double w = VguiLayoutSolver.ResolveAxisSize(oldWExpr, parentW, 60);
                int nw = Math.Clamp((int)Math.Round(w * scaleRatio), 8, 600);
                sec.SetOrAddProperty(wKey, nw.ToString(CultureInfo.InvariantCulture), oldWProp?.Condition);
            }
            if (oldHExpr == null || !oldHExpr.Trim().StartsWith('f'))
            {
                double h = VguiLayoutSolver.ResolveAxisSize(oldHExpr, parentH, 24);
                int nh = Math.Clamp((int)Math.Round(h * scaleRatio), 8, 480);
                sec.SetOrAddProperty(hKey, nh.ToString(CultureInfo.InvariantCulture), oldHProp?.Condition);
            }

            var fontName = sec.GetValue("font", minmode, platform);
            if (!string.IsNullOrWhiteSpace(fontName))
                fontsToScale.Add(fontName.Trim());
        }

        if (fontsToScale.Count > 0)
            ScaleSchemeFonts(projectRoot, fontsToScale, scaleRatio, platform);
    }

    private static void ScaleSchemeFonts(string projectRoot, HashSet<string> fontNames, double scaleRatio, string platform)
    {
        var fontsFile = Path.Combine(projectRoot, "resource", "clientscheme_fonts.res");
        if (!File.Exists(fontsFile)) return;

        var doc = VdfParser.ParseFile(fontsFile);
        var fontsSection = doc.PrimarySection?.FindSection("Fonts");
        if (fontsSection == null) return;

        bool changed = false;
        foreach (var fontName in fontNames)
        {
            var fontBlock = fontsSection.FindSection(fontName);
            if (fontBlock == null) continue;

            var sub = fontBlock.Sections.FirstOrDefault() ?? fontBlock;
            var tallProp = sub.GetProperty("tall", false, platform);
            if (tallProp != null && int.TryParse(tallProp.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int curTall))
            {
                int nextTall = Math.Clamp((int)Math.Round(curTall * scaleRatio), 8, 140);
                tallProp.UpdateValue(nextTall.ToString(CultureInfo.InvariantCulture));
                changed = true;
            }
        }

        if (changed)
            File.WriteAllText(fontsFile, doc.ToText());
    }

    /// <summary>
    /// Restores only the target control group (primary section plus linked shadow/BG siblings)
    /// from the read-only ToonHUD base template without overwriting other controls in the file.
    /// </summary>
    public static int RestoreSingleControlFromBase(
        string baseTemplateRoot,
        string projectRoot,
        string relativePath,
        string primaryOrClickedKey)
    {
        var normRel = relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        var baseFile = Path.Combine(baseTemplateRoot, normRel);
        var projFile = Path.Combine(projectRoot, normRel);

        if (!File.Exists(baseFile) || !File.Exists(projFile))
            return 0;

        var baseDoc = VdfParser.ParseFile(baseFile);
        var projDoc = VdfParser.ParseFile(projFile);
        var baseRoot = baseDoc.PrimarySection;
        var projRoot = projDoc.PrimarySection;
        if (baseRoot == null || projRoot == null)
            return 0;

        var groupKeys = FindLinkedGroupKeys(baseRoot, primaryOrClickedKey);
        int restoredSections = 0;

        foreach (var key in groupKeys)
        {
            var baseSec = baseRoot.FindSectionRecursive(key);
            var projSec = projRoot.FindSectionRecursive(key);
            if (baseSec == null || projSec == null) continue;

            foreach (var baseProp in baseSec.Properties)
                projSec.SetOrAddProperty(baseProp.Key, baseProp.Value, baseProp.Condition);

            restoredSections++;
        }

        if (restoredSections > 0)
            File.WriteAllText(projFile, projDoc.ToText());

        return restoredSections;
    }
}
