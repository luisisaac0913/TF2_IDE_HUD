using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text.Json;
using Tf2HudIde.Core.Projects;

namespace Tf2HudIde.Core.Updates;

public enum UpdateSourceMode
{
    SourceGitBuild,
    ReleaseZip
}

public sealed record GitHubUpdateStatus(
    bool CheckedSuccessfully,
    bool IsUpdateAvailable,
    UpdateSourceMode Mode,
    string LocalVersionLabel,
    string RemoteVersionLabel,
    string SummaryMessage,
    string? DownloadUrl
);

/// <summary>
/// Checks and applies hybrid updates from <c>luisisaac0913/TF2_IDE_HUD</c>:
/// uses <c>git pull --ff-only</c> + <c>dotnet build</c> inside source checkouts,
/// or downloads the latest GitHub Release ZIP on standalone installs.
/// </summary>
public static class GitHubUpdaterService
{
    public const string RepoOwner = "luisisaac0913";
    public const string RepoName = "TF2_IDE_HUD";
    public const string BranchName = "main";

    public static bool IsSourceWorkspace(string ideRoot) =>
        Directory.Exists(Path.Combine(ideRoot, ".git")) &&
        File.Exists(Path.Combine(ideRoot, "Tf2HudIde.sln"));

    public static bool IsEditorRunning() =>
        Process.GetProcessesByName("Tf2HudIde").Length > 0;

    public static bool IsRunningInsideLauncher() =>
        Process.GetCurrentProcess().ProcessName.Equals("Tf2HudIde.Launcher", StringComparison.OrdinalIgnoreCase);

    public static string GetCurrentBranch(string ideRoot)
    {
        var gitExe = HudProjectManager.FindGitExecutable();
        if (gitExe != null && Directory.Exists(Path.Combine(ideRoot, ".git")))
        {
            var (exit, output) = RunProcessCapture(gitExe, "rev-parse --abbrev-ref HEAD", ideRoot);
            if (exit == 0 && !string.IsNullOrWhiteSpace(output))
            {
                var branch = output.Trim();
                if (!branch.Equals("HEAD", StringComparison.OrdinalIgnoreCase))
                    return branch;
            }
        }
        return BranchName;
    }

    public static string? GetLocalCommitHash(string ideRoot)
    {
        var gitExe = HudProjectManager.FindGitExecutable();
        if (gitExe != null && Directory.Exists(Path.Combine(ideRoot, ".git")))
        {
            var (exit, output) = RunProcessCapture(gitExe, "rev-parse HEAD", ideRoot);
            if (exit == 0 && !string.IsNullOrWhiteSpace(output))
                return output.Trim();
        }

        var verFile = Path.Combine(ideRoot, "version.txt");
        if (File.Exists(verFile))
            return File.ReadAllText(verFile).Trim();

        return null;
    }

    public static async Task<GitHubUpdateStatus> CheckForUpdatesAsync(
        string ideRoot,
        HttpMessageInvoker? httpOverride = null,
        CancellationToken ct = default)
    {
        bool isSource = IsSourceWorkspace(ideRoot);
        var mode = isSource ? UpdateSourceMode.SourceGitBuild : UpdateSourceMode.ReleaseZip;
        var branch = isSource ? GetCurrentBranch(ideRoot) : BranchName;
        var localFull = GetLocalCommitHash(ideRoot);
        var localShort = !string.IsNullOrWhiteSpace(localFull)
            ? (localFull.Length >= 7 ? localFull[..7] : localFull)
            : "sin-git";

        using var owned = httpOverride == null ? new HttpClient { Timeout = TimeSpan.FromSeconds(15) } : null;
        var client = httpOverride ?? owned!;

        try
        {
            if (isSource)
            {
                var commitUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/commits/{Uri.EscapeDataString(branch)}";
                using var req = new HttpRequestMessage(HttpMethod.Get, commitUrl);
                req.Headers.UserAgent.Add(new ProductInfoHeaderValue("Tf2HudStudioLauncher", "3.0"));
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

                using var resp = await client.SendAsync(req, ct);
                var body = await resp.Content.ReadAsStringAsync(ct);
                if (!resp.IsSuccessStatusCode)
                {
                    return new GitHubUpdateStatus(false, false, mode, localShort, "?",
                        $"Error consultando GitHub ({(int)resp.StatusCode}) en rama {branch}.", null);
                }

                return ParseCommitResponse(body, localFull, mode, branch);
            }
            else
            {
                var relUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";
                using var req = new HttpRequestMessage(HttpMethod.Get, relUrl);
                req.Headers.UserAgent.Add(new ProductInfoHeaderValue("Tf2HudStudioLauncher", "3.0"));
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

                using var resp = await client.SendAsync(req, ct);
                var body = await resp.Content.ReadAsStringAsync(ct);
                if (!resp.IsSuccessStatusCode)
                {
                    return new GitHubUpdateStatus(false, false, mode, localShort, "sin releases",
                        "No hay Release compilada publicada todavía en GitHub.", null);
                }

                return ParseReleaseResponse(body, localShort, mode);
            }
        }
        catch (Exception ex)
        {
            return new GitHubUpdateStatus(false, false, mode, localShort, "?",
                $"Sin conexión con GitHub: {ex.Message}", null);
        }
    }

