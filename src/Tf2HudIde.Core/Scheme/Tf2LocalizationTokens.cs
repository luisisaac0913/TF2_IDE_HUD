using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Tf2HudIde.Core.Scheme;

/// <summary>
/// Resolves TF2 VGUI localization keys such as #GameMenu_* and #TF_* into clean UI strings.
/// Uses a fast built-in Spanish/TF2 dictionary and lazily indexes local tf/resource/tf_spanish.txt
/// or tf_english.txt when a TF2 installation directory is configured.
/// </summary>
public static class Tf2LocalizationTokens
{
    private static readonly Dictionary<string, string> BuiltInTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        // Main menu & footer buttons
        ["#GameMenu_CharacterSetup"] = "ARTÍCULOS",
        ["#GameMenu_GeneralStore"] = "TIENDA",
        ["#GameMenu_Options"] = "OPCIONES",
        ["#GameMenu_AdvancedOptions"] = "OPC. AVANZADAS",
        ["#GameMenu_Quit"] = "SALIR",
        ["#GameMenu_Disconnect"] = "DESCONECTAR",
        ["#GameMenu_ResumeGame"] = "REANUDAR",
        ["#GameMenu_CreateServer"] = "CREAR SERVIDOR",
        ["#GameMenu_FindServers"] = "BUSCAR SERVIDORES",
        ["#GameMenu_Achievements"] = "LOGROS",
        ["#GameMenu_CallVote"] = "VOTAR",
        ["#GameMenu_MutePlayers"] = "SILENCIAR",
        ["#GameMenu_RequestCoach"] = "TUTORIAL",
        ["#GameMenu_ReportBug"] = "REPORTAR BUG",
        ["#GameMenu_Replay"] = "REPLAYS",
        ["#GameMenu_VRMode"] = "MODO VR",
        ["#GameMenu_StopMusic"] = "PARAR MÚSICA",
        ["#MMenu_FindAGame"] = "JUGAR",
        ["#MMenu_Play"] = "JUGAR",
        ["#MMenu_NoGC"] = "CASUAL · NIVEL 131",
        ["#MMenu_NoGC_Rank"] = "CASUAL · NIVEL 131",
        ["#TF_MM_Casual"] = "CASUAL",
        ["#TF_MM_Competitive"] = "COMPETITIVO",
        ["#TF_Competitive_ViewMatches"] = "VER PARTIDAS",

        // Class selection & HUD labels
        ["#TF_Scout"] = "SCOUT",
        ["#TF_Soldier"] = "SOLDIER",
        ["#TF_Pyro"] = "PYRO",
        ["#TF_Demo"] = "DEMOMAN",
        ["#TF_Demoman"] = "DEMOMAN",
        ["#TF_Heavy"] = "HEAVY",
        ["#TF_Engineer"] = "ENGINEER",
        ["#TF_Medic"] = "MEDIC",
        ["#TF_Sniper"] = "SNIPER",
        ["#TF_Spy"] = "SPY",
        ["#TF_Random"] = "ALEATORIO",
        ["#TF_Offense"] = "ATAQUE",
        ["#TF_Defense"] = "DEFENSA",
        ["#TF_Support"] = "APOYO",
        ["#TF_ClassSelect"] = "ELIGE CLASE",
        ["#TF_AutoTeam"] = "ALEATORIO",
        ["#TF_Spectate"] = "ESPECTADOR",

