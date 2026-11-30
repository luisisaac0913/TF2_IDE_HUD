using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.Core.Presets;

public enum HudPresetKind
{
    ClassicCorners,
    CompetitiveCentered,
    MinimalCompact
}

public static class HudLayoutPresets
{
    public static string ApplyPreset(string projectRoot, HudPresetKind preset)
    {
        var healthPath = Path.Combine(projectRoot, "resource", "ui", "hudplayerhealth.res");
        var ammoPath = Path.Combine(projectRoot, "resource", "ui", "hudammoweapons.res");

        if (File.Exists(healthPath))
        {
            var doc = VdfParser.ParseFile(healthPath);
            var root = doc.PrimarySection;
            if (root != null)
            {
                switch (preset)
                {
                    case HudPresetKind.ClassicCorners:
                        SetPos(root, "PlayerStatusHealthImage", "24", "r79");
                        SetPos(root, "PlayerStatusHealthImageBG", "22", "r81");
                        SetPos(root, "G_PlayerStatusHealthValue", "80", "r79");
                        SetPos(root, "PlayerStatusHealthValueShadow", "81", "r78");
                        break;

                    case HudPresetKind.CompetitiveCentered:
                        SetPos(root, "PlayerStatusHealthImage", "c-195", "r125");
                        SetPos(root, "PlayerStatusHealthImageBG", "c-197", "r127");
                        SetPos(root, "G_PlayerStatusHealthValue", "c-150", "r128");
                        SetPos(root, "PlayerStatusHealthValueShadow", "c-149", "r127");
                        break;

                    case HudPresetKind.MinimalCompact:
                        SetPos(root, "PlayerStatusHealthImage", "c-130", "r100");
                        SetPos(root, "PlayerStatusHealthImageBG", "c-132", "r102");
                        SetPos(root, "G_PlayerStatusHealthValue", "c-95", "r102");
                        SetPos(root, "PlayerStatusHealthValueShadow", "c-94", "r101");
                        break;
                }
                File.WriteAllText(healthPath, doc.ToText());
            }
        }

        if (File.Exists(ammoPath))
        {
            var doc = VdfParser.ParseFile(ammoPath);
            var root = doc.PrimarySection;
            if (root != null)
            {
                switch (preset)
                {
                    case HudPresetKind.ClassicCorners:
                        SetPos(root, "AmmoInClip", "r140", "r85");
                        SetPos(root, "AmmoInReserve", "r75", "r78");
                        SetPos(root, "AmmoNoClip", "r125", "r85");
                        break;

                    case HudPresetKind.CompetitiveCentered:
                        SetPos(root, "AmmoInClip", "c+95", "r128");
                        SetPos(root, "AmmoInReserve", "c+165", "r120");
                        SetPos(root, "AmmoNoClip", "c+105", "r128");
                        break;

                    case HudPresetKind.MinimalCompact:
                        SetPos(root, "AmmoInClip", "c+55", "r102");
                        SetPos(root, "AmmoInReserve", "c+115", "r96");
                        SetPos(root, "AmmoNoClip", "c+65", "r102");
                        break;
                }
                File.WriteAllText(ammoPath, doc.ToText());
            }
        }

        return preset switch
        {
            HudPresetKind.ClassicCorners => "Aplicado preset: Clásico en Esquinas",
            HudPresetKind.CompetitiveCentered => "Aplicado preset: Competitivo Centrado",
            HudPresetKind.MinimalCompact => "Aplicado preset: Minimalista Compacto",
            _ => "Preset aplicado"
        };
    }

    private static void SetPos(VdfSectionNode root, string sectionName, string xpos, string ypos)
    {
        var sec = root.FindSection(sectionName);
        if (sec == null) return;
        sec.SetOrAddProperty("xpos", xpos);
        sec.SetOrAddProperty("ypos", ypos);
    }
}
