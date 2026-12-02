using System.Globalization;
using Tf2HudIde.Core.Scheme;
using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.Core.Presets;

public enum ScoreboardPresetKind
{
    Comp6v6,
    Casual12v12,
    MinimalTransparent
}

public enum MainMenuPresetKind
{
    ModernMinimal,
    ClassicFull,
    CustomBackgroundActive
}

/// <summary>
/// One-click lossless presets and visual controls for <c>scoreboard.res</c> and <c>mainmenuoverride.res</c>.
/// </summary>
public static class HudZonePresetsService
{
    public static (bool Success, string Message) ApplyScoreboardPreset(string projectRoot, ScoreboardPresetKind kind)
    {
        var sbPath = Path.Combine(projectRoot, "resource", "ui", "scoreboard.res");
        if (!File.Exists(sbPath))
            return (false, "No se encontró resource/ui/scoreboard.res.");

        var doc = VdfParser.ParseFile(sbPath);
        var root = doc.PrimarySection;
        if (root == null) return (false, "scoreboard.res vacío.");

        var scores = root.FindSection("scores");
        var blueBg = root.FindSection("G_BlueScoreBG");
        var redList = root.FindSection("RedPlayerList");
        var blueList = root.FindSection("BluePlayerList");
        var vLine = root.FindSection("VerticalLine");

        switch (kind)
        {
            case ScoreboardPresetKind.Comp6v6:
                scores?.SetOrAddProperty("medal_width", "20");
                scores?.SetOrAddProperty("avatar_width", "24");
                scores?.SetOrAddProperty("name_width", "124");
                scores?.SetOrAddProperty("ping_width", "21");
                if (blueList != null) { blueList.SetOrAddProperty("tall", "210"); blueList.SetOrAddProperty("wide", "290"); }
                if (redList != null) { redList.SetOrAddProperty("visible", "1"); redList.SetOrAddProperty("enabled", "1"); redList.SetOrAddProperty("tall", "210"); }
                vLine?.SetOrAddProperty("visible", "1");
                blueBg?.SetOrAddProperty("visible", "1");
                UpdateSchemeColorAlpha(projectRoot, "G_ScoreboardBlue", 120);
                UpdateSchemeColorAlpha(projectRoot, "G_ScoreboardRed", 120);
                break;

            case ScoreboardPresetKind.Casual12v12:
                scores?.SetOrAddProperty("medal_width", "28");
                scores?.SetOrAddProperty("avatar_width", "28");
                scores?.SetOrAddProperty("name_width", "118");
                scores?.SetOrAddProperty("ping_width", "21");
                if (blueList != null) { blueList.SetOrAddProperty("tall", "300"); blueList.SetOrAddProperty("wide", "290"); }
                if (redList != null) { redList.SetOrAddProperty("visible", "1"); redList.SetOrAddProperty("enabled", "1"); redList.SetOrAddProperty("tall", "300"); }
                vLine?.SetOrAddProperty("visible", "0");
                blueBg?.SetOrAddProperty("visible", "1");
                UpdateSchemeColorAlpha(projectRoot, "G_ScoreboardBlue", 100);
                UpdateSchemeColorAlpha(projectRoot, "G_ScoreboardRed", 100);
                break;

            case ScoreboardPresetKind.MinimalTransparent:
                scores?.SetOrAddProperty("medal_width", "0");
                scores?.SetOrAddProperty("avatar_width", "20");
                scores?.SetOrAddProperty("name_width", "130");
                vLine?.SetOrAddProperty("visible", "0");
                UpdateSchemeColorAlpha(projectRoot, "G_ScoreboardBlue", 55);
                UpdateSchemeColorAlpha(projectRoot, "G_ScoreboardRed", 55);
                break;
        }

        File.WriteAllText(sbPath, doc.ToText());
        SetScoreboardOpacity(projectRoot, kind == ScoreboardPresetKind.MinimalTransparent ? 75 : kind == ScoreboardPresetKind.Comp6v6 ? 180 : 140);
        return (true, $"Preset Scoreboard '{kind}' aplicado sin pérdida de comentarios.");
    }

