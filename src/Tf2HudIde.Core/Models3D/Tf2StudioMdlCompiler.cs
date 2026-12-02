using System.Diagnostics;

namespace Tf2HudIde.Core.Models3D;

/// <summary>
/// Locates Valve's studiomdl.exe inside the local TF2 installation (bin/x64 or bin/)
/// and compiles .qc + .smd/.dmx source meshes directly into TF2 .mdl/.vvd/.dx90.vtx binaries.
/// </summary>
public static class Tf2StudioMdlCompiler
{
    public static string? LocateStudioMdl(string? tf2Dir)
    {
        if (string.IsNullOrWhiteSpace(tf2Dir) || !Directory.Exists(tf2Dir))
            return null;

        var gameRoot = Directory.GetParent(tf2Dir.TrimEnd('\\', '/'))?.FullName ?? tf2Dir;
        string[] candidates =
        [
            Path.Combine(gameRoot, "bin", "x64", "studiomdl.exe"),
            Path.Combine(gameRoot, "bin", "studiomdl.exe")
        ];

        return candidates.FirstOrDefault(File.Exists);
    }

    public static string? LocateHlmv(string? tf2Dir)
    {
        if (string.IsNullOrWhiteSpace(tf2Dir) || !Directory.Exists(tf2Dir))
            return null;

        var gameRoot = Directory.GetParent(tf2Dir.TrimEnd('\\', '/'))?.FullName ?? tf2Dir;
        string[] candidates =
        [
            Path.Combine(gameRoot, "bin", "x64", "hlmv.exe"),
            Path.Combine(gameRoot, "bin", "hlmv.exe")
        ];

        return candidates.FirstOrDefault(File.Exists);
    }

    public static (bool Success, string Log, string? OutputMdlPath) CompileQc(string tf2Dir, string qcFilePath, string outputModRoot)
    {
        var studioMdl = LocateStudioMdl(tf2Dir);
        if (studioMdl == null)
            return (false, "No se encontró studiomdl.exe en la carpeta bin/ de Team Fortress 2.", null);

        if (!File.Exists(qcFilePath))
            return (false, $"No se encontró el archivo .qc: {qcFilePath}", null);

        string qcText = File.ReadAllText(qcFilePath);
        string? declaredModelName = ParseModelNameFromQc(qcText);

        var psi = new ProcessStartInfo
        {
            FileName = studioMdl,
            Arguments = $"-nop4 -game \"{tf2Dir}\" \"{qcFilePath}\"",
            WorkingDirectory = Path.GetDirectoryName(qcFilePath)!,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var proc = Process.Start(psi);
        if (proc == null)
            return (false, "No se pudo iniciar studiomdl.exe.", null);

        var errTask = proc.StandardError.ReadToEndAsync();
        string stdout = proc.StandardOutput.ReadToEnd();
        string stderr = errTask.GetAwaiter().GetResult();
        proc.WaitForExit(30000);

        string fullLog = string.Join(Environment.NewLine, new[] { stdout, stderr }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (proc.ExitCode != 0)
            return (false, $"studiomdl.exe falló (código {proc.ExitCode}):\n{fullLog}", null);

        string? expectedMdl = declaredModelName != null
            ? Path.Combine(tf2Dir, "models", declaredModelName.Replace('/', Path.DirectorySeparatorChar))
            : null;
        if (expectedMdl == null || !File.Exists(expectedMdl))
            return (true, $"Compilado con éxito.\n{fullLog}", expectedMdl);

        var stem = Path.GetFileNameWithoutExtension(expectedMdl);
        var srcDir = Path.GetDirectoryName(expectedMdl)!;
        var destDir = Path.Combine(outputModRoot, "models", "imported");
        Directory.CreateDirectory(destDir);

        string? copiedMdl = null;
        foreach (var ext in new[] { ".mdl", ".vvd", ".dx90.vtx", ".dx80.vtx", ".sw.vtx", ".phy" })
        {
            var src = Path.Combine(srcDir, stem + ext);
            if (!File.Exists(src)) continue;
            var dst = Path.Combine(destDir, stem + ext);
            File.Copy(src, dst, overwrite: true);
            if (ext == ".mdl") copiedMdl = dst;
        }

        return (true, $"Modelo compilado e importado: {copiedMdl}\n{fullLog}", copiedMdl);
    }

    public static string? ParseModelNameFromQc(string qcContent)
    {
        foreach (var raw in qcContent.Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith("$modelname", StringComparison.OrdinalIgnoreCase)) continue;
            var rest = line["$modelname".Length..].Trim().Trim('"');
            return rest.Replace('\\', '/');
        }
        return null;
    }
}
