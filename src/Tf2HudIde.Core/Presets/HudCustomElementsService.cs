using System.Globalization;
using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.Core.Presets;

/// <summary>
/// Beginner-friendly creator and manager for custom visual HUD elements (<c>CustomBox_*</c>,
/// <c>CustomLabel_*</c>, <c>CustomBar_*</c>) persisted cleanly as standard TF2 VGUI VDF sections.
/// </summary>
public static class HudCustomElementsService
{
    public static bool IsCustomElementKey(string? key) =>
        !string.IsNullOrWhiteSpace(key) &&
        (key.StartsWith("CustomBox_", StringComparison.OrdinalIgnoreCase) ||
         key.StartsWith("CustomLabel_", StringComparison.OrdinalIgnoreCase) ||
         key.StartsWith("CustomBar_", StringComparison.OrdinalIgnoreCase) ||
         key.StartsWith("CustomImage_", StringComparison.OrdinalIgnoreCase));

    public static (bool Success, string CreatedKey, string Message) AddCustomBox(
        string resFilePath,
        double centerX = 426,
        double centerY = 240,
        int width = 120,
        int height = 44)
    {
        return InsertElementSection(
            resFilePath,
            "CustomBox",
            "EditablePanel",
            centerX,
            centerY,
            width,
            height,
            sec =>
            {
                sec.SetOrAddProperty("zpos", "12", defaultIndent: "\t\t");
                sec.SetOrAddProperty("paintbackground", "1", defaultIndent: "\t\t");
                sec.SetOrAddProperty("bgcolor_override", "G_PanelBg", defaultIndent: "\t\t");
                sec.SetOrAddProperty("paintborder", "1", defaultIndent: "\t\t");
                sec.SetOrAddProperty("border", "G_TargetBorder", defaultIndent: "\t\t");
            },
            "Caja / Panel");
    }

    public static (bool Success, string CreatedKey, string Message) AddCustomLabel(
        string resFilePath,
        string labelText = "Mi Texto",
        double centerX = 426,
        double centerY = 180,
        int width = 160,
        int height = 32)
    {
        var cleanText = SanitizeVdfText(labelText, "Mi Texto");
        return InsertElementSection(
            resFilePath,
            "CustomLabel",
            "CExLabel",
            centerX,
            centerY,
            width,
            height,
            sec =>
            {
                sec.SetOrAddProperty("zpos", "15", defaultIndent: "\t\t");
                sec.SetOrAddProperty("font", "G_FontMedium", defaultIndent: "\t\t");
                sec.SetOrAddProperty("labelText", cleanText, defaultIndent: "\t\t");
                sec.SetOrAddProperty("textAlignment", "center", defaultIndent: "\t\t");
                sec.SetOrAddProperty("fgcolor_override", "G_White", defaultIndent: "\t\t");
                sec.SetOrAddProperty("paintbackground", "0", defaultIndent: "\t\t");
            },
            $"Texto \"{cleanText}\"");
    }

    public static (bool Success, string CreatedKey, string Message) AddCustomImage(
        string resFilePath,
        string hudRelativeImageRef = "../console/custom_icon",
        double centerX = 426,
        double centerY = 240,
        int width = 72,
        int height = 72)
    {
        var cleanImg = SanitizeVdfText(hudRelativeImageRef, "../console/custom_icon");
        return InsertElementSection(
            resFilePath,
            "CustomImage",
            "ImagePanel",
            centerX,
            centerY,
            width,
            height,
            sec =>
            {
                sec.SetOrAddProperty("zpos", "12", defaultIndent: "\t\t");
                sec.SetOrAddProperty("image", cleanImg, defaultIndent: "\t\t");
                sec.SetOrAddProperty("scaleImage", "1", defaultIndent: "\t\t");
            },
            "Imagen Personalizada");
    }