    public static bool SetScoreboardOpacity(string projectRoot, int alpha0To255)
    {
        int clamped = Math.Clamp(alpha0To255, 0, 255);
        bool okScheme = UpdateSchemeColorAlpha(projectRoot, "G_ScoreboardBlue", clamped)
                        | UpdateSchemeColorAlpha(projectRoot, "G_ScoreboardRed", clamped);

        var sbPath = Path.Combine(projectRoot, "resource", "ui", "scoreboard.res");
        if (!File.Exists(sbPath)) return okScheme;

        var doc = VdfParser.ParseFile(sbPath);
        var root = doc.PrimarySection;
        if (root == null) return okScheme;

        var scheme = SchemeIndexer.Build(projectRoot);
        if (scheme.Colors.TryGetValue("G_PanelBg", out var panelCol))
        {
            var playersBg = root.FindSection("PlayersBg");
            playersBg?.SetOrAddProperty("bgcolor_override", string.Create(CultureInfo.InvariantCulture, $"{panelCol.R} {panelCol.G} {panelCol.B} {clamped}"));
        }
        if (scheme.Colors.TryGetValue("G_TeamBlue", out var blueCol))
        {
            var blueBg = root.FindSection("G_BlueScoreBG");
            blueBg?.SetOrAddProperty("bgcolor_override", string.Create(CultureInfo.InvariantCulture, $"{blueCol.R} {blueCol.G} {blueCol.B} {Math.Min(255, clamped + 40)}"));
        }
        if (scheme.Colors.TryGetValue("G_TeamRed", out var redCol))
        {
            var redBg = root.FindSection("G_RedScoreBG");
            redBg?.SetOrAddProperty("bgcolor_override", string.Create(CultureInfo.InvariantCulture, $"{redCol.R} {redCol.G} {redCol.B} {Math.Min(255, clamped + 40)}"));
        }

        File.WriteAllText(sbPath, doc.ToText());
        return true;
    }

    public static int ReadScoreboardOpacity(string projectRoot)
    {
        var sbPath = Path.Combine(projectRoot, "resource", "ui", "scoreboard.res");
        if (File.Exists(sbPath))
        {
            var doc = VdfParser.ParseFile(sbPath);
            var rawBg = doc.PrimarySection?.FindSection("PlayersBg")?.GetValue("bgcolor_override");
            if (!string.IsNullOrWhiteSpace(rawBg) && SchemeIndexer.TryParseRgba(rawBg, out _, out _, out _, out byte a))
                return a;
        }
        var scheme = SchemeIndexer.Build(projectRoot);
        if (scheme.Colors.TryGetValue("G_ScoreboardBlue", out var col))
            return col.A;
        return 140;
    }

