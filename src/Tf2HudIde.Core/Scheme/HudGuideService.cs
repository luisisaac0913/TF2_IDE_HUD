using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.Core.Scheme;

public sealed record HudGuideItem(
    string Category,
    string Title,
    string RelativePath,
    string Description,
    string KeyElementsHint
);

public sealed record ToonColorToken(
    string Name,
    string Category,
    string Description,
    byte R,
    byte G,
    byte B,
    byte A,
    bool IsModifiedVsBase,
    string BaseRawValue
);

public sealed record ToonCrosshairToken(
    string Name,
    bool Visible,
    int Size,
    int Opacity,
    string DrawColorToken,
    bool IsModifiedVsBase
);

public sealed class HudGuideService
{
    public string BaseTemplateRoot { get; }

    public HudGuideService(string baseTemplateRoot)
    {
        BaseTemplateRoot = baseTemplateRoot;
    }

    public static IReadOnlyList<HudGuideItem> GetGuideCatalog() =>
    [
        new("Salud y Jugador", "Salud, Overheal y Crosshairs", "resource/ui/hudplayerhealth.res",
            "Controla los números de salud, barra/cruz de vida, indicador de equipo (TI), Hitmarker y Crosshair1..3.",
            "Crosshair1, Crosshair2, Crosshair3, Hitmarker, teamindicator, G_PlayerStatusHealthValue"),
        new("Salud y Jugador", "Layout Global del HUD", "scripts/hudlayout.res",
            "Posición global y visibilidad de contenedores principales: transparencia (TVM), munición, objetivos, KOTH, killfeed.",
            "Transparent, HudPlayerStatus, HudWeaponAmmo, HudObjectiveStatus, HudDeathNotice"),
        new("Salud y Jugador", "Clase y Modelo 3D", "resource/ui/hudplayerclass.res",
            "Retrato/modelo 3D del personaje en la esquina inferior izquierda y pose por clase.",
            "classmodelpanel, PlayerStatusClassImage"),
        new("Armas y Medidores", "Munición (Clip / Reserva)", "resource/ui/hudammoweapons.res",
            "Números de balas en cargador, reserva, fondo de munición y variantes minmode.",
            "AmmoInClip, AmmoInReserve, AmmoNoClip"),
        new("Armas y Medidores", "ÜberCharge y Medigun", "resource/ui/hudmediccharge.res",
            "Porcentaje de Über, barra de carga y medidor de Vaccinator.",
            "ChargeLabel, ChargeMeter, IndividualChargesLabel"),
        new("Armas y Medidores", "Barras de Recarga Genéricas", "resource/ui/huditemeffectmeter.res",
            "Base (#base) heredada por Scout, Pyro, Sniper, Spy, etc. para barras de recarga.",
            "ItemEffectMeterLabel, ItemEffectMeter"),
        new("Combate y HUD", "TargetID (Nombre/Salud del objetivo)", "resource/ui/targetid.res",
            "Panel flotante al apuntar a aliados o enemigos, barra de vida del objetivo y estado de Über.",
            "TargetNameLabel, TargetDataLabel, SpectatorGUIHealth"),
        new("Combate y HUD", "Scoreboard (TAB)", "resource/ui/scoreboard.res",
            "Tabla de puntuaciones 6v6 / 12v12, estadísticas de jugador, pings y medallas.",
            "RedPlayerList, BluePlayerList, LocalPlayerStatsPanel"),
        new("Esquema Global", "Paleta de Colores (G_*)", "resource/clientscheme_colors.res",
            "Todos los tokens semánticos G_* de ToonHUD: highlight, salud, munición, fondos y MvM.",
            "G_Highlight, G_HealthValue, G_Overheal, G_LowHealthValue, G_AmmoClipValue"),
        new("Esquema Global", "Fuentes Tipográficas", "resource/clientscheme_fonts.res",
            "Definición de fuentes, tamaños por plataforma [$WINDOWS] / [!$WINDOWS] y contornos.",
            "G_HealthFont, G_AmmoFont, fuentes en resource/fonts/*.ttf"),
        new("Esquema Global", "Bordes y Cajas", "resource/clientscheme_borders.res",
            "Bordes personalizados con sombras e insets usados por paneles del HUD.",
            "G_HealthBorder, G_TargetBorder"),
        new("Animaciones", "Eventos y Pulsos", "scripts/toonhudanimations.txt",
            "Animaciones de Hitmarker, pulso de sobrecuración, vida baja y munición baja.",
            "Hitmarker, HudHealthBonusPulse, HudHealthDyingPulse, HudLowAmmoPulse"),
        new("Menús", "Menú Principal", "resource/ui/mainmenuoverride.res",
            "Botones de juego, servidor, opciones, avatar y fondo del menú principal.",
            "PlayButton, FindAGameButton, FriendsContainer")
    ];

