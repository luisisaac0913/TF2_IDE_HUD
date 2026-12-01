namespace Tf2HudIde.Core.Projects;

public sealed record EditorLaunchOptions(
    string? ProjectPath,
    HudEditorMode? ExplicitMode,
    bool OpenEmpty,
    bool OpenGuides,
    string? AutoLinkHudName,
    string? RenderGuideOutDir,
    string? SimulateHudReportPath = null
)
{
    public static EditorLaunchOptions Parse(string[] args)
    {
        string? projectPath = null;
        HudEditorMode? mode = null;
        bool openEmpty = false;
        bool openGuides = false;
        string? autoLinkName = null;
        string? renderDir = null;
        string? simulateHudReportPath = null;

        for (int i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg.Equals("--project", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                projectPath = args[++i];
            }
            else if (arg.Equals("--mode", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                if (Enum.TryParse<HudEditorMode>(args[++i], ignoreCase: true, out var parsedMode))
                    mode = parsedMode;
            }
            else if (arg.Equals("--autolink", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                autoLinkName = args[++i];
            }
            else if (arg.Equals("--empty", StringComparison.OrdinalIgnoreCase))
            {
                openEmpty = true;
            }
            else if (arg.Equals("--guides", StringComparison.OrdinalIgnoreCase))
            {
                openGuides = true;
            }
            else if (arg.Equals("--render-guide", StringComparison.OrdinalIgnoreCase))
            {
                renderDir = i + 1 < args.Length ? args[++i] : Path.Combine(AppContext.BaseDirectory, "guide-screenshots");
            }
            else if (arg.Equals("--simulate-hud", StringComparison.OrdinalIgnoreCase))
            {
                simulateHudReportPath = i + 1 < args.Length ? args[++i] : Path.Combine(Path.GetTempPath(), "tf2-hud-e2e-report.md");
            }
            else if (!arg.StartsWith("--", StringComparison.Ordinal) && Directory.Exists(arg) && projectPath == null)
            {
                projectPath = arg;
            }
        }

        if (string.IsNullOrWhiteSpace(projectPath) && !openGuides && renderDir == null && simulateHudReportPath == null)
            openEmpty = true;

        return new EditorLaunchOptions(projectPath, mode, openEmpty, openGuides, autoLinkName, renderDir, simulateHudReportPath);
    }

    public string BuildCliArguments()
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(ProjectPath))
        {
            parts.Add($"--project \"{ProjectPath}\"");
            if (ExplicitMode.HasValue)
                parts.Add($"--mode {ExplicitMode.Value}");
            if (!string.IsNullOrWhiteSpace(AutoLinkHudName))
                parts.Add($"--autolink \"{AutoLinkHudName}\"");
        }
        else if (OpenGuides)
        {
            parts.Add("--guides");
        }
        else
        {
            parts.Add("--empty");
        }
        return string.Join(' ', parts);
    }
}
