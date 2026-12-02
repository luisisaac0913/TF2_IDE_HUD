using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Tf2HudIde.Core.Bridge;
using Tf2HudIde.Core.Models3D;
using Tf2HudIde.Core.Projects;
using Tf2HudIde.Core.Updates;

namespace Tf2HudIde.Launcher;

public partial class LauncherWindow : Window
{
    private readonly string _ideRoot;
    private readonly string _templateRoot;
    private readonly HudProjectManager _projectManager;
    private List<HudProjectRecord> _recent = [];
    private GitHubUpdateStatus? _lastUpdateStatus;
    private bool _destManuallyEdited;
    private bool _isHandingOff;

    public LauncherWindow()
    {
        InitializeComponent();
        _ideRoot = HudProjectManager.LocateIdeRoot();
        _templateRoot = Path.Combine(_ideRoot, "templates", "toonhud-base");
        _projectManager = new HudProjectManager(_ideRoot);

        var localSha = GitHubUpdaterService.GetLocalCommitHash(_ideRoot);
        var shortSha = !string.IsNullOrWhiteSpace(localSha) && localSha.Length >= 7 ? localSha[..7] : (localSha ?? "local");
        var modeTag = GitHubUpdaterService.IsSourceWorkspace(_ideRoot) ? "Git" : "App";
        LocalVersionText.Text = $"{modeTag} · {shortSha}";
        WizTargetClassCombo.ItemsSource = Enum.GetValues<Tf2ClassTarget>();
        WizTargetClassCombo.SelectedItem = Tf2ClassTarget.Scout;

        RefreshRecentList();
        ResetWizardDefaults();
    }

    public async Task CaptureHubScreenshotsAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        await WaitForUiRenderAsync();

        var sampleProject = Path.Combine(_ideRoot, "projects", "mi-tf2hud");
        if (!Directory.Exists(sampleProject) && Directory.Exists(_templateRoot))
            _projectManager.CreateNewHudProject(_templateRoot, sampleProject, "mi-tf2hud", HudEditorMode.BasicVisual);

        RefreshRecentList();
        ShowHub();
        await WaitForUiRenderAsync();
        SaveVisualPng(Path.Combine(outDir, "05-start-hub-proyectos.png"));

