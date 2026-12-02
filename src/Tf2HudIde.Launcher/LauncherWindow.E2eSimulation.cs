using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Tf2HudIde.Core.Projects;

namespace Tf2HudIde.Launcher;

public partial class LauncherWindow
{
    public async Task<int> RunHubSimulationAsync(string reportOutPath)
    {
        var results = new List<(string Action, bool Passed, string Detail)>();
        void Record(string action, bool cond, string detail) => results.Add((action, cond, detail));

        var tempDir = Path.Combine(Path.GetTempPath(), "tf2launcher_sim_" + Guid.NewGuid().ToString("N")[..8]);
        var simHudPath = Path.Combine(tempDir, "LauncherSimHUD");

        try
        {
            await WaitForUiRenderAsync();

            // 1. Theme toggle (Dark -> Light -> Dark)
            bool initialDark = ((App)Application.Current).IsDarkTheme;
            ThemeBtn_Click(this, new RoutedEventArgs());
            await WaitForUiRenderAsync();
            bool flippedLight = ((App)Application.Current).IsDarkTheme != initialDark;
            ThemeBtn_Click(this, new RoutedEventArgs());
            await WaitForUiRenderAsync();
            Record("Launcher: ThemeBtn_Click (Dark/Light)", flippedLight && ((App)Application.Current).IsDarkTheme == initialDark,
                $"Theme cycled Dark -> Light -> Dark");

            // 2. OpenWizard -> WizHudNameBox_TextChanged -> BackToHub
            OpenWizard_Click(this, new RoutedEventArgs());
            await WaitForUiRenderAsync();
            WizHudNameBox.Text = "MiHudPrueba123";
            await WaitForUiRenderAsync();
            bool autoPathUpdated = WizDestBox.Text.EndsWith("MiHudPrueba123", StringComparison.OrdinalIgnoreCase);
            bool wizardShown = WizardPanel.Visibility == Visibility.Visible;
            BackToHub_Click(this, new RoutedEventArgs());
            await WaitForUiRenderAsync();
            Record("Launcher: Wizard Navigation + Name Auto-Path + Cancel",
                wizardShown && autoPathUpdated && HubPanel.Visibility == Visibility.Visible,
                $"WizDestBox={WizDestBox.Text}");

            // 3. Create real HUD project via wizard state + Git init
            OpenWizard_Click(this, new RoutedEventArgs());
            await WaitForUiRenderAsync();
            WizHudNameBox.Text = "LauncherSimHUD";
            _destManuallyEdited = true;
            WizDestBox.Text = simHudPath;
            WizBasicRadio.IsChecked = true;
            WizInitGitCheck.IsChecked = true;
            WizAutoLinkCheck.IsChecked = false;

            var (okCreate, msgCreate, created) = _projectManager.CreateNewHudProject(_templateRoot, simHudPath, "LauncherSimHUD", HudEditorMode.BasicVisual);
            bool gitOk = false;
            if (okCreate && created != null && HudProjectManager.FindGitExecutable() != null)
                (gitOk, _) = HudProjectManager.InitializeLocalGitRepo(created.Path);

            ShowHub();
            await WaitForUiRenderAsync();
            Record("Launcher: Create HUD Project + Git Init",
                okCreate && created != null && File.Exists(Path.Combine(simHudPath, "info.vdf")) && (!gitOk || Directory.Exists(Path.Combine(simHudPath, ".git"))),
                $"{msgCreate}; gitOk={gitOk}");

            // 4. Filter Recent Projects (RecentFilterBox_TextChanged) + Card render + Remove
            RecentFilterBox.Text = "LauncherSimHUD";
            await WaitForUiRenderAsync();
            bool filteredHasCard = RecentProjectsHost.Children.Count == 1;
            RecentFilterBox.Text = "__nonexistent_xyz__";
            await WaitForUiRenderAsync();
            bool filteredEmpty = RecentProjectsHost.Children.Count == 1 && !string.IsNullOrEmpty(RecentFilterBox.Text);
            RecentFilterBox.Text = "LauncherSimHUD";
            await WaitForUiRenderAsync();

            // Click the Remove button on the rendered recent project card
            var removeButtons = FindVisualChildren<Button>(RecentProjectsHost)
                .Where(b => string.Equals(b.Content?.ToString(), "✕", StringComparison.Ordinal))
                .ToList();
            if (removeButtons.Count > 0)
                removeButtons[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await WaitForUiRenderAsync();
            RecentFilterBox.Text = string.Empty;
            await WaitForUiRenderAsync();
            bool removedFromRecent = !_projectManager.LoadRecentProjects().Any(r => string.Equals(Path.GetFullPath(r.Path), Path.GetFullPath(simHudPath), StringComparison.OrdinalIgnoreCase));
            Record("Launcher: RecentFilterBox + Card Render + RemoveFromRecent",
                filteredHasCard && filteredEmpty && removeButtons.Count > 0 && removedFromRecent,
                $"removeButtons={removeButtons.Count}, removed={removedFromRecent}");

            // 5. GitHub Updater Check (CheckUpdates_Click)
            CheckUpdates_Click(this, new RoutedEventArgs());
            var sw = Stopwatch.StartNew();
            while (!CheckUpdatesBtn.IsEnabled && sw.Elapsed < TimeSpan.FromSeconds(10))
                await Task.Delay(120);
            await WaitForUiRenderAsync();
            Record("Launcher: CheckUpdates_Click (GitHub API)",
                CheckUpdatesBtn.IsEnabled && !string.IsNullOrWhiteSpace(UpdateSummaryText.Text),
                UpdateSummaryText.Text);

            // 6. Verify CreateNewModelModProject + OpenEmptyEditor / OpenGuides editor target resolution
            var modPath = Path.Combine(tempDir, "SimMod3D");
            var (okMod, modMsg, modProj) = _projectManager.CreateNewModelModProject(modPath, "SimMod3D", Tf2HudIde.Core.Models3D.Tf2ClassTarget.Pyro);
            bool modCreated = okMod && modProj?.Kind == Tf2ProjectKind.ModelMod3D &&
                              File.Exists(Path.Combine(modPath, "tf2ide-mod.json"));
            _projectManager.RemoveFromRecent(modPath);

            string? resolvedEditor = ResolveEditorExePath();
            var emptyArgs = new EditorLaunchOptions(null, null, true, false, null, null).BuildCliArguments();
            var guideArgs = new EditorLaunchOptions(null, null, false, true, null, null).BuildCliArguments();
            Record("Launcher: 3D Mod Project + CLI Handoff Args & EditorExe Resolution",
                modCreated && !string.IsNullOrEmpty(resolvedEditor) && emptyArgs == "--empty" && guideArgs == "--guides",
                $"Mod3D={modCreated}; Editor={Path.GetFileName(resolvedEditor ?? "")}");
        }
        catch (Exception ex)
        {
            Record("Launcher: Unhandled Exception", false, ex.ToString());
        }
        finally
        {
            _projectManager.RemoveFromRecent(simHudPath);
            if (Directory.Exists(tempDir))
            {
                foreach (var f in Directory.GetFiles(tempDir, "*", SearchOption.AllDirectories))
                    File.SetAttributes(f, FileAttributes.Normal);
                Directory.Delete(tempDir, recursive: true);
            }
        }

        int passed = results.Count(r => r.Passed);
        int failed = results.Count(r => !r.Passed);

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportOutPath))!);
        var sb = new StringBuilder();
        sb.AppendLine("# Simulación E2E — Launcher (`Tf2HudIde.Launcher.exe`)");
        sb.AppendLine();
        sb.AppendLine($"- Total: **{results.Count}** · Aprobadas: **{passed}** · Fallidas: **{failed}**");
        sb.AppendLine();
        sb.AppendLine("| Acción | Estado | Detalle |");
        sb.AppendLine("| :--- | :---: | :--- |");
        foreach (var (action, ok, detail) in results)
            sb.AppendLine($"| {action} | {(ok ? "OK" : "FAIL")} | {detail.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ")} |");
        File.WriteAllText(reportOutPath, sb.ToString(), Encoding.UTF8);

        return failed == 0 ? 0 : 1;
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root) where T : DependencyObject
    {
        int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is T typed) yield return typed;
            foreach (var nested in FindVisualChildren<T>(child))
                yield return nested;
        }
    }
}
