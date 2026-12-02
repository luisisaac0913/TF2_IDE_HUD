using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.Core.Presets;

/// <summary>
/// Synchronizes position, size, and color edits made in <c>resource/ui/huditemeffectmeter.res</c>
/// across derived class effect meter files (<c>huditemeffectmeter_*.res</c>) cleanly without breaking #base.
/// </summary>
public static class HudEffectMetersService
{
    public static IReadOnlyList<string> ListMeterFiles(string projectRoot)
    {
        var uiDir = Path.Combine(projectRoot, "resource", "ui");
        if (!Directory.Exists(uiDir)) return [];
        return Directory.GetFiles(uiDir, "huditemeffectmeter*.res")
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static int SyncAllMetersFromBase(string projectRoot)
    {
        var basePath = Path.Combine(projectRoot, "resource", "ui", "huditemeffectmeter.res");
        if (!File.Exists(basePath)) return 0;

        var baseDoc = VdfParser.ParseFile(basePath);
        var baseRoot = baseDoc.PrimarySection;
        if (baseRoot == null) return 0;

        var baseContainer = baseRoot.FindSection("HudItemEffectMeter");
        var baseBar = baseRoot.FindSection("ItemEffectMeter");
        var baseLabel = baseRoot.FindSection("ItemEffectMeterLabel");

        int updatedFiles = 0;
        foreach (var file in ListMeterFiles(projectRoot))
        {
            if (string.Equals(file, basePath, StringComparison.OrdinalIgnoreCase))
                continue;

            var doc = VdfParser.ParseFile(file);
            var root = doc.PrimarySection;
            if (root == null) continue;

            bool changed = false;
            changed |= CopyExistingProps(baseContainer, root.FindSection("HudItemEffectMeter"), "xpos", "ypos", "wide", "tall", "xpos_minmode", "ypos_minmode");
            changed |= CopyExistingProps(baseBar, root.FindSection("ItemEffectMeter"), "fgcolor", "bgcolor", "xpos", "ypos", "wide", "tall");
            changed |= CopyExistingProps(baseLabel, root.FindSection("ItemEffectMeterLabel"), "fgcolor_override", "fgcolor", "font", "visible");

            if (changed)
            {
                File.WriteAllText(file, doc.ToText());
                updatedFiles++;
            }
        }
        return updatedFiles;
    }

    private static bool CopyExistingProps(VdfSectionNode? src, VdfSectionNode? dst, params string[] keys)
    {
        if (src == null || dst == null) return false;
        bool changed = false;
        foreach (var k in keys)
        {
            if (!dst.FindProperties(k).Any()) continue;
            var srcProp = src.GetProperty(k);
            if (srcProp == null) continue;
            var dstVal = dst.GetValue(k);
            if (!string.Equals(dstVal, srcProp.Value, StringComparison.Ordinal))
            {
                dst.SetOrAddProperty(k, srcProp.Value, srcProp.Condition);
                changed = true;
            }
        }
        return changed;
    }
}
