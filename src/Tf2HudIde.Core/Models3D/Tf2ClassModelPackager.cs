using System.Text.Json;
using System.Text.Json.Serialization;
using Tf2HudIde.Core.Packaging;

namespace Tf2HudIde.Core.Models3D;

public enum Tf2ClassTarget
{
    Scout,
    Soldier,
    Pyro,
    Demo,
    Heavy,
    Engineer,
    Medic,
    Sniper,
    Spy
}

public sealed record Tf2ModManifest(
    string ModName,
    Tf2ClassTarget TargetClass,
    string? PrimaryModelRelativePath,
    bool ReplaceHwmHighPoly,
    DateTime UpdatedUtc
);

/// <summary>
/// Manages TF2 3D Character replacement mod projects: stores manifest, copies imported Workshop
/// models/materials into exact TF2 class paths (models/player/<class>.mdl), and packages into .VPK.
/// </summary>
public static class Tf2ClassModelPackager
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static readonly IReadOnlyDictionary<Tf2ClassTarget, string> ClassInternalNames = new Dictionary<Tf2ClassTarget, string>
    {
        [Tf2ClassTarget.Scout] = "scout",
        [Tf2ClassTarget.Soldier] = "soldier",
        [Tf2ClassTarget.Pyro] = "pyro",
        [Tf2ClassTarget.Demo] = "demo",
        [Tf2ClassTarget.Heavy] = "heavy",
        [Tf2ClassTarget.Engineer] = "engineer",
        [Tf2ClassTarget.Medic] = "medic",
        [Tf2ClassTarget.Sniper] = "sniper",
        [Tf2ClassTarget.Spy] = "spy"
    };

    public static string GetManifestPath(string projectRoot) => Path.Combine(projectRoot, "tf2ide-mod.json");

    public static bool IsModelModProject(string? projectRoot) =>
        !string.IsNullOrWhiteSpace(projectRoot) && File.Exists(GetManifestPath(projectRoot));

    public static Tf2ModManifest? LoadManifest(string projectRoot)
    {
        var path = GetManifestPath(projectRoot);
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<Tf2ModManifest>(File.ReadAllText(path), JsonOpts);
        }
        catch
        {
            return null;
        }
    }

    public static void SaveManifest(string projectRoot, Tf2ModManifest manifest)
    {
        Directory.CreateDirectory(projectRoot);
        File.WriteAllText(GetManifestPath(projectRoot), JsonSerializer.Serialize(manifest, JsonOpts));
    }

    public static (bool Success, string Message, string? ImportedMdlPath) ImportCompiledModelPackage(
        string projectRoot,
        string sourceMdlOrFolder)
    {
        if (string.IsNullOrWhiteSpace(sourceMdlOrFolder))
            return (false, "Ruta inválida.", null);

        string? srcMdl = File.Exists(sourceMdlOrFolder) && sourceMdlOrFolder.EndsWith(".mdl", StringComparison.OrdinalIgnoreCase)
            ? sourceMdlOrFolder
            : Directory.Exists(sourceMdlOrFolder)
                ? Directory.EnumerateFiles(sourceMdlOrFolder, "*.mdl", SearchOption.AllDirectories).FirstOrDefault()
                : null;

        if (srcMdl == null || !File.Exists(srcMdl))
            return (false, "No se encontró ningún archivo .mdl compilado en la ruta seleccionada.", null);

        var srcDir = Path.GetDirectoryName(srcMdl)!;
        var stem = Path.GetFileNameWithoutExtension(srcMdl);
        var importedDir = Path.Combine(projectRoot, "models", "imported");
        Directory.CreateDirectory(importedDir);

        string? destMdl = null;
        foreach (var ext in new[] { ".mdl", ".vvd", ".dx90.vtx", ".dx80.vtx", ".sw.vtx", ".phy" })
        {
            var candidate = Path.Combine(srcDir, stem + ext);
            if (!File.Exists(candidate)) continue;
            var dst = Path.Combine(importedDir, stem + ext);
            File.Copy(candidate, dst, overwrite: true);
            if (ext == ".mdl") destMdl = dst;
        }

        // Also locate and mirror any accompanying materials/ folder from the workshop download
        var scanParent = FindMaterialsRoot(srcDir);
        if (scanParent != null)
        {
            var dstMats = Path.Combine(projectRoot, "materials");
            foreach (var matFile in Directory.EnumerateFiles(scanParent, "*.*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(scanParent, matFile);
                var dst = Path.Combine(dstMats, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Copy(matFile, dst, overwrite: true);
            }
        }

        var existing = LoadManifest(projectRoot);
        SaveManifest(projectRoot, new Tf2ModManifest(
            existing?.ModName ?? Path.GetFileName(projectRoot),
            existing?.TargetClass ?? Tf2ClassTarget.Scout,
            destMdl != null ? Path.GetRelativePath(projectRoot, destMdl).Replace('\\', '/') : null,
            existing?.ReplaceHwmHighPoly ?? true,
            DateTime.UtcNow));

        return (true, $"Modelo '{stem}.mdl' importado con sus materiales.", destMdl);
    }

    public static (bool Success, string Message, string? VpkPath) BuildAndDeployClassReplacementVpk(
        string projectRoot,
        Tf2ClassTarget targetClass,
        string outputVpkPath,
        bool includeHwm = true)
    {
        var manifest = LoadManifest(projectRoot);
        var relMdl = manifest?.PrimaryModelRelativePath;
        var primaryMdl = !string.IsNullOrWhiteSpace(relMdl)
            ? Path.Combine(projectRoot, relMdl.Replace('/', Path.DirectorySeparatorChar))
            : Directory.EnumerateFiles(projectRoot, "*.mdl", SearchOption.AllDirectories).FirstOrDefault();

        if (primaryMdl == null || !File.Exists(primaryMdl))
            return (false, "Importa primero un modelo .mdl antes de empaquetar.", null);

        var className = ClassInternalNames[targetClass];
        var stageDir = Path.Combine(Path.GetTempPath(), "tf2mod_stage_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var srcDir = Path.GetDirectoryName(primaryMdl)!;
            var stem = Path.GetFileNameWithoutExtension(primaryMdl);

            var destPlayerDir = Path.Combine(stageDir, "models", "player");
            Directory.CreateDirectory(destPlayerDir);
            CopyCompanionFiles(srcDir, stem, destPlayerDir, className);

            if (includeHwm)
            {
                var destHwmDir = Path.Combine(stageDir, "models", "player", "hwm");
                Directory.CreateDirectory(destHwmDir);
                CopyCompanionFiles(srcDir, stem, destHwmDir, className);
            }

            var projMats = Path.Combine(projectRoot, "materials");
            if (Directory.Exists(projMats))
            {
                foreach (var f in Directory.EnumerateFiles(projMats, "*.*", SearchOption.AllDirectories))
                {
                    var rel = Path.GetRelativePath(projMats, f);
                    var dst = Path.Combine(stageDir, "materials", rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                    File.Copy(f, dst, overwrite: true);
                }
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputVpkPath))!);
            var (vpkOk, _, vpkMsg) = VpkWriter.ExportToVpk(stageDir, outputVpkPath);
            if (!vpkOk)
                return (false, vpkMsg, null);

            SaveManifest(projectRoot, new Tf2ModManifest(
                manifest?.ModName ?? Path.GetFileName(projectRoot),
                targetClass,
                relMdl,
                includeHwm,
                DateTime.UtcNow));

            return (true, $"Mod empaquetado como reemplazo de '{targetClass}' en {Path.GetFileName(outputVpkPath)} (Nota: en servidores Valve Casual con sv_pure 1 los modelos personalizados pueden desactivarse; funciona al 100% en servidores comunitarios/itemtest).", outputVpkPath);
        }
        finally
        {
            if (Directory.Exists(stageDir))
            {
                foreach (var f in Directory.GetFiles(stageDir, "*", SearchOption.AllDirectories))
                    File.SetAttributes(f, FileAttributes.Normal);
                Directory.Delete(stageDir, true);
            }
        }
    }

    private static void CopyCompanionFiles(string srcDir, string srcStem, string destDir, string targetStem)
    {
        foreach (var ext in new[] { ".mdl", ".vvd", ".dx90.vtx", ".dx80.vtx", ".sw.vtx", ".phy" })
        {
            var src = Path.Combine(srcDir, srcStem + ext);
            if (File.Exists(src))
                File.Copy(src, Path.Combine(destDir, targetStem + ext), overwrite: true);
        }
    }

    private static string? FindMaterialsRoot(string startDir)
    {
        var cur = new DirectoryInfo(startDir);
        for (int i = 0; i < 4 && cur != null; i++, cur = cur.Parent)
        {
            var mats = Path.Combine(cur.FullName, "materials");
            if (Directory.Exists(mats))
                return mats;
        }
        return null;
    }
}