        // Medic / Meters / Scoreboard / TargetID
        ["#TF_MedicCharge"] = "ÜBERCHARGE",
        ["#TF_IndividualUbercharges"] = "CARGA",
        ["#TF_CLOAK"] = "INVISIBILIDAD",
        ["#TF_RAGE"] = "FURIA",
        ["#TF_CRITS"] = "CRÍTICOS",
        ["#TF_METAL"] = "METAL",
        ["#TF_BALL"] = "PELOTA",
        ["#TF_SCORE"] = "PUNTOS",
        ["#TF_ScoreBoard_Player"] = "JUGADOR",
        ["#TF_ScoreBoard_Score"] = "PTS",
        ["#TF_ScoreBoard_Ping"] = "PING",
        ["#TF_ScoreBoard_Blue"] = "BLU",
        ["#TF_ScoreBoard_Red"] = "RED",
        ["#TF_ScoreBoard_KillsLabel"] = "ASESINATOS:",
        ["#TF_ScoreBoard_DeathsLabel"] = "MUERTES:",
        ["#TF_ScoreBoard_AssistsLabel"] = "ASISTENCIAS:",
        ["#TF_ScoreBoard_DamageLabel"] = "DAÑO:",
        ["#TF_ScoreBoard_HealingLabel"] = "CURACIÓN:",
        ["#TF_FreezeCam_Killer"] = "TE ELIMINÓ",
        ["#TF_FreezeCam_Nemesis"] = "NÉMESIS",
        ["#TF_OK"] = "ACEPTAR",
        ["#TF_Cancel"] = "CANCELAR",
        ["#TF_Back"] = "ATRÁS",
        ["#TF_Close"] = "CERRAR",
        ["#TF_Save"] = "GUARDAR"
    };

    private static readonly object SyncLock = new();
    private static string? _indexedTf2Dir;
    private static ConcurrentDictionary<string, string>? _localTf2Tokens;

    public static void SetTf2Directory(string? tf2Dir)
    {
        if (string.IsNullOrWhiteSpace(tf2Dir) || !Directory.Exists(tf2Dir))
            return;

        lock (SyncLock)
        {
            if (string.Equals(_indexedTf2Dir, tf2Dir, StringComparison.OrdinalIgnoreCase))
                return;
            _indexedTf2Dir = tf2Dir;
            _localTf2Tokens = null;
        }
    }

    public static string? Resolve(string? rawToken, string? tf2Dir = null)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
            return rawToken;

        string trimmed = rawToken.Trim();
        if (!trimmed.StartsWith('#'))
            return rawToken;

        if (!string.IsNullOrWhiteSpace(tf2Dir))
            SetTf2Directory(tf2Dir);

        if (BuiltInTokens.TryGetValue(trimmed, out var builtIn))
            return builtIn;

        var localDict = EnsureLocalTokensLoaded();
        if (localDict != null)
        {
            string keyNoHash = trimmed[1..];
            if (localDict.TryGetValue(trimmed, out var localized) ||
                localDict.TryGetValue(keyNoHash, out localized))
            {
                return CleanLocalizedValue(localized);
            }
        }

        // Clean human-readable fallback instead of showing raw "#GameMenu_Foo"
        string clean = trimmed[1..];
        int underscoreIdx = clean.IndexOf('_');
        if (underscoreIdx > 0 && underscoreIdx < clean.Length - 1)
            clean = clean[(underscoreIdx + 1)..];
        return SplitCamelAndUnderscores(clean).ToUpperInvariant();
    }

    private static ConcurrentDictionary<string, string>? EnsureLocalTokensLoaded()
    {
        string? dir;
        lock (SyncLock)
        {
            if (_localTf2Tokens != null)
                return _localTf2Tokens;
            dir = _indexedTf2Dir;
        }

        if (string.IsNullOrWhiteSpace(dir))
            return null;

        var dict = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string resourceDir = Path.Combine(dir, "resource");
        string[] candidates =
        {
            Path.Combine(resourceDir, "tf_spanish.txt"),
            Path.Combine(resourceDir, "gameui_spanish.txt"),
            Path.Combine(resourceDir, "tf_english.txt"),
            Path.Combine(resourceDir, "gameui_english.txt")
        };

        foreach (var path in candidates)
        {
            if (!File.Exists(path))
                continue;
            try
            {
                string content = ReadVdfTextWithBom(path);
                ParseLocalizationPairs(content, dict);
            }
            catch
            {
                // Ignore malformed optional TF2 resource files
            }
        }

        lock (SyncLock)
        {
            _localTf2Tokens ??= dict;
            return _localTf2Tokens;
        }
    }

    private static string ReadVdfTextWithBom(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        return Encoding.UTF8.GetString(bytes);
    }

    private static void ParseLocalizationPairs(string text, ConcurrentDictionary<string, string> target)
    {
        int i = 0;
        int len = text.Length;
        while (i < len)
        {
            if (text[i] == '/' && i + 1 < len && text[i + 1] == '/')
            {
                int nl = text.IndexOf('\n', i);
                i = nl >= 0 ? nl + 1 : len;
                continue;
            }

            if (text[i] != '"')
            {
                i++;
                continue;
            }

            string? k = ReadQuoted(text, ref i);
            while (i < len && char.IsWhiteSpace(text[i])) i++;
            if (i < len && text[i] == '"')
            {
                string? v = ReadQuoted(text, ref i);
                if (!string.IsNullOrEmpty(k) && v != null && !k.Equals("Tokens", StringComparison.OrdinalIgnoreCase))
                {
                    target.TryAdd(k, v);
                    if (!k.StartsWith('#'))
                        target.TryAdd("#" + k, v);
                }
            }
        }
    }

    private static string? ReadQuoted(string text, ref int index)
    {
        if (index >= text.Length || text[index] != '"')
            return null;
        index++;
        var sb = new StringBuilder();
        while (index < text.Length)
        {
            char c = text[index++];
            if (c == '\\' && index < text.Length)
            {
                sb.Append(text[index++]);
                continue;
            }
            if (c == '"')
                break;
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static string CleanLocalizedValue(string value)
    {
        return value
            .Replace("&", string.Empty, StringComparison.Ordinal)
            .Replace("%s1", "PLAYER", StringComparison.OrdinalIgnoreCase)
            .Replace("%s2", "131", StringComparison.OrdinalIgnoreCase)
            .Trim();
    }

    private static string SplitCamelAndUnderscores(string input)
    {
        var sb = new StringBuilder(input.Length + 8);
        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            if (c == '_')
            {
                sb.Append(' ');
                continue;
            }
            if (i > 0 && char.IsUpper(c) && char.IsLower(input[i - 1]))
                sb.Append(' ');
            sb.Append(c);
        }
        return sb.ToString().Trim();
    }
}