    public static (bool Success, string CreatedKey, string Message) AddCustomAccentBar(
        string resFilePath,
        double centerX = 426,
        double centerY = 260,
        int width = 140,
        int height = 6)
    {
        return InsertElementSection(
            resFilePath,
            "CustomBar",
            "ImagePanel",
            centerX,
            centerY,
            width,
            height,
            sec =>
            {
                sec.SetOrAddProperty("zpos", "14", defaultIndent: "\t\t");
                sec.SetOrAddProperty("paintbackground", "1", defaultIndent: "\t\t");
                sec.SetOrAddProperty("fillcolor", "G_Highlight", defaultIndent: "\t\t");
            },
            "Barra de color");
    }

    public static bool UpdateCustomLabelText(string resFilePath, string sectionKey, string newLabelText)
    {
        if (!File.Exists(resFilePath) || string.IsNullOrWhiteSpace(sectionKey)) return false;
        var doc = VdfParser.ParseFile(resFilePath);
        var sec = doc.PrimarySection?.FindSectionRecursive(sectionKey);
        if (sec == null) return false;

        var clean = SanitizeVdfText(newLabelText, string.Empty);
        sec.SetOrAddProperty("labelText", clean, defaultIndent: "\t\t");
        File.WriteAllText(resFilePath, doc.ToText());
        return true;
    }

    public static bool UpdateLabelStyle(string resFilePath, string sectionKey, string? textAlignment, string? fontName)
    {
        if (!File.Exists(resFilePath) || !IsCustomElementKey(sectionKey)) return false;
        var doc = VdfParser.ParseFile(resFilePath);
        var sec = doc.PrimarySection?.FindSectionRecursive(sectionKey);
        if (sec == null) return false;

        if (!string.IsNullOrWhiteSpace(textAlignment))
            sec.SetOrAddProperty("textAlignment", textAlignment.Trim(), defaultIndent: "\t\t");
        if (!string.IsNullOrWhiteSpace(fontName))
            sec.SetOrAddProperty("font", fontName.Trim(), defaultIndent: "\t\t");

        File.WriteAllText(resFilePath, doc.ToText());
        return true;
    }

    public static (bool Success, string CreatedKey, string Message) DuplicateCustomElement(string resFilePath, string sourceKey)
    {
        if (!File.Exists(resFilePath) || !IsCustomElementKey(sourceKey))
            return (false, string.Empty, "Solo se pueden duplicar elementos personalizados agregados.");

        var doc = VdfParser.ParseFile(resFilePath);
        var root = doc.PrimarySection;
        var src = root?.FindSectionRecursive(sourceKey);
        if (root == null || src == null)
            return (false, string.Empty, "No se encontró el elemento origen para duplicar.");

        string prefix = sourceKey.Split('_')[0];
        int idx = 1;
        string nextKey;
        do
        {
            nextKey = $"{prefix}_{idx++}";
        } while (root.FindSectionRecursive(nextKey) != null);

        var clone = new VdfSectionNode
        {
            Parent = root,
            LeadingTrivia = "\r\n\r\n\t",
            Key = nextKey,
            KeyRaw = $"\"{nextKey}\"",
            BeforeOpenBraceTrivia = "\r\n\t",
            ClosingLeadingTrivia = "\r\n\t",
            HasClosingBrace = true
        };

        foreach (var prop in src.Children.OfType<VdfPropertyNode>())
        {
            var val = prop.Value;
            if (prop.Key.Equals("fieldName", StringComparison.OrdinalIgnoreCase))
                val = nextKey;
            else if (prop.Key.Equals("xpos", StringComparison.OrdinalIgnoreCase) && int.TryParse(val, out int x))
                val = (x + 14).ToString(CultureInfo.InvariantCulture);
            else if (prop.Key.Equals("ypos", StringComparison.OrdinalIgnoreCase) && int.TryParse(val, out int y))
                val = (y + 14).ToString(CultureInfo.InvariantCulture);

            clone.SetOrAddProperty(prop.Key, val, prop.Condition, defaultIndent: "\t\t");
        }

        root.Children.Add(clone);
        File.WriteAllText(resFilePath, doc.ToText());
        return (true, nextKey, $"Duplicado como '{nextKey}'");
    }