    public bool IsFileModifiedVsBase(string projectRoot, string relativePath)
    {
        var projFile = Path.Combine(projectRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
        var baseFile = Path.Combine(BaseTemplateRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(projFile) || !File.Exists(baseFile))
            return File.Exists(projFile) != File.Exists(baseFile);

        if (new FileInfo(projFile).Length != new FileInfo(baseFile).Length)
            return true;

        return !File.ReadAllBytes(projFile).AsSpan().SequenceEqual(File.ReadAllBytes(baseFile));
    }

    public List<string> GetModifiedFiles(string projectRoot)
    {
        var modified = new List<string>();
        if (!Directory.Exists(projectRoot)) return modified;

        foreach (var file in Directory.GetFiles(projectRoot, "*.*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(projectRoot, file).Replace('\\', '/');
            if (rel.StartsWith(".")) continue;
            if (IsFileModifiedVsBase(projectRoot, rel))
                modified.Add(rel);
        }
        return modified;
    }

    public bool RestoreFileFromBase(string projectRoot, string relativePath)
    {
        var baseFile = Path.Combine(BaseTemplateRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
        var projFile = Path.Combine(projectRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(baseFile)) return false;

        var dir = Path.GetDirectoryName(projFile);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.Copy(baseFile, projFile, overwrite: true);
        return true;
    }

    public List<ToonColorToken> ExtractToonColorTokens(string projectRoot)
    {
        var projColorsPath = Path.Combine(projectRoot, "resource", "clientscheme_colors.res");
        var baseColorsPath = Path.Combine(BaseTemplateRoot, "resource", "clientscheme_colors.res");
        var result = new List<ToonColorToken>();
        if (!File.Exists(projColorsPath)) return result;

        var projDoc = VdfParser.ParseFile(projColorsPath);
        var baseColors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(baseColorsPath))
        {
            var baseDoc = VdfParser.ParseFile(baseColorsPath);
            var baseSec = baseDoc.PrimarySection?.FindSection("Colors");
            if (baseSec != null)
            {
                foreach (var p in baseSec.Properties)
                    baseColors[p.Key] = p.Value;
            }
        }

        var colorsSec = projDoc.PrimarySection?.FindSection("Colors");
        if (colorsSec == null) return result;

        foreach (var prop in colorsSec.Properties)
        {
            if (!prop.Key.StartsWith("G_", StringComparison.OrdinalIgnoreCase)) continue;
            if (!SchemeIndexer.TryParseRgba(prop.Value, out byte r, out byte g, out byte b, out byte a)) continue;

            var comment = prop.InlineTrivia.Replace("//", string.Empty).Trim();
            var cat = CategorizeToonColor(prop.Key, comment);
            baseColors.TryGetValue(prop.Key, out var baseVal);
            var modified = baseVal != null && !string.Equals(baseVal.Trim(), prop.Value.Trim(), StringComparison.OrdinalIgnoreCase);

            result.Add(new ToonColorToken(prop.Key, cat, comment, r, g, b, a, modified, baseVal ?? prop.Value));
        }

        return result;
    }

    public List<ToonCrosshairToken> ExtractCrosshairTokens(string projectRoot)
    {
        var healthPath = Path.Combine(projectRoot, "resource", "ui", "hudplayerhealth.res");
        var baseHealthPath = Path.Combine(BaseTemplateRoot, "resource", "ui", "hudplayerhealth.res");
        var result = new List<ToonCrosshairToken>();
        if (!File.Exists(healthPath)) return result;

        var doc = VdfParser.ParseFile(healthPath);
        var baseDoc = File.Exists(baseHealthPath) ? VdfParser.ParseFile(baseHealthPath) : null;
        var root = doc.PrimarySection;
        if (root == null) return result;

        foreach (var name in new[] { "Crosshair1", "Crosshair2", "Crosshair3" })
        {
            var sec = root.FindSection(name);
            if (sec == null) continue;
            var baseSec = baseDoc?.PrimarySection?.FindSection(name);

            bool vis = sec.GetValue("visible") == "1";
            int.TryParse(sec.GetValue("wide"), out int size);
            int.TryParse(sec.GetValue("Alpha") ?? "255", out int alpha);
            var drawColor = sec.GetValue("drawcolor") ?? "G_White";

            bool mod = baseSec != null && (
                (baseSec.GetValue("visible") == "1") != vis ||
                (baseSec.GetValue("wide") ?? "24") != size.ToString() ||
                (baseSec.GetValue("Alpha") ?? "255") != alpha.ToString());

            result.Add(new ToonCrosshairToken(name, vis, size, alpha, drawColor, mod));
        }

        return result;
    }

    public bool GetTransparentViewmodelsEnabled(string projectRoot)
    {
        var layoutPath = Path.Combine(projectRoot, "scripts", "hudlayout.res");
        if (!File.Exists(layoutPath)) return false;
        var doc = VdfParser.ParseFile(layoutPath);
        var sec = doc.PrimarySection?.FindSection("Transparent");
        return sec?.GetValue("visible") == "1";
    }

    public void SetTransparentViewmodelsEnabled(string projectRoot, bool enabled)
    {
        var layoutPath = Path.Combine(projectRoot, "scripts", "hudlayout.res");
        if (!File.Exists(layoutPath)) return;
        var doc = VdfParser.ParseFile(layoutPath);
        var sec = doc.PrimarySection?.FindSection("Transparent");
        if (sec == null) return;
        var val = enabled ? "1" : "0";
        sec.SetOrAddProperty("visible", val);
        sec.SetOrAddProperty("enabled", val);
        File.WriteAllText(layoutPath, doc.ToText());
    }

    private static string CategorizeToonColor(string name, string comment)
    {
        if (name.Contains("Health", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Heal", StringComparison.OrdinalIgnoreCase))
            return "Salud y Curación";
        if (name.Contains("Ammo", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Metal", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Sticky", StringComparison.OrdinalIgnoreCase))
            return "Munición y Clases";
        if (name.Contains("Crosshair", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Hit", StringComparison.OrdinalIgnoreCase))
            return "Crosshairs & Hitmarker";
        if (name.Contains("Currency", StringComparison.OrdinalIgnoreCase) || comment.Contains("MvM", StringComparison.OrdinalIgnoreCase))
            return "MvM";
        if (name.Contains("Panel", StringComparison.OrdinalIgnoreCase) || name.Contains("BG", StringComparison.OrdinalIgnoreCase))
            return "Paneles y Fondos";
        return "Tema y Acentos";
    }
}
