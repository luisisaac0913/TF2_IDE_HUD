using System.Text.Json;
using System.Text.Json.Serialization;
using Tf2HudIde.Core.Bridge;
using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.Core.Projects;

public enum HudEditorMode
{
    BasicVisual,
    AdvancedCode
}

public sealed record HudProjectRecord(
    string Name,
    string Path,
    HudEditorMode Mode,
    DateTime LastOpenedUtc
);

public sealed class HudProjectManager
{
    private readonly string _registryPath;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public HudProjectManager(string ideRoot)
    {
        _registryPath = System.IO.Path.Combine(ideRoot, "ide-projects.json");
    }

    public List<HudProjectRecord> LoadRecentProjects()
    {
        if (!File.Exists(_registryPath))
            return [];

        try
        {
            var json = File.ReadAllText(_registryPath);
            var list = JsonSerializer.Deserialize<List<HudProjectRecord>>(json, JsonOptions) ?? [];
            return list
                .Where(p => Directory.Exists(p.Path))
                .OrderByDescending(p => p.LastOpenedUtc)
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    public void SaveAll(List<HudProjectRecord> projects)
    {
        var dir = System.IO.Path.GetDirectoryName(_registryPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(projects, JsonOptions);
        File.WriteAllText(_registryPath, json);
    }

    public HudProjectRecord RegisterOrUpdate(string name, string path, HudEditorMode? modeOverride = null)
    {
        var fullPath = System.IO.Path.GetFullPath(path).TrimEnd('\\', '/');
        var list = LoadRecentProjects();
        var existing = list.FirstOrDefault(p =>
            string.Equals(System.IO.Path.GetFullPath(p.Path).TrimEnd('\\', '/'), fullPath, StringComparison.OrdinalIgnoreCase));

        var resolvedMode = modeOverride ?? existing?.Mode ?? HudEditorMode.AdvancedCode;
        var updated = new HudProjectRecord(name, fullPath, resolvedMode, DateTime.UtcNow);

        list.RemoveAll(p =>
            string.Equals(System.IO.Path.GetFullPath(p.Path).TrimEnd('\\', '/'), fullPath, StringComparison.OrdinalIgnoreCase));
        list.Insert(0, updated);
        if (list.Count > 15)
            list = list.Take(15).ToList();

        SaveAll(list);
        return updated;
    }

    public void RemoveFromRecent(string path)
    {
        var fullPath = System.IO.Path.GetFullPath(path).TrimEnd('\\', '/');
        var list = LoadRecentProjects();
        list.RemoveAll(p =>
            string.Equals(System.IO.Path.GetFullPath(p.Path).TrimEnd('\\', '/'), fullPath, StringComparison.OrdinalIgnoreCase));
        SaveAll(list);
    }

    public HudEditorMode GetProjectMode(string path)
    {
        var fullPath = System.IO.Path.GetFullPath(path).TrimEnd('\\', '/');
        var match = LoadRecentProjects().FirstOrDefault(p =>
            string.Equals(System.IO.Path.GetFullPath(p.Path).TrimEnd('\\', '/'), fullPath, StringComparison.OrdinalIgnoreCase));
        return match?.Mode ?? HudEditorMode.AdvancedCode;
    }

    public void SetProjectMode(string path, HudEditorMode mode)
    {
        var fullPath = System.IO.Path.GetFullPath(path).TrimEnd('\\', '/');
        var name = System.IO.Path.GetFileName(fullPath);
        RegisterOrUpdate(name, fullPath, mode);
    }

    public (bool Success, string Message, HudProjectRecord? Project) CreateNewHudProject(
        string templateRoot,
        string destinationRoot,
        string hudName,
        HudEditorMode mode)
    {
        var sanitizedName = SanitizeHudName(hudName);
        if (string.IsNullOrWhiteSpace(sanitizedName))
            return (false, "El nombre del HUD no es válido.", null);

        if (!Directory.Exists(templateRoot))
            return (false, $"No se encontró la plantilla base en '{templateRoot}'.", null);

        if (string.IsNullOrWhiteSpace(destinationRoot))
            return (false, "La carpeta destino no es válida.", null);

        var fullTpl = System.IO.Path.GetFullPath(templateRoot).TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar;
        var fullDest = System.IO.Path.GetFullPath(destinationRoot).TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar;
        if (fullDest.StartsWith(fullTpl, StringComparison.OrdinalIgnoreCase) ||
            fullTpl.StartsWith(fullDest, StringComparison.OrdinalIgnoreCase))
        {
            return (false, "La carpeta destino no puede sobrescribir ni contener la plantilla base de solo lectura.", null);
        }

        var (ok, copyMsg) = Tf2CustomDeployer.CopyTemplateToWorkspace(templateRoot, destinationRoot);
        if (!ok)
            return (false, copyMsg, null);

        // Update info.vdf with the new HUD name while preserving ui_version
        var infoPath = System.IO.Path.Combine(destinationRoot, "info.vdf");
        if (File.Exists(infoPath))
        {
            var doc = VdfParser.ParseFile(infoPath);
            if (doc.PrimarySection != null)
            {
                doc.PrimarySection.Key = sanitizedName;
                doc.PrimarySection.KeyRaw = $"\"{sanitizedName}\"";
                File.WriteAllText(infoPath, doc.ToText());
            }
        }
        else
        {
            File.WriteAllText(infoPath, $"\"{sanitizedName}\"\r\n{{\r\n\t\"ui_version\"\t\"3\"\r\n}}\r\n");
        }

        var record = RegisterOrUpdate(sanitizedName, destinationRoot, mode);
        return (true, $"HUD '{sanitizedName}' creado en '{destinationRoot}'.", record);
    }

    public static string LocateIdeRoot(string? startDirectory = null)
    {
        var dir = startDirectory ?? AppContext.BaseDirectory;
        for (int i = 0; i < 7 && dir != null; i++)
        {
            if (Directory.Exists(System.IO.Path.Combine(dir, "templates", "toonhud-base")))
                return dir;
            dir = Directory.GetParent(dir)?.FullName;
        }
        return @"c:\Users\luisi\Downloads\tf2-hud-ide";
    }

    public static string? FindGitExecutable()
    {
        string[] candidates =
        [
            "git.exe",
            @"C:\Program Files\Git\cmd\git.exe",
            @"C:\Program Files\Git\bin\git.exe",
            @"C:\Program Files\Microsoft Visual Studio\18\Community\Common7\IDE\CommonExtensions\Microsoft\TeamFoundation\Team Explorer\Git\cmd\git.exe",
            @"C:\Program Files\Microsoft Visual Studio\2022\Community\Common7\IDE\CommonExtensions\Microsoft\TeamFoundation\Team Explorer\Git\cmd\git.exe"
        ];

        foreach (var c in candidates)
        {
            if (c.Equals("git.exe", StringComparison.OrdinalIgnoreCase))
            {
                var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
                foreach (var segment in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var probe = System.IO.Path.Combine(segment.Trim(), "git.exe");
                    if (File.Exists(probe)) return probe;
                }
            }
            else if (File.Exists(c))
            {
                return c;
            }
        }
        return null;
    }

    public static string SanitizeHudName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var invalid = System.IO.Path.GetInvalidFileNameChars();
        var cleaned = new string(raw.Trim().Where(c => !invalid.Contains(c) && c != '"').ToArray()).Trim().Trim('.');
        if (string.IsNullOrWhiteSpace(cleaned)) return string.Empty;

        string[] reserved =
        [
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
        ];
        return reserved.Contains(cleaned, StringComparer.OrdinalIgnoreCase) ? cleaned + "_hud" : cleaned;
    }

    public static (bool Success, string Message) InitializeLocalGitRepo(string projectRoot)
    {
        var gitExe = FindGitExecutable();
        if (gitExe == null)
            return (false, "git.exe no encontrado; el HUD se creó sin repositorio Git.");

        if (Directory.Exists(System.IO.Path.Combine(projectRoot, ".git")))
            return (true, "El proyecto ya cuenta con repositorio Git.");

        try
        {
            File.WriteAllText(System.IO.Path.Combine(projectRoot, ".gitignore"), "*.zip\r\n*.log\r\nThumbs.db\r\n.DS_Store\r\n");
            var (initCode, initOut) = RunGit(gitExe, "init -b main", projectRoot);
            if (initCode != 0)
                return (false, $"Error en git init ({initCode}): {initOut}".Trim());

            var (addCode, addOut) = RunGit(gitExe, "add .", projectRoot);
            if (addCode != 0)
                return (false, $"Error en git add ({addCode}): {addOut}".Trim());

            var (commitCode, commitOut) = RunGit(gitExe, "commit -m \"Initial HUD commit\"", projectRoot);
            if (commitCode != 0)
            {
                // Fallback author identity when local machine has no global user.name/user.email configured
                (commitCode, commitOut) = RunGit(gitExe,
                    "-c user.name=\"TF2 HUD Studio\" -c user.email=\"hud@local\" commit -m \"Initial HUD commit\"",
                    projectRoot);
                if (commitCode != 0)
                    return (false, $"Git inicializado, pero falló commit inicial ({commitCode}): {commitOut}".Trim());
            }

            return (true, "Repositorio Git local inicializado en rama main.");
        }
        catch (Exception ex)
        {
            return (false, $"No se pudo inicializar Git: {ex.Message}");
        }
    }

    private static (int ExitCode, string Output) RunGit(string gitExe, string args, string workDir)
    {
        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = gitExe,
            Arguments = args,
            WorkingDirectory = workDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using var p = System.Diagnostics.Process.Start(psi);
        if (p == null) return (-1, "No se pudo iniciar git.exe");
        var errTask = p.StandardError.ReadToEndAsync();
        string stdout = p.StandardOutput.ReadToEnd();
        string stderr = errTask.GetAwaiter().GetResult();
        p.WaitForExit();
        return (p.ExitCode, string.Join(" ", new[] { stdout, stderr }.Where(s => !string.IsNullOrWhiteSpace(s))));
    }
}