    public static bool RemoveElement(string resFilePath, string sectionKey)
    {
        if (!File.Exists(resFilePath) || !IsCustomElementKey(sectionKey)) return false;
        var doc = VdfParser.ParseFile(resFilePath);
        var root = doc.PrimarySection;
        if (root == null) return false;

        int removed = RemoveSectionRecursive(root, sectionKey);
        if (removed == 0) return false;

        File.WriteAllText(resFilePath, doc.ToText());
        return true;
    }

    private static int RemoveSectionRecursive(VdfSectionNode parent, string sectionKey)
    {
        int removed = parent.Children.RemoveAll(n =>
            n is VdfSectionNode sec && string.Equals(sec.Key, sectionKey, StringComparison.OrdinalIgnoreCase));
        foreach (var child in parent.Sections.ToList())
            removed += RemoveSectionRecursive(child, sectionKey);
        return removed;
    }

    private static (bool Success, string CreatedKey, string Message) InsertElementSection(
        string resFilePath,
        string prefix,
        string controlName,
        double centerX,
        double centerY,
        int width,
        int height,
        Action<VdfSectionNode> populateExtra,
        string friendlyKind)
    {
        if (!File.Exists(resFilePath))
            return (false, string.Empty, $"No se encontró {Path.GetFileName(resFilePath)}.");

        var doc = VdfParser.ParseFile(resFilePath);
        var root = doc.PrimarySection;
        if (root == null)
            return (false, string.Empty, "El archivo .res está vacío.");

        int idx = 1;
        string keyName;
        do
        {
            keyName = $"{prefix}_{idx++}";
        } while (root.FindSectionRecursive(keyName) != null);

        int xpos = Math.Clamp((int)Math.Round(centerX - width / 2.0), 0, 820);
        int ypos = Math.Clamp((int)Math.Round(centerY - height / 2.0), 0, 460);

        var sec = new VdfSectionNode
        {
            Parent = root,
            LeadingTrivia = "\r\n\r\n\t",
            Key = keyName,
            KeyRaw = $"\"{keyName}\"",
            BeforeOpenBraceTrivia = "\r\n\t",
            ClosingLeadingTrivia = "\r\n\t",
            HasClosingBrace = true
        };

        sec.SetOrAddProperty("ControlName", controlName, defaultIndent: "\t\t");
        sec.SetOrAddProperty("fieldName", keyName, defaultIndent: "\t\t");
        sec.SetOrAddProperty("xpos", xpos.ToString(CultureInfo.InvariantCulture), defaultIndent: "\t\t");
        sec.SetOrAddProperty("ypos", ypos.ToString(CultureInfo.InvariantCulture), defaultIndent: "\t\t");
        sec.SetOrAddProperty("wide", width.ToString(CultureInfo.InvariantCulture), defaultIndent: "\t\t");
        sec.SetOrAddProperty("tall", height.ToString(CultureInfo.InvariantCulture), defaultIndent: "\t\t");
        sec.SetOrAddProperty("visible", "1", defaultIndent: "\t\t");
        sec.SetOrAddProperty("enabled", "1", defaultIndent: "\t\t");
        populateExtra(sec);

        root.Children.Add(sec);
        File.WriteAllText(resFilePath, doc.ToText());
        return (true, keyName, $"{friendlyKind} agregado ({keyName}) — arrástralo o edita su color");
    }

    private static string SanitizeVdfText(string raw, string fallback)
    {
        var clean = (raw ?? string.Empty)
            .Replace("\r", string.Empty)
            .Replace("\n", " ")
            .Replace("\"", string.Empty)
            .Replace("{", string.Empty)
            .Replace("}", string.Empty)
            .Trim();
        return string.IsNullOrEmpty(clean) ? fallback : clean;
    }
}