        ShowWizard();
        await WaitForUiRenderAsync();
        SaveVisualPng(Path.Combine(outDir, "06-wizard-nuevo-hud.png"));
    }

    private void RefreshRecentList()
    {
        _recent = _projectManager.LoadRecentProjects();
        var projectsDir = Path.Combine(_ideRoot, "projects");
        if (Directory.Exists(projectsDir))
        {
            foreach (var dir in Directory.GetDirectories(projectsDir))
            {
                if (File.Exists(Path.Combine(dir, "info.vdf")) &&
                    !_recent.Any(r => string.Equals(Path.GetFullPath(r.Path), Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase)))
                {
                    _recent.Add(new HudProjectRecord(Path.GetFileName(dir), dir, HudEditorMode.AdvancedCode, Directory.GetLastWriteTimeUtc(dir)));
                }
            }
        }
        RenderRecentProjects();
    }

    private void RenderRecentProjects()
    {
        RecentProjectsHost.Children.Clear();
        var q = RecentFilterBox.Text.Trim();
        var filtered = string.IsNullOrEmpty(q)
            ? _recent
            : _recent.Where(p => p.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || p.Path.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        var cardStyle = TryFindResource("DuoCardStyle") as Style;
        var textPrimary = TryFindResource("TextPrimaryBrush") as Brush ?? Brushes.White;
        var textSecondary = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray;
        var green = TryFindResource("DuoGreenBrush") as Brush ?? Brushes.LimeGreen;
        var purple = TryFindResource("DuoPurpleBrush") as Brush ?? Brushes.MediumPurple;
        var blue = TryFindResource("DuoBlueBrush") as Brush ?? Brushes.DeepSkyBlue;

        if (filtered.Count == 0)
        {
            var emptyCard = new Border { Style = cardStyle, Padding = new Thickness(18) };
            var es = new StackPanel();
            es.Children.Add(new TextBlock { Text = "Aún no hay proyectos HUD recientes", FontWeight = FontWeights.Bold, FontSize = 14, Foreground = textPrimary });
            es.Children.Add(new TextBlock
            {
                Text = "Usa 'Crear un nuevo HUD' a la derecha o abre una carpeta existente para lanzar el Editor.",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Foreground = textSecondary,
                Margin = new Thickness(0, 6, 0, 0)
            });
            emptyCard.Child = es;
            RecentProjectsHost.Children.Add(emptyCard);
            return;
        }

        foreach (var item in filtered)
        {
            var card = new Border { Style = cardStyle, Margin = new Thickness(0, 0, 0, 10), Cursor = Cursors.Hand };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            bool isMod3D = item.Kind == Tf2ProjectKind.ModelMod3D;
            var iconBox = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(10),
                Background = isMod3D ? blue : item.Mode == HudEditorMode.BasicVisual ? green : purple,
                VerticalAlignment = VerticalAlignment.Center
            };
            iconBox.Child = new System.Windows.Shapes.Path
            {
                Data = TryFindResource(isMod3D ? "IconScheme" : item.Mode == HudEditorMode.BasicVisual ? "IconSliders" : "IconCode") as Geometry,
                Width = 16,
                Height = 16,
                Stretch = Stretch.Uniform,
                Fill = Brushes.White
            };
            Grid.SetColumn(iconBox, 0);
            grid.Children.Add(iconBox);

            var info = new StackPanel { Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var topRow = new StackPanel { Orientation = Orientation.Horizontal };
            topRow.Children.Add(new TextBlock { Text = item.Name, FontWeight = FontWeights.ExtraBold, FontSize = 14, Foreground = textPrimary });
            var badge = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(8, 0, 0, 0),
                Background = isMod3D ? blue : item.Mode == HudEditorMode.BasicVisual ? green : purple,
                VerticalAlignment = VerticalAlignment.Center
            };
            badge.Child = new TextBlock
            {
                Text = isMod3D ? "MOD 3D" : item.Mode == HudEditorMode.BasicVisual ? "BÁSICO" : "AVANZADO",
                FontSize = 10,
                FontWeight = FontWeights.ExtraBold,
                Foreground = Brushes.White
            };
            topRow.Children.Add(badge);

            info.Children.Add(topRow);
            info.Children.Add(new TextBlock
            {
                Text = item.Path,
                FontSize = 11,
                Foreground = textSecondary,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 3, 0, 0)
            });
            Grid.SetColumn(info, 1);
            grid.Children.Add(info);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var removeBtn = new Button
            {
                Style = TryFindResource("DuoSecondaryButton") as Style,
                Content = "✕",
                Padding = new Thickness(7, 3, 7, 3),
                Margin = new Thickness(0, 0, 8, 0),
                ToolTip = "Quitar de recientes (no borra archivos)"
            };
            var captured = item;
            removeBtn.Click += (_, e) =>
            {
                e.Handled = true;
                _projectManager.RemoveFromRecent(captured.Path);
                RefreshRecentList();
            };
            actions.Children.Add(removeBtn);
            actions.Children.Add(new System.Windows.Shapes.Path
            {
                Data = TryFindResource("IconChevronRight") as Geometry,
                Width = 14,
                Height = 14,
                Stretch = Stretch.Uniform,
                Fill = blue,
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetColumn(actions, 2);
            grid.Children.Add(actions);

            card.MouseLeftButtonUp += (_, _) => LaunchEditor(new EditorLaunchOptions(captured.Path, captured.Mode, false, false, null, null));
            card.Child = grid;
            RecentProjectsHost.Children.Add(card);
        }
    }

    private void LaunchEditor(EditorLaunchOptions options)
    {
        if (_isHandingOff) return;

        var editorExe = ResolveEditorExePath();
        if (editorExe == null)
        {
            MessageBox.Show("No se encontró Tf2HudIde.exe compilado. Compila Tf2HudIde.sln en Release o usa Instalar actualización.",
                "Editor no encontrado", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _isHandingOff = true;
        var app = Application.Current as App;
        app?.ReleaseSingleInstanceLock();

        try
        {
            var args = string.Join(' ', new[] { options.BuildCliArguments(), "--handoff" }
                .Where(a => !string.IsNullOrWhiteSpace(a)));
            Process.Start(new ProcessStartInfo
            {
                FileName = editorExe,
                Arguments = args,
                UseShellExecute = true
            });
            Application.Current.Shutdown(0);
        }
        catch (Exception ex)
        {
            _isHandingOff = false;
            app?.TryReacquireSingleInstanceLock();
            MessageBox.Show($"No se pudo abrir el Editor IDE: {ex.Message}",
                "Error al abrir Editor", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private string? ResolveEditorExePath()
    {
        string[] candidates =
        [
            Path.Combine(AppContext.BaseDirectory, "Tf2HudIde.exe"),
            Path.Combine(_ideRoot, "src", "Tf2HudIde.App", "bin", "Release", "net11.0-windows", "Tf2HudIde.exe"),
            Path.Combine(_ideRoot, "src", "Tf2HudIde.App", "bin", "Debug", "net11.0-windows", "Tf2HudIde.exe")
        ];
        return candidates.FirstOrDefault(File.Exists);
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesBtn.IsEnabled = false;
        UpdateSummaryText.Text = "Consultando GitHub (luisisaac0913/TF2_IDE_HUD)...";

        _lastUpdateStatus = await GitHubUpdaterService.CheckForUpdatesAsync(_ideRoot);
        UpdateSummaryText.Text = _lastUpdateStatus.SummaryMessage;
        LocalVersionText.Text = $"{(_lastUpdateStatus.Mode == UpdateSourceMode.SourceGitBuild ? "Git" : "App")} · {_lastUpdateStatus.LocalVersionLabel}";

        if (!_lastUpdateStatus.CheckedSuccessfully)
        {
            UpdateStatusBadgeText.Text = "Sin conexión";
            UpdateStatusBadgeText.Foreground = TryFindResource("DuoRedBrush") as Brush ?? Brushes.Red;
            InstallUpdateBtn.IsEnabled = false;
        }
        else if (_lastUpdateStatus.IsUpdateAvailable)
        {
            UpdateStatusBadgeText.Text = $"Nuevo: {_lastUpdateStatus.RemoteVersionLabel}";
            UpdateStatusBadgeText.Foreground = TryFindResource("DuoGreenBrush") as Brush ?? Brushes.LimeGreen;
            InstallUpdateBtn.IsEnabled = true;
        }
        else
        {
            UpdateStatusBadgeText.Text = "Al día";
            UpdateStatusBadgeText.Foreground = TryFindResource("DuoBlueBrush") as Brush ?? Brushes.DeepSkyBlue;
            InstallUpdateBtn.IsEnabled = false;
        }

        CheckUpdatesBtn.IsEnabled = true;
    }

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_lastUpdateStatus == null) return;
        InstallUpdateBtn.IsEnabled = false;
        CheckUpdatesBtn.IsEnabled = false;
        UpdateLogBox.Visibility = Visibility.Visible;
        UpdateLogBox.Clear();

        var progress = new Progress<string>(line =>
        {
            UpdateLogBox.AppendText(line + Environment.NewLine);
            UpdateLogBox.ScrollToEnd();
        });

        var (ok, msg) = await GitHubUpdaterService.ApplyUpdateAsync(_ideRoot, _lastUpdateStatus, progress);
        UpdateSummaryText.Text = msg;
        if (ok)
        {
            UpdateStatusBadgeText.Text = "Actualizado";
            UpdateStatusBadgeText.Foreground = TryFindResource("DuoGreenBrush") as Brush ?? Brushes.LimeGreen;
            var sha = GitHubUpdaterService.GetLocalCommitHash(_ideRoot);
            if (!string.IsNullOrWhiteSpace(sha) && sha.Length >= 7)
                LocalVersionText.Text = $"Git · {sha[..7]}";

            var app = Application.Current as App;
            app?.ReleaseSingleInstanceLock();
            GitHubUpdaterService.ScheduleLauncherRebuildAndRestart(_ideRoot, Environment.ProcessId, _lastUpdateStatus.Mode);
            Application.Current.Shutdown(0);
            return;
        }
        else
        {
            InstallUpdateBtn.IsEnabled = true;
        }

        CheckUpdatesBtn.IsEnabled = true;
    }

    private void ShowHub()
    {
        HubPanel.Visibility = Visibility.Visible;
        WizardPanel.Visibility = Visibility.Collapsed;
        RefreshRecentList();
    }

    private void ShowWizard(bool model3D = false)
    {
        ResetWizardDefaults(model3D);
        HubPanel.Visibility = Visibility.Collapsed;
        WizardPanel.Visibility = Visibility.Visible;
        WizHudNameBox.Focus();
        WizHudNameBox.SelectAll();
    }

    private void ResetWizardDefaults(bool model3D = false)
    {
        _destManuallyEdited = false;
        WizKindModel3DRadio.IsChecked = model3D;
        WizKindHudRadio.IsChecked = !model3D;
        WizHudNameBox.Text = model3D ? "MiPersonaje3D" : "MiTF2HUD";
        WizDestBox.Text = Path.Combine(_ideRoot, "projects", WizHudNameBox.Text);
        WizStarterStandardRadio.IsChecked = true;
        WizBasicRadio.IsChecked = true;
        WizErrorText.Visibility = Visibility.Collapsed;
        SyncWizardKindVisibility();
    }

    private void WizKind_Click(object sender, RoutedEventArgs e)
    {
        bool is3d = WizKindModel3DRadio.IsChecked == true;
        if (!_destManuallyEdited)
        {
            if (is3d && WizHudNameBox.Text == "MiTF2HUD") WizHudNameBox.Text = "MiPersonaje3D";
            else if (!is3d && WizHudNameBox.Text == "MiPersonaje3D") WizHudNameBox.Text = "MiTF2HUD";
        }
        SyncWizardKindVisibility();
    }

    private void SyncWizardKindVisibility()
    {
        bool is3d = WizKindModel3DRadio.IsChecked == true;
        WizHeaderTitle.Text = is3d ? "Crear Mod de Personaje 3D (TF2 Workshop)" : "Crear un nuevo HUD Visual / VDF";
        WizHudOptionsPanel.Visibility = is3d ? Visibility.Collapsed : Visibility.Visible;
        WizModel3DOptionsPanel.Visibility = is3d ? Visibility.Visible : Visibility.Collapsed;
        WizAutoLinkCheck.Visibility = is3d ? Visibility.Collapsed : Visibility.Visible;
    }

    private void WizHudNameBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_destManuallyEdited || string.IsNullOrEmpty(_ideRoot)) return;
        var clean = HudProjectManager.SanitizeHudName(WizHudNameBox.Text);
        if (!string.IsNullOrEmpty(clean))
            WizDestBox.Text = Path.Combine(_ideRoot, "projects", clean);
    }

    private void WizBrowseDest_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Elige la carpeta donde se creará el nuevo HUD" };
        if (dialog.ShowDialog() == true)
        {
            _destManuallyEdited = true;
            var clean = HudProjectManager.SanitizeHudName(WizHudNameBox.Text);
            WizDestBox.Text = string.IsNullOrEmpty(clean) ? dialog.FolderName : Path.Combine(dialog.FolderName, clean);
        }
    }

    private void CreateHudConfirm_Click(object sender, RoutedEventArgs e)
    {
        var name = WizHudNameBox.Text.Trim();
        var dest = WizDestBox.Text.Trim();
        bool is3d = WizKindModel3DRadio.IsChecked == true;

        (bool ok, string msg, HudProjectRecord? project) res;
        if (is3d)
        {
            var targetCls = WizTargetClassCombo.SelectedItem is Tf2ClassTarget c ? c : Tf2ClassTarget.Scout;
            res = _projectManager.CreateNewModelModProject(dest, name, targetCls);
        }
        else
        {
            var mode = WizBasicRadio.IsChecked == true ? HudEditorMode.BasicVisual : HudEditorMode.AdvancedCode;
            var starter = WizStarterMinimalRadio.IsChecked == true
                ? HudStarterTemplate.MinimalClean
                : HudStarterTemplate.StandardVisual;
            res = _projectManager.CreateNewHudProject(_templateRoot, dest, name, mode, starter);
        }

        if (!res.ok || res.project == null)
        {
            WizErrorText.Text = res.msg;
            WizErrorText.Visibility = Visibility.Visible;
            return;
        }
        var project = res.project;

        if (WizInitGitCheck.IsChecked == true)
            HudProjectManager.InitializeLocalGitRepo(project.Path);

        string? autoLinkName = null;
        if (!is3d && WizAutoLinkCheck.IsChecked == true)
        {
            Tf2CustomDeployer.CreateJunction(Tf2CustomDeployer.DefaultTf2CustomPath, project.Name, project.Path);
            autoLinkName = project.Name;
        }

        WizErrorText.Visibility = Visibility.Collapsed;
        ShowHub();
        LaunchEditor(new EditorLaunchOptions(project.Path, project.Mode, false, false, autoLinkName, null));
    }

    private void RecentFilterBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (RecentFilterPlaceholder != null)
            RecentFilterPlaceholder.Visibility = string.IsNullOrEmpty(RecentFilterBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        RenderRecentProjects();
    }
    private void OpenWizard_Click(object sender, RoutedEventArgs e) => ShowWizard(model3D: false);
    private void OpenModelModWizard_Click(object sender, RoutedEventArgs e) => ShowWizard(model3D: true);
    private void BackToHub_Click(object sender, RoutedEventArgs e) => ShowHub();

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Selecciona la carpeta raíz de tu HUD (donde está info.vdf)" };
        if (dialog.ShowDialog() == true)
        {
            var mode = _projectManager.GetProjectMode(dialog.FolderName);
            _projectManager.RegisterOrUpdate(Path.GetFileName(dialog.FolderName.TrimEnd('\\', '/')), dialog.FolderName, mode);
            RefreshRecentList();
            LaunchEditor(new EditorLaunchOptions(dialog.FolderName, mode, false, false, null, null));
        }
    }

    private void OpenEmptyEditor_Click(object sender, RoutedEventArgs e) =>
        LaunchEditor(new EditorLaunchOptions(null, null, true, false, null, null));

    private void OpenGuides_Click(object sender, RoutedEventArgs e) =>
        LaunchEditor(new EditorLaunchOptions(null, null, false, true, null, null));

    private void ThemeBtn_Click(object sender, RoutedEventArgs e)
    {
        var app = (App)Application.Current;
        app.SetTheme(!app.IsDarkTheme);
        ThemeLabel.Text = app.IsDarkTheme ? "Oscuro" : "Claro";
        ThemeIcon.Data = TryFindResource(app.IsDarkTheme ? "IconSun" : "IconMoon") as Geometry;
        RenderRecentProjects();
    }

    private async Task WaitForUiRenderAsync()
    {
        UpdateLayout();
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
        await Task.Delay(150);
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private void SaveVisualPng(string filePath)
    {
        if (Content is not FrameworkElement root) return;
        int w = Math.Max(1, (int)Math.Round(root.ActualWidth > 0 ? root.ActualWidth : 1240));
        int h = Math.Max(1, (int)Math.Round(root.ActualHeight > 0 ? root.ActualHeight : 820));
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(filePath);
        encoder.Save(fs);
    }
}