    public static GitHubUpdateStatus ParseCommitResponse(string json, string? localFullHash, UpdateSourceMode mode, string? branchName = null)
    {
        var activeBranch = string.IsNullOrWhiteSpace(branchName) ? BranchName : branchName.Trim();
        using var doc = JsonDocument.Parse(json);
        var sha = doc.RootElement.GetProperty("sha").GetString() ?? string.Empty;
        var shortSha = sha.Length >= 7 ? sha[..7] : sha;
        var localShort = !string.IsNullOrWhiteSpace(localFullHash) && localFullHash.Length >= 7
            ? localFullHash[..7]
            : (localFullHash ?? "local");

        string msg = string.Empty;
        if (doc.RootElement.TryGetProperty("commit", out var commitObj) &&
            commitObj.TryGetProperty("message", out var msgProp))
        {
            msg = (msgProp.GetString() ?? string.Empty).Split('\n')[0].Trim();
        }

        bool updateAvailable = !string.IsNullOrWhiteSpace(sha) &&
                               !string.Equals(sha, localFullHash, StringComparison.OrdinalIgnoreCase);

        var summary = updateAvailable
            ? $"Actualización en '{activeBranch}' ({localShort} → {shortSha}): {msg}"
            : $"Estás al día en rama {activeBranch} ({shortSha}).";

        return new GitHubUpdateStatus(true, updateAvailable, mode, localShort, shortSha, summary, null);
    }