    public static (bool Success, string Message) ApplyMainMenuPreset(string projectRoot, MainMenuPresetKind kind)
    {
        var menuPath = Path.Combine(projectRoot, "resource", "ui", "mainmenuoverride.res");
        if (!File.Exists(menuPath))
            return (false, "No se encontró resource/ui/mainmenuoverride.res.");

        var doc = VdfParser.ParseFile(menuPath);
        var root = doc.PrimarySection;
        if (root == null) return (false, "mainmenuoverride.res vacío.");

        var menuPanel = root.FindSection("G_MenuPanel");
        var wallPanel = root.FindSection("G_Wall");
        var bg = root.FindSection("Background");
        var colorOverlay = root.FindSection("ColorOverlay");
        var rankPanel = root.FindSection("RankModelPanel");
        var rankBorder = root.FindSection("RankBorder");
        var friendsPanel = root.FindSection("G_FriendsPanel");
        var friends = root.FindSection("FriendsContainer");
        var characterImg = root.FindSection("TFCharacterImage");
        var logoImg = root.FindSection("TFLogoImage");

        switch (kind)
        {
            case MainMenuPresetKind.ModernMinimal:
                if (menuPanel != null)
                {
                    menuPanel.SetOrAddProperty("xpos", "c-310");
                    menuPanel.SetOrAddProperty("ypos", "110");
                }
                if (wallPanel != null)
                {
                    wallPanel.SetOrAddProperty("visible", "1");
                    wallPanel.SetOrAddProperty("wide", "160");
                }
                friendsPanel?.SetOrAddProperty("visible", "0");
                friends?.SetOrAddProperty("visible", "0");
                characterImg?.SetOrAddProperty("visible", "0");
                logoImg?.SetOrAddProperty("visible", "1");
                rankPanel?.SetOrAddProperty("visible", "1");
                rankBorder?.SetOrAddProperty("visible", "1");
                colorOverlay?.SetOrAddProperty("paintbackground", "1");
                UpdateSchemeColorAlpha(projectRoot, "G_MainMenuShader", 185);
                UpdateSchemeColorAlpha(projectRoot, "G_MainMenuOverlay", 70);
                break;

            case MainMenuPresetKind.ClassicFull:
                if (menuPanel != null)
                {
                    menuPanel.SetOrAddProperty("xpos", "c-310");
                    menuPanel.SetOrAddProperty("ypos", "80");
                }
                friendsPanel?.SetOrAddProperty("visible", "1");
                friends?.SetOrAddProperty("visible", "1");
                characterImg?.SetOrAddProperty("visible", "1");
                logoImg?.SetOrAddProperty("visible", "1");
                rankPanel?.SetOrAddProperty("visible", "0");
                rankBorder?.SetOrAddProperty("visible", "1");
                UpdateSchemeColorAlpha(projectRoot, "G_MainMenuShader", 0);
                UpdateSchemeColorAlpha(projectRoot, "G_MainMenuOverlay", 0);
                break;

            case MainMenuPresetKind.CustomBackgroundActive:
                if (bg != null)
                {
                    bg.SetOrAddProperty("ControlName", "ImagePanel");
                    bg.SetOrAddProperty("xpos", "0");
                    bg.SetOrAddProperty("ypos", "0");
                    bg.SetOrAddProperty("wide", "f0");
                    bg.SetOrAddProperty("tall", "480");
                    bg.SetOrAddProperty("scaleImage", "1");
                    bg.SetOrAddProperty("visible", "1");
                    bg.SetOrAddProperty("enabled", "1");
                }
                if (menuPanel != null)
                {
                    menuPanel.SetOrAddProperty("xpos", "c-320");
                    menuPanel.SetOrAddProperty("ypos", "90");
                }
                friendsPanel?.SetOrAddProperty("visible", "0");
                friends?.SetOrAddProperty("visible", "0");
                characterImg?.SetOrAddProperty("visible", "0");
                colorOverlay?.SetOrAddProperty("paintbackground", "1");
                UpdateSchemeColorAlpha(projectRoot, "G_MainMenuShader", 0);
                UpdateSchemeColorAlpha(projectRoot, "G_MainMenuOverlay", 0);
                break;
        }

        File.WriteAllText(menuPath, doc.ToText());
        return (true, $"Preset Menú Principal '{kind}' aplicado correctamente.");
    }

    public static bool SetMainMenuOverlayOpacity(string projectRoot, int alpha0To255)
    {
        var menuPath = Path.Combine(projectRoot, "resource", "ui", "mainmenuoverride.res");
        if (File.Exists(menuPath))
        {
            var doc = VdfParser.ParseFile(menuPath);
            var overlay = doc.PrimarySection?.FindSection("ColorOverlay");
            if (overlay != null)
            {
                overlay.SetOrAddProperty("visible", "1");
                overlay.SetOrAddProperty("paintbackground", "1");
                File.WriteAllText(menuPath, doc.ToText());
            }
        }
        return UpdateSchemeColorAlpha(projectRoot, "G_MainMenuOverlay", Math.Clamp(alpha0To255, 0, 255));
    }

    public static int ReadMainMenuOverlayOpacity(string projectRoot)
    {
        var scheme = SchemeIndexer.Build(projectRoot);
        if (scheme.Colors.TryGetValue("G_MainMenuOverlay", out var col))
            return col.A;
        return 0;
    }

    private static bool UpdateSchemeColorAlpha(string projectRoot, string tokenKey, int alpha)
    {
        var colorsPath = Path.Combine(projectRoot, "resource", "clientscheme_colors.res");
        if (!File.Exists(colorsPath)) return false;

        var doc = VdfParser.ParseFile(colorsPath);
        var colors = doc.PrimarySection?.FindSection("Colors");
        if (colors == null) return false;

        var prop = colors.FindProperties(tokenKey).FirstOrDefault();
        if (prop == null) return false;

        if (!SchemeIndexer.TryParseRgba(prop.Value, out byte r, out byte g, out byte b, out _))
            return false;

        colors.SetOrAddProperty(prop.Key, string.Create(CultureInfo.InvariantCulture, $"{r} {g} {b} {alpha}"), prop.Condition);
        File.WriteAllText(colorsPath, doc.ToText());
        return true;
    }
}
