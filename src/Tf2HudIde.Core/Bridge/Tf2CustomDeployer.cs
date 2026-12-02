using System.Diagnostics;

namespace Tf2HudIde.Core.Bridge;

public sealed record DeployStatus(
    bool CustomFolderExists,
    bool IsLinked,
    string TargetPath,
    string? LinkTarget,
    string Message
);

public static class Tf2CustomDeployer
{
    public const string DefaultTf2CustomPath = @"C:\Program Files (x86)\Steam\steamapps\common\Team Fortress 2\tf\custom";

    public static DeployStatus InspectLink(string tf2CustomDir, string hudFolderName, string activeProjectPath)
    {
        if (string.IsNullOrWhiteSpace(activeProjectPath) || !Directory.Exists(activeProjectPath))
        {
            return new DeployStatus(Directory.Exists(tf2CustomDir), false,
                Path.Combine(tf2CustomDir, hudFolderName), null,
                "Abre o crea un proyecto HUD antes de vincularlo en tf/custom.");
        }

        if (!Directory.Exists(tf2CustomDir))
        {
            return new DeployStatus(false, false, Path.Combine(tf2CustomDir, hudFolderName), null,
                $"No existe la carpeta tf/custom: {tf2CustomDir}");
        }

        var linkPath = Path.Combine(tf2CustomDir, hudFolderName);
        if (!Directory.Exists(linkPath))
        {
            return new DeployStatus(true, false, linkPath, null,
                $"Listo para vincular '{hudFolderName}' en tf/custom.");
        }

        var info = new DirectoryInfo(linkPath);
        var target = info.LinkTarget;
        bool pointsHere = target != null &&
            string.Equals(Path.GetFullPath(target).TrimEnd('\\'), Path.GetFullPath(activeProjectPath).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

        return new DeployStatus(
            true,
            pointsHere,
            linkPath,
            target,
            pointsHere
                ? $"Vinculado a tf/custom/{hudFolderName}"
                : target != null
                    ? $"Existe enlace apuntando a: {target}"
                    : $"Existe carpeta física en tf/custom/{hudFolderName}");
    }

    public static (bool Success, string Message) CreateJunction(string tf2CustomDir, string hudFolderName, string activeProjectPath)
    {
        if (string.IsNullOrWhiteSpace(activeProjectPath) || !Directory.Exists(activeProjectPath))
            return (false, "Abre o crea primero un proyecto HUD válido.");

        if (!Directory.Exists(tf2CustomDir))
            return (false, $"No se encontró tf/custom en '{tf2CustomDir}'.");

        var linkPath = Path.Combine(tf2CustomDir, hudFolderName);
        if (Directory.Exists(linkPath))
        {
            var info = new DirectoryInfo(linkPath);
            if (info.LinkTarget != null)
            {
                if (string.Equals(Path.GetFullPath(info.LinkTarget).TrimEnd('\\'), Path.GetFullPath(activeProjectPath).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    return (true, $"El junction ya apunta a '{activeProjectPath}'.");
                Directory.Delete(linkPath);
            }
            else
            {
                return (false, $"Ya existe una carpeta real en '{linkPath}'. Muévela o usa otro nombre para no sobrescribir.");
            }
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c mklink /J \"{linkPath}\" \"{activeProjectPath}\"",
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var proc = Process.Start(psi);
            if (proc == null) return (false, "No se pudo ejecutar mklink.");
            var stdout = proc.StandardOutput.ReadToEnd();
            var stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit(5000);

            if (proc.ExitCode == 0)
                return (true, $"Junction creado: {linkPath} -> {activeProjectPath}");

            return (false, $"Error creando junction: {stderr} {stdout}".Trim());
        }
        catch (Exception ex)
        {
            return (false, $"Excepción al vincular en tf/custom: {ex.Message}");
        }
    }

    public static (bool Success, string Message) CopyTemplateToWorkspace(string templateRoot, string destinationRoot)
    {
        if (!Directory.Exists(templateRoot))
            return (false, $"No se encontró la plantilla base en '{templateRoot}'.");

        Directory.CreateDirectory(destinationRoot);
        foreach (var dir in Directory.GetDirectories(templateRoot, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(templateRoot, dir);
            Directory.CreateDirectory(Path.Combine(destinationRoot, rel));
        }
        foreach (var file in Directory.GetFiles(templateRoot, "*.*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(templateRoot, file);
            var dest = Path.Combine(destinationRoot, rel);
            File.Copy(file, dest, overwrite: true);
        }
        return (true, $"Copia de trabajo creada desde ToonHUD base en '{destinationRoot}'.");
    }
}
