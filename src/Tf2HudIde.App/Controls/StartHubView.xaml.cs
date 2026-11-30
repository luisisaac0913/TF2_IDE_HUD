using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Tf2HudIde.Core.Projects;

namespace Tf2HudIde.App.Controls;

public partial class StartHubView : UserControl
{
    private string _ideRoot = string.Empty;
    private string _templateRoot = string.Empty;
    private HudProjectManager? _manager;
    private List<HudProjectRecord> _recent = [];
    private bool _destManuallyEdited;

    public event EventHandler<HudProjectRecord>? ProjectOpenRequested;
    public event EventHandler<(HudProjectRecord Project, bool AutoLinkTf2)>? ProjectCreated;
    public event EventHandler? BrowseExistingRequested;
    public event EventHandler? OpenGuidesRequested;
    public event EventHandler? ContinueEmptyRequested;
    public event EventHandler? ThemeToggleRequested;

    public StartHubView()
    {
        InitializeComponent();
    }

    public void Initialize(string ideRoot, string templateRoot, HudProjectManager manager)
    {
        _ideRoot = ideRoot;
        _templateRoot = templateRoot;
        _manager = manager;
        RefreshRecentList();
        ResetWizardDefaults();
    }

    public void SyncThemeButton(bool isDark)
    {
        StartThemeLabel.Text = isDark ? "Oscuro" : "Claro";
        StartThemeIcon.Data = TryFindResource(isDark ? "IconSun" : "IconMoon") as Geometry;
    }

    public void ShowHub()
    {
        HubPanel.Visibility = Visibility.Visible;
        WizardPanel.Visibility = Visibility.Collapsed;
        RefreshRecentList();
    }

    public void ShowWizard()
    {
        ResetWizardDefaults();
        HubPanel.Visibility = Visibility.Collapsed;
        WizardPanel.Visibility = Visibility.Visible;
        WizHudNameBox.Focus();
        WizHudNameBox.SelectAll();
    }

    public void RefreshRecentList()
    {
        if (_manager == null) return;
        _recent = _manager.LoadRecentProjects();

        // Discover existing folders inside <ideRoot>/projects if not registered yet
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
            es.Children.Add(new TextBlock
            {
                Text = "Aún no hay proyectos HUD recientes",
                FontWeight = FontWeights.Bold,
                FontSize = 14,
                Foreground = textPrimary
            });
            es.Children.Add(new TextBlock
            {
                Text = "Usa 'Crear un nuevo HUD' a la derecha para empezar en modo Básico o Avanzado, o abre una carpeta existente.",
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

            var iconBox = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(10),
                Background = item.Mode == HudEditorMode.BasicVisual ? green : purple,
                VerticalAlignment = VerticalAlignment.Center
            };
            iconBox.Child = new System.Windows.Shapes.Path
            {
                Data = TryFindResource(item.Mode == HudEditorMode.BasicVisual ? "IconSliders" : "IconCode") as Geometry,
                Width = 16,
                Height = 16,
                Stretch = Stretch.Uniform,
                Fill = Brushes.White
            };
            Grid.SetColumn(iconBox, 0);
            grid.Children.Add(iconBox);

            var info = new StackPanel { Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var topRow = new StackPanel { Orientation = Orientation.Horizontal };
            topRow.Children.Add(new TextBlock
            {
                Text = item.Name,
                FontWeight = FontWeights.ExtraBold,
                FontSize = 14,
                Foreground = textPrimary
            });
            var badge = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(8, 0, 0, 0),
                Background = item.Mode == HudEditorMode.BasicVisual ? green : purple,
                VerticalAlignment = VerticalAlignment.Center
            };
            badge.Child = new TextBlock
            {
                Text = item.Mode == HudEditorMode.BasicVisual ? "BÁSICO" : "AVANZADO",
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

            var arrow = new System.Windows.Shapes.Path
            {
                Data = TryFindResource("IconChevronRight") as Geometry,
                Width = 14,
                Height = 14,
                Stretch = Stretch.Uniform,
                Fill = blue,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(arrow, 2);
            grid.Children.Add(arrow);

            var captured = item;
            card.MouseLeftButtonUp += (_, _) => ProjectOpenRequested?.Invoke(this, captured);
            card.Child = grid;
            RecentProjectsHost.Children.Add(card);
        }
    }

    private void ResetWizardDefaults()
    {
        _destManuallyEdited = false;
        WizHudNameBox.Text = "MiTF2HUD";
        WizDestBox.Text = Path.Combine(_ideRoot, "projects", "MiTF2HUD");
        WizBasicRadio.IsChecked = true;
        WizErrorText.Visibility = Visibility.Collapsed;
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
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Elige la carpeta donde se creará el nuevo HUD"
        };
        if (dialog.ShowDialog() == true)
        {
            _destManuallyEdited = true;
            var clean = HudProjectManager.SanitizeHudName(WizHudNameBox.Text);
            WizDestBox.Text = string.IsNullOrEmpty(clean) ? dialog.FolderName : Path.Combine(dialog.FolderName, clean);
        }
    }

    private void CreateHudConfirm_Click(object sender, RoutedEventArgs e)
    {
        if (_manager == null) return;
        var name = WizHudNameBox.Text.Trim();
        var dest = WizDestBox.Text.Trim();
        var mode = WizBasicRadio.IsChecked == true ? HudEditorMode.BasicVisual : HudEditorMode.AdvancedCode;

        var (ok, msg, project) = _manager.CreateNewHudProject(_templateRoot, dest, name, mode);
        if (!ok || project == null)
        {
            WizErrorText.Text = msg;
            WizErrorText.Visibility = Visibility.Visible;
            return;
        }

        WizErrorText.Visibility = Visibility.Collapsed;
        ProjectCreated?.Invoke(this, (project, WizAutoLinkCheck.IsChecked == true));
    }

    private void RecentFilterBox_TextChanged(object sender, TextChangedEventArgs e) => RenderRecentProjects();
    private void OpenWizard_Click(object sender, RoutedEventArgs e) => ShowWizard();
    private void BackToHub_Click(object sender, RoutedEventArgs e) => ShowHub();
    private void OpenFolder_Click(object sender, RoutedEventArgs e) => BrowseExistingRequested?.Invoke(this, EventArgs.Empty);
    private void OpenGuides_Click(object sender, RoutedEventArgs e) => OpenGuidesRequested?.Invoke(this, EventArgs.Empty);
    private void ContinueEmpty_Click(object sender, RoutedEventArgs e) => ContinueEmptyRequested?.Invoke(this, EventArgs.Empty);
    private void ThemeBtn_Click(object sender, RoutedEventArgs e) => ThemeToggleRequested?.Invoke(this, EventArgs.Empty);
}