    public static GitHubUpdateStatus ParseReleaseResponse(string json, string localVersion, UpdateSourceMode mode)
    {
        using var doc = JsonDocument.Parse(json);
        var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "v0";
        string? zipUrl = null;

        if (doc.RootElement.TryGetProperty("assets", out var assets))
        {
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString() ?? string.Empty;
                if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    zipUrl = asset.GetProperty("browser_download_url").GetString();
                    break;
                }
            }
        }

        bool updateAvailable = !string.Equals(tag.TrimStart('v', 'V'), localVersion.TrimStart('v', 'V'), StringComparison.OrdinalIgnoreCase)
                               && !string.IsNullOrWhiteSpace(zipUrl);

        var summary = updateAvailable
            ? $"Nueva Release disponible: {tag} (actual: {localVersion})."
            : $"Estás en la versión {tag}.";

        return new GitHubUpdateStatus(true, updateAvailable, mode, localVersion, tag, summary, zipUrl);
    }

    public static async Task<(bool Success, string Message)> ApplyUpdateAsync(
        string ideRoot,
        GitHubUpdateStatus status,
        IProgress<string>? log = null,
        HttpMessageInvoker? httpOverride = null,
        CancellationToken ct = default)
    {
        if (IsEditorRunning())
        {
            return (false, "Cierra primero todas las ventanas abiertas de Tf2HudIde.exe para actualizar sin bloqueos de archivos.");
        }

        if (status.Mode == UpdateSourceMode.SourceGitBuild)
        {
            var gitExe = HudProjectManager.FindGitExecutable();
            if (gitExe == null)
                return (false, "No se encontró git.exe (Visual Studio o PATH) para ejecutar git pull.");

            var branch = GetCurrentBranch(ideRoot);
            log?.Report($"> git pull --ff-only origin {branch}");
            var (gitExit, gitOut) = await Task.Run(() => RunProcessCapture(gitExe, $"pull --ff-only origin {branch}", ideRoot), ct);
            if (!string.IsNullOrWhiteSpace(gitOut)) log?.Report(gitOut.Trim());
            if (gitExit != 0)
                return (false, $"Error en git pull (código {gitExit}). Revisa cambios locales.");

            // Avoid MSB3027 lock when the updater itself is running from Tf2HudIde.Launcher.exe:
            // compile the closed Editor project first; Launcher self-rebuilds after releasing its own lock.
            bool inLauncher = IsRunningInsideLauncher();
            var targetProject = inLauncher ? "src\\Tf2HudIde.App\\Tf2HudIde.App.csproj" : "Tf2HudIde.sln";
            log?.Report($"> dotnet build \"{targetProject}\" -c Release --nologo --disable-build-servers");
            var (buildExit, buildOut) = await Task.Run(() =>
                RunProcessCapture("dotnet", $"build \"{targetProject}\" -c Release --nologo --disable-build-servers", ideRoot), ct);
            if (!string.IsNullOrWhiteSpace(buildOut)) log?.Report(buildOut.Trim());
            if (buildExit != 0)
                return (false, $"Error compilando actualización (código {buildExit}).");

            var newHead = GetLocalCommitHash(ideRoot);
            if (!string.IsNullOrEmpty(newHead))
                File.WriteAllText(Path.Combine(ideRoot, "version.txt"), newHead);

            return (true, inLauncher
                ? "Editor actualizado y compilado. Reiniciando Launcher para finalizar..."
                : "Actualización descargada desde GitHub y compilada en Release correctamente.");
        }

        if (string.IsNullOrWhiteSpace(status.DownloadUrl))
            return (false, "No se encontró un paquete .ZIP compilado en la Release de GitHub.");

        var tempZip = Path.Combine(Path.GetTempPath(), $"tf2hudide_upd_{Guid.NewGuid():N}.zip");
        var tempStage = Path.Combine(Path.GetTempPath(), $"tf2hudide_stage_{Guid.NewGuid():N}");
        try
        {
            log?.Report($"> Descargando {status.DownloadUrl}");
            using var owned = httpOverride == null ? new HttpClient { Timeout = TimeSpan.FromMinutes(3) } : null;
            var client = httpOverride ?? owned!;
            using var req = new HttpRequestMessage(HttpMethod.Get, status.DownloadUrl);
            req.Headers.UserAgent.Add(new ProductInfoHeaderValue("Tf2HudStudioLauncher", "3.0"));
            using var resp = await client.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();
            await using (var fs = File.Create(tempZip))
                await resp.Content.CopyToAsync(fs, ct);

            ZipFile.ExtractToDirectory(tempZip, tempStage, overwriteFiles: true);
            var sourceRoot = tempStage;
            if (Directory.GetFiles(tempStage).Length == 0)
            {
                var subDirs = Directory.GetDirectories(tempStage);
                if (subDirs.Length == 1)
                    sourceRoot = subDirs[0];
            }

            bool inLauncher = IsRunningInsideLauncher();
            var pendingDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Tf2HudIde", "pending-update");
            if (Directory.Exists(pendingDir))
                Directory.Delete(pendingDir, recursive: true);

            foreach (var file in Directory.GetFiles(sourceRoot, "*.*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(sourceRoot, file).Replace('\\', '/');
                if (rel.StartsWith("projects/", StringComparison.OrdinalIgnoreCase) ||
                    rel.Equals("ide-projects.json", StringComparison.OrdinalIgnoreCase))
                    continue;

                var dest = Path.GetFullPath(Path.Combine(ideRoot, rel.Replace('/', Path.DirectorySeparatorChar)));
                var rootFull = Path.GetFullPath(ideRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!dest.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
                    continue;

                var destDir = Path.GetDirectoryName(dest);
                if (!string.IsNullOrEmpty(destDir)) Directory.CreateDirectory(destDir);

                if (inLauncher && (rel.Contains("Tf2HudIde.Launcher", StringComparison.OrdinalIgnoreCase) ||
                                   rel.EndsWith("Tf2HudIde.Core.dll", StringComparison.OrdinalIgnoreCase)))
                {
                    var stageDest = Path.Combine(pendingDir, rel.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(stageDest)!);
                    File.Copy(file, stageDest, overwrite: true);
                    continue;
                }

                try
                {
                    File.Copy(file, dest, overwrite: true);
                }
                catch (IOException) when (inLauncher)
                {
                    var stageDest = Path.Combine(pendingDir, rel.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(stageDest)!);
                    File.Copy(file, stageDest, overwrite: true);
                }
            }

            File.WriteAllText(Path.Combine(ideRoot, "version.txt"), status.RemoteVersionLabel);
            return (true, $"Release {status.RemoteVersionLabel} instalada correctamente.");
        }
        catch (Exception ex)
        {
            return (false, $"Error descargando o extrayendo actualización: {ex.Message}");
        }
        finally
        {
            if (File.Exists(tempZip)) File.Delete(tempZip);
            if (Directory.Exists(tempStage)) Directory.Delete(tempStage, recursive: true);
        }
    }

    /// <summary>
    /// Spawns a detached helper process that waits for <paramref name="launcherPid"/> to exit,
    /// swaps any staged locked files (or rebuilds <c>Tf2HudIde.Launcher.csproj</c>), and relaunches.
    /// </summary>
    public static void ScheduleLauncherRebuildAndRestart(string ideRoot, int launcherPid, UpdateSourceMode mode = UpdateSourceMode.SourceGitBuild)
    {
        var launcherProj = Path.Combine(ideRoot, "src", "Tf2HudIde.Launcher", "Tf2HudIde.Launcher.csproj");
        var sourceLauncherExe = Path.Combine(ideRoot, "src", "Tf2HudIde.Launcher", "bin", "Release", "net11.0-windows", "Tf2HudIde.Launcher.exe");
        var rootLauncherExe = Path.Combine(ideRoot, "Tf2HudIde.Launcher.exe");
        var launcherExe = File.Exists(rootLauncherExe) ? rootLauncherExe : sourceLauncherExe;

        var pendingDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Tf2HudIde", "pending-update");

        var escapedRoot = ideRoot.Replace("'", "''");
        var escapedProj = launcherProj.Replace("'", "''");
        var escapedExe = launcherExe.Replace("'", "''");
        var escapedPending = pendingDir.Replace("'", "''");

        string actionStep = mode == UpdateSourceMode.ReleaseZip
            ? $@"
if (Test-Path '{escapedPending}') {{
  Get-ChildItem '{escapedPending}' -Recurse -File | ForEach-Object {{
    $rel = $_.FullName.Substring('{escapedPending}'.Length).TrimStart('\','/')
    $dest = Join-Path '{escapedRoot}' $rel
    New-Item -ItemType Directory -Force -Path (Split-Path $dest -Parent) | Out-Null
    Copy-Item $_.FullName $dest -Force
  }}
  Remove-Item '{escapedPending}' -Recurse -Force -ErrorAction SilentlyContinue
}}"
            : $"dotnet build '{escapedProj}' -c Release --nologo --disable-build-servers | Out-Null";

        var script = $@"
$p = Get-Process -Id {launcherPid} -ErrorAction SilentlyContinue
if ($p) {{ $p.WaitForExit(8000) | Out-Null }}
Start-Sleep -Milliseconds 300
{actionStep}
if (Test-Path '{escapedExe}') {{ Start-Process -FilePath '{escapedExe}' -ArgumentList '--handoff' }}
";
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
        Process.Start(new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -WindowStyle Hidden -EncodedCommand {encoded}",
            UseShellExecute = false,
            CreateNoWindow = true
        });
    }

    private static (int ExitCode, string Output) RunProcessCapture(string fileName, string arguments, string workDir)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                WorkingDirectory = workDir,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc == null) return (-1, "No se pudo iniciar proceso.");
            var errTask = proc.StandardError.ReadToEndAsync();
            string stdout = proc.StandardOutput.ReadToEnd();
            string stderr = errTask.GetAwaiter().GetResult();
            proc.WaitForExit();
            var combined = string.Join(Environment.NewLine, new[] { stdout, stderr }.Where(s => !string.IsNullOrWhiteSpace(s)));
            return (proc.ExitCode, combined);
        }
        catch (Exception ex)
        {
            return (-1, ex.Message);
        }
    }
}
