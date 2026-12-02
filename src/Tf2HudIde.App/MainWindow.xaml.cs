using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Tf2HudIde.App.Controls;
using Tf2HudIde.Core.Ai;
using Tf2HudIde.Core.Assets;
using Tf2HudIde.Core.Bridge;
using Tf2HudIde.Core.Editing;
using Tf2HudIde.Core.Layout;
using Tf2HudIde.Core.Models3D;
using Tf2HudIde.Core.Packaging;
using Tf2HudIde.Core.Presets;
using Tf2HudIde.Core.Projects;
using Tf2HudIde.Core.Scheme;
using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.App;

public sealed record FileEntryItem(string FileName, string RelativePath, string FullPath, bool IsModified);

public sealed class FileTreeNode : INotifyPropertyChanged
{
    private bool _isExpanded;
    private bool _isSelected;
    private bool _isModified;

    public string Name { get; set; } = string.Empty;
    public string RelativePath { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public bool IsDirectory { get; set; }
    public Geometry? IconGeometry { get; set; }
    public Brush? IconBrush { get; set; }
    public FontWeight NameWeight => IsDirectory ? FontWeights.Bold : FontWeights.Normal;
    public ObservableCollection<FileTreeNode> Children { get; } = [];

    public bool IsExpanded
    {
        get => _isExpanded;
        set { if (_isExpanded != value) { _isExpanded = value; OnPropertyChanged(nameof(IsExpanded)); } }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(nameof(IsSelected)); } }
    }

    public bool IsModified
    {
        get => _isModified;
        set
        {
            if (_isModified != value)
            {
                _isModified = value;
                OnPropertyChanged(nameof(IsModified));
                OnPropertyChanged(nameof(ModifiedVisibility));
            }
        }
    }

    public Visibility ModifiedVisibility => IsModified ? Visibility.Visible : Visibility.Collapsed;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged(string prop) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}

public sealed record SchemeEntryItem(string Name, string Detail, string FilePath, int Line, Brush SwatchBrush);

public sealed record DiagnosticItem(string Code, string Message, string Location, string FilePath, int Line, Brush SeverityBrush);

public partial class MainWindow : Window
{
    private readonly Tf2NetConClient _netCon = new();
    private readonly DocumentUndoStack _undoStack = new();
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(2.6) };
    private readonly MediaPlayer _wavPlayer = new();
    private AnimSimulatorWindow? _animWindow;
    private List<SolvedControlBox> _multiSelectedBoxes = [];
    private Point? _toolboxDragStart;
    private string _ideRoot = string.Empty;
    private string _baseTemplateRoot = string.Empty;
    private string _activeProjectRoot = string.Empty;
    private HudGuideService? _guideService;
    private HudProjectManager? _projectManager;
    private FileTreeNode? _rootTreeNode;
    private bool _suppressTreeSync;
    private SchemeIndex? _schemeIndex;
    private HudEditorMode _editorMode = HudEditorMode.AdvancedCode;

    private List<FileEntryItem> _allFiles = [];
    private List<SchemeEntryItem> _allSchemeItems = [];

    private string? _activeFilePath;
    private string? _activeRelativePath;
    private VdfDocument? _activeVdfDoc;
    private HudAnimationsDocument? _activeAnimDoc;
    private SolvedControlBox? _selectedBox;
    private bool _isDirty;
    private double _aspectRatio = 16.0 / 9.0;
    private bool _minmode;
    private bool _isCompositeHudView;
    private bool _isAiChatOpen;
    private bool _isHandingOff;
    private readonly HudSnapshotService _snapshotService = new();
    private string _activeDesignSubTab = "Palettes";
    private string _activeDeploySubTab = "Game";
    private bool _suppressLabelFontSync;

    public MainWindow() : this(new EditorLaunchOptions(null, null, true, false, null, null))
    {
    }

    public MainWindow(EditorLaunchOptions launchOptions)
    {
        InitializeComponent();
        InitializePathsAndLoad(launchOptions);

        CodeEditor.TextModified += CodeEditor_TextModified;
        Wireframe.BoxSelected += Wireframe_BoxSelected;
        Wireframe.MultiSelectionChanged += Wireframe_MultiSelectionChanged;
        Wireframe.BoxGeometryCommitted += Wireframe_BoxGeometryCommitted;
        Wireframe.MultiBoxesMoved += Wireframe_MultiBoxesMoved;
        Wireframe.ComponentDropped += Wireframe_ComponentDropped;
        Wireframe.SizeChanged += (_, _) => UpdateCanvasFloatingBar();
        Wireframe.ZoomChanged += (_, z) =>
        {
            ZoomResetBtn.Content = $"Zoom: {(int)Math.Round(z * 100)}%";
            UpdateCanvasFloatingBar();
        };
        AnimTimeline.LineClicked += (_, line) => CodeEditor.GoToLine(line);
        InspBasicLabelFontCombo.ItemsSource = new[] { "G_FontSmall", "G_FontMedium", "G_FontBig" };

        InspFgPicker.ColorPicked += (_, val) => ApplyColorPickerSelection(isFg: true, val);
        InspBgPicker.ColorPicked += (_, val) => ApplyColorPickerSelection(isFg: false, val);
        FloatingColorPicker.ColorPicked += (_, val) =>
        {
            bool preferFg = _selectedBox == null ||
                _selectedBox.ControlName.Contains("Label", StringComparison.OrdinalIgnoreCase) ||
                _selectedBox.ControlName.Contains("Button", StringComparison.OrdinalIgnoreCase) ||
                !string.IsNullOrWhiteSpace(_selectedBox.LabelText);
            ApplyColorPickerSelection(preferFg, val);
        };
        AttachToolboxDragSources();
        InspPinCorner.ItemsSource = new[]
        {
            "0 (Top-Left)", "1 (Top-Right)", "2 (Bottom-Left)", "3 (Bottom-Right)",
            "4 (Center-Top)", "5 (Center-Bottom)", "6 (Center-Left)", "7 (Center-Right)"
        };

        _netCon.ConnectionStateChanged += (connected, msg) => Dispatcher.Invoke(() =>
        {
            NetConStatusLabel.Text = connected ? "TF2 Conectado" : "Conectar TF2";
            AppendNetConLog(msg);
        });
        _netCon.LogReceived += line => Dispatcher.Invoke(() => AppendNetConLog(line));
        _toastTimer.Tick += (_, _) => HideToast();

        var tfDir = VpkArchiveReader.ResolveTf2Dir();
        Tf2DirBox.Text = string.IsNullOrEmpty(tfDir) ? VpkArchiveReader.DefaultTf2Dir : tfDir;
        Tf2LocalizationTokens.SetTf2Directory(tfDir);
        Wireframe.Tf2Directory = tfDir;

        AiChatPanel.InitializeContextProvider(BuildAiContextSnapshot);
        AiChatPanel.CloseRequested += (_, _) => SetAiChatVisible(false);
        AiChatPanel.StatusToastRequested += (_, msg) => ShowToast(msg, ToastKind.Info);
        AiChatPanel.ApplyActionsRequested += (_, actions) => ApplyAiHudActions(actions);
        ModelStudio3DView.StatusToastRequested += (_, msg) => ShowToast(msg, ToastKind.Success);

        PreviewMouseDown += MainWindow_PreviewMouseDown;
        Deactivated += (_, _) => CloseCanvasPopups();
        UpdateSceneSummaryText();
    }

    private void InitializePathsAndLoad(EditorLaunchOptions launchOptions)
    {
        _ideRoot = HudProjectManager.LocateIdeRoot();
        _baseTemplateRoot = Path.Combine(_ideRoot, "templates", "toonhud-base");
        _guideService = new HudGuideService(_baseTemplateRoot);
        _projectManager = new HudProjectManager(_ideRoot);
        Tf2CustomPathBox.Text = Tf2CustomDeployer.DefaultTf2CustomPath;

        StartHub.Initialize(_ideRoot, _baseTemplateRoot, _projectManager);
        StartHub.SyncThemeButton(((App)Application.Current).IsDarkTheme);
        StartHub.ProjectOpenRequested += (_, rec) =>
        {
            EnterIdeWorkspace();
            LoadProject(rec.Path, rec.Mode);
        };
        StartHub.ProjectCreated += (_, args) =>
        {
            EnterIdeWorkspace();
            LoadProject(args.Project.Path, args.Project.Mode);
            if (args.AutoLinkTf2)
            {
                CustomHudNameBox.Text = args.Project.Name;
                var (_, msg) = Tf2CustomDeployer.CreateJunction(Tf2CustomPathBox.Text.Trim(), args.Project.Name, args.Project.Path);
                AppendNetConLog(msg);
                RefreshDeployStatus();
            }
        };
        StartHub.BrowseExistingRequested += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog
            {
                Title = "Selecciona la carpeta raíz de tu HUD (donde está info.vdf)"
            };
            if (dialog.ShowDialog() == true)
            {
                EnterIdeWorkspace();
                var mode = _projectManager.GetProjectMode(dialog.FolderName);
                LoadProject(dialog.FolderName, mode);
            }
        };
        StartHub.OpenGuidesRequested += (_, _) =>
        {
            ResetWorkspaceToEmpty();
            EnterIdeWorkspace();
            SelectSidebar("UserGuides");
        };
        StartHub.ContinueEmptyRequested += (_, _) =>
        {
            ResetWorkspaceToEmpty();
            EnterIdeWorkspace();
            SelectSidebar("Explorer");
        };
        StartHub.ThemeToggleRequested += (_, _) =>
        {
            var app = (App)Application.Current;
            ApplyTheme(!app.IsDarkTheme);
        };

        UserGuidesPanel.Initialize(_ideRoot);
        UserGuidesPanel.GuideActionRequested += UserGuidesPanel_GuideActionRequested;

        ResetWorkspaceToEmpty();
        EnterIdeWorkspace();

        if (!string.IsNullOrWhiteSpace(launchOptions.ProjectPath) && Directory.Exists(launchOptions.ProjectPath))
        {
            LoadProject(launchOptions.ProjectPath, launchOptions.ExplicitMode);
            if (!string.IsNullOrWhiteSpace(launchOptions.AutoLinkHudName))
            {
                CustomHudNameBox.Text = launchOptions.AutoLinkHudName;
                RefreshDeployStatus();
            }
        }
        else if (launchOptions.OpenGuides)
        {
            SelectSidebar("UserGuides");
        }
    }

    private void ResetWorkspaceToEmpty()
    {
        _activeProjectRoot = string.Empty;
        _activeFilePath = null;
        _activeRelativePath = null;
        _activeVdfDoc = null;
        _activeAnimDoc = null;
        _selectedBox = null;
        _isCompositeHudView = false;
        _schemeIndex = null;
        _rootTreeNode = null;
        _allFiles.Clear();
        _allSchemeItems.Clear();

        ProjectNameLabel.Text = "Sin proyecto";
        CloseProjectBtn.Visibility = Visibility.Collapsed;
        ActiveFileTitle.Text = "Sin proyecto abierto (usa Launcher o Abrir carpeta)";
        FileTreeView.ItemsSource = null;
        TokensHost.Children.Clear();
        GuideCardsHost.Children.Clear();
        SchemeListBox.ItemsSource = null;
        DiagnosticsList.ItemsSource = null;
        CodeEditor.Text = string.Empty;
        AnimTimeline.Visibility = Visibility.Collapsed;
        Wireframe.Visibility = Visibility.Visible;
        Wireframe.SelectedKey = null;
        _animWindow?.StopSimulation();
        Wireframe.SetScene([], null, _aspectRatio);
        ModelStudio3DView.Visibility = Visibility.Collapsed;
        CanvasFloatingBar.Visibility = Visibility.Collapsed;
        SetDirty(false);
        ModifiedVsBasePill.Visibility = Visibility.Collapsed;
        ShowInspectorEmpty();
        UpdateUndoRedoButtons();
        RefreshDeployStatus();
        RefreshSoundDeployStatus();
        RefreshSnapshotsList();
        AiChatPanel.RefreshContextBadge();
    }

    private void ShowStartHub()
    {
        StartHub.ShowHub();
        StartHub.Visibility = Visibility.Visible;
        IdeShellGrid.Visibility = Visibility.Collapsed;
    }

    private void EnterIdeWorkspace()
    {
        StartHub.Visibility = Visibility.Collapsed;
        IdeShellGrid.Visibility = Visibility.Visible;
    }

    private void LoadProject(string rootPath, HudEditorMode? explicitMode = null)
    {
        if (!Directory.Exists(rootPath)) return;
        _activeProjectRoot = rootPath;
        var hudName = Path.GetFileName(rootPath.TrimEnd('\\', '/'));
        ProjectNameLabel.Text = hudName;
        CloseProjectBtn.Visibility = Visibility.Visible;
        UserGuidesPanel.Visibility = Visibility.Collapsed;

        var mode = explicitMode ?? _projectManager?.GetProjectMode(rootPath) ?? HudEditorMode.AdvancedCode;
        _projectManager?.RegisterOrUpdate(hudName, rootPath, mode);
        StartHub.RefreshRecentList();

        if (Tf2ClassModelPackager.IsModelModProject(rootPath))
        {
            ModelStudio3DView.Visibility = Visibility.Visible;
            ModelStudio3DView.LoadModProject(rootPath, Tf2DirBox.Text.Trim());
            EditorModeLabel.Text = "Mod 3D";
            RefreshSnapshotsList();
            return;
        }
        ModelStudio3DView.Visibility = Visibility.Collapsed;

        bool kfHealed = HudUnifiedBlocksService.RepairOffscreenKillfeedIfBroken(rootPath, _aspectRatio);
        if (kfHealed) SyncActiveHudToTf2CustomIfCopied();

        RefreshSchemeAndFiles();
        Wireframe.LoadProjectAssets(_activeProjectRoot);
        _animWindow?.ReloadDocument();
        BuildGuidePanel();
        BuildQuickTokensPanel();
        RefreshDeployStatus();
        RefreshSoundDeployStatus();
        RefreshSnapshotsList();

        // Open HudPlayerHealth.res by default only when starting in Advanced Mode
        if (mode == HudEditorMode.AdvancedCode)
        {
            var defaultFile = Path.Combine(_activeProjectRoot, "resource", "ui", "hudplayerhealth.res");
            if (File.Exists(defaultFile))
                OpenFile(defaultFile);
        }

        ApplyEditorMode(mode, persist: false);
        if (kfHealed)
            ShowToast("Killfeed reparado automáticamente (estaba fuera de pantalla en TF2)", ToastKind.Warning);
    }

    private void ApplyEditorMode(HudEditorMode mode, bool persist = true)
    {
        _editorMode = mode;
        bool isBasic = mode == HudEditorMode.BasicVisual;

        EditorModeToggle.IsChecked = isBasic;
        EditorModeLabel.Text = isBasic ? "Básico (Visual)" : "Avanzado";
        BasicZoneBar.Visibility = isBasic ? Visibility.Visible : Visibility.Collapsed;
        BottomRow.Height = isBasic ? new GridLength(0) : new GridLength(170);

        // Hide advanced clutter in BasicVisual mode
        AdvancedFileActions.Visibility = isBasic ? Visibility.Collapsed : Visibility.Visible;
        AdvancedDeployToolsCard.Visibility = isBasic ? Visibility.Collapsed : Visibility.Visible;
        NavExplorer.Visibility = isBasic ? Visibility.Collapsed : Visibility.Visible;
        NavGuide.Visibility = isBasic ? Visibility.Collapsed : Visibility.Visible;
        NavScheme.Visibility = isBasic ? Visibility.Collapsed : Visibility.Visible;
        JumpLineBtn.Visibility = isBasic ? Visibility.Collapsed : Visibility.Visible;

        BasicGeomCard.Visibility = isBasic ? Visibility.Visible : Visibility.Collapsed;
        AdvancedGeomCard.Visibility = isBasic ? Visibility.Collapsed : Visibility.Visible;
        InspFgColor.Visibility = isBasic ? Visibility.Collapsed : Visibility.Visible;
        InspBgColor.Visibility = isBasic ? Visibility.Collapsed : Visibility.Visible;

        LblFgColor.Text = isBasic ? "Color del texto / ícono" : "fgcolor";
        LblBgColor.Text = isBasic ? "Color de fondo" : "bgcolor / fillcolor";
        AdvancedPropsGroup.Visibility = isBasic ? Visibility.Collapsed : Visibility.Visible;
        ApplyInspectorBtn.Visibility = isBasic ? Visibility.Collapsed : Visibility.Visible;
        AdvRestoreElementBtn.Visibility = isBasic ? Visibility.Collapsed : Visibility.Visible;
        ApplyInspLabel.Text = isBasic ? "Aplicar cambios" : "Aplicar al Código VDF";

        Wireframe.GroupShadows = isBasic;
        Wireframe.FriendlyLabels = isBasic;

        if (isBasic)
        {
            Wireframe.MockInGame = true;
            SetViewMode("Wireframe");
            if (!string.IsNullOrEmpty(_activeProjectRoot))
            {
                BuildQuickTokensPanel();
                SelectSidebar("Tokens");
                ShowCompositeHud();
            }
        }
        else
        {
            _isCompositeHudView = false;
            Wireframe.MockInGame = MenuMockInGame.IsChecked;
            SetViewMode("Split");
            if (!string.IsNullOrEmpty(_activeProjectRoot))
            {
                BuildQuickTokensPanel();
                SelectSidebar("Explorer");
                if (_activeFilePath != null && File.Exists(_activeFilePath))
                    OpenFile(_activeFilePath);
            }
        }

        if (persist && !string.IsNullOrEmpty(_activeProjectRoot))
            _projectManager?.SetProjectMode(_activeProjectRoot, mode);
    }

    private void ShowCompositeHud()
    {
        if (string.IsNullOrEmpty(_activeProjectRoot)) return;
        _isCompositeHudView = true;
        ActiveFileTitle.Text = "Todo el HUD (Vista Completa)";
        ModifiedVsBasePill.Visibility = Visibility.Collapsed;
        UpdateActiveZonePill("AllHud");
        SetDirty(false);
        RefreshWireframeAndDiagnostics();
    }

    private void UpdateActiveZonePill(string? targetTag)
    {
        var map = new (RadioButton Btn, string Tag)[]
        {
            (ZoneAllBtn, "AllHud"),
            (ZoneHealthBtn, "resource/ui/hudplayerhealth.res"),
            (ZoneAmmoBtn, "resource/ui/hudammoweapons.res"),
            (ZoneUberBtn, "resource/ui/hudmediccharge.res"),
            (ZoneDamageBtn, "resource/ui/huddamageaccount.res"),
            (ZoneKillfeedBtn, "scripts/hudlayout.res"),
            (ZoneTargetBtn, "resource/ui/targetid.res"),
            (ZoneScoreboardBtn, "resource/ui/scoreboard.res"),
            (ZoneMenuBtn, "resource/ui/mainmenuoverride.res"),
            (ZoneMatchBtn, "resource/ui/hudmatchstatus.res"),
            (ZoneMetersBtn, "resource/ui/huditemeffectmeter.res"),
            (ZoneFreezeBtn, "resource/ui/freezepanel_basic.res"),
            (ZoneClassesBtn, "resource/ui/classselection.res")
        };

        var normalized = (targetTag ?? "AllHud").Replace('\\', '/');
        bool anyMatched = false;
        foreach (var (btn, tag) in map)
        {
            bool match = string.Equals(normalized, tag, StringComparison.OrdinalIgnoreCase);
            btn.IsChecked = match;
            if (match) anyMatched = true;
        }
        if (!anyMatched && _isCompositeHudView)
            ZoneAllBtn.IsChecked = true;
    }

    private static string GetFriendlyZoneTitle(string relativePath)
    {
        return relativePath.Replace('\\', '/').ToLowerInvariant() switch
        {
            "resource/ui/hudplayerhealth.res" => "Salud del Jugador",
            "resource/ui/hudammoweapons.res" => "Munición y Carga",
            "resource/ui/hudmediccharge.res" => "Carga de Über",
            "resource/ui/huddamageaccount.res" => "Números de Daño",
            "scripts/hudlayout.res" => "Killfeed y Elementos Libres",
            "resource/ui/targetid.res" => "TargetID (Objetivo)",
            "resource/ui/scoreboard.res" => "Scoreboard (Tabla)",
            "resource/ui/mainmenuoverride.res" => "Menú Principal",
            "resource/ui/hudmatchstatus.res" => "Match HUD (Reloj y Equipos)",
            "resource/ui/huditemeffectmeter.res" => "Medidores de Clase (Grupo)",
            "resource/ui/freezepanel_basic.res" => "FreezeCam (Cámara de Muerte)",
            "resource/ui/classselection.res" => "Selección de Clase",
            _ => Path.GetFileName(relativePath)
        };
    }

    private void RefreshSchemeAndFiles()
    {
        _schemeIndex = SchemeIndexer.Build(_activeProjectRoot);

        _allFiles = Directory.GetFiles(_activeProjectRoot, "*.*", SearchOption.AllDirectories)
            .Where(f =>
            {
                var ext = Path.GetExtension(f).ToLowerInvariant();
                return ext is ".res" or ".txt" or ".cfg" or ".vdf";
            })
            .Select(f =>
            {
                var rel = Path.GetRelativePath(_activeProjectRoot, f).Replace('\\', '/');
                bool mod = _guideService?.IsFileModifiedVsBase(_activeProjectRoot, rel) ?? false;
                return new FileEntryItem(Path.GetFileName(f), rel, f, mod);
            })
            .OrderBy(x => x.RelativePath, StringComparer.OrdinalIgnoreCase)
            .ToList();

        ApplyFileFilter();

        _allSchemeItems.Clear();
        foreach (var c in _schemeIndex.Colors.Values.OrderBy(c => c.Name))
        {
            var brush = new SolidColorBrush(Color.FromArgb(c.A, c.R, c.G, c.B));
            _allSchemeItems.Add(new SchemeEntryItem(c.Name, $"Color ({c.RawValue}) {c.Comment}", c.FilePath, c.Line, brush));
        }
        foreach (var f in _schemeIndex.Fonts.Values.OrderBy(f => f.Name))
        {
            _allSchemeItems.Add(new SchemeEntryItem(f.Name, $"Font: {f.FontFamily} ({f.Tall}px)", f.FilePath, f.Line,
                TryFindResource("DuoPurpleBrush") as Brush ?? Brushes.MediumPurple));
        }
        foreach (var b in _schemeIndex.Borders.Values.OrderBy(b => b.Name))
        {
            _allSchemeItems.Add(new SchemeEntryItem(b.Name, $"Border ({b.BorderType})", b.FilePath, b.Line,
                TryFindResource("DuoBlueBrush") as Brush ?? Brushes.DeepSkyBlue));
        }
        ApplySchemeFilter();
    }

    private void ApplyFileFilter()
    {
        var q = FileFilterBox.Text.Trim();
        var filtered = string.IsNullOrEmpty(q)
            ? _allFiles
            : _allFiles.Where(f => f.RelativePath.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        var folderBrush = TryFindResource("DuoYellowBrush") as Brush ?? Brushes.Gold;
        var resBrush = TryFindResource("DuoBlueBrush") as Brush ?? Brushes.DeepSkyBlue;
        var cfgBrush = TryFindResource("DuoGreenBrush") as Brush ?? Brushes.LimeGreen;
        var animBrush = TryFindResource("DuoPurpleBrush") as Brush ?? Brushes.MediumPurple;
        var vdfBrush = TryFindResource("DuoOrangeBrush") as Brush ?? Brushes.Orange;

        var folderIcon = TryFindResource("IconFolder") as Geometry;
        var fileIcon = TryFindResource("IconFile") as Geometry;
        var codeIcon = TryFindResource("IconCode") as Geometry;

        var rootName = string.IsNullOrEmpty(_activeProjectRoot)
            ? "HUD"
            : Path.GetFileName(_activeProjectRoot.TrimEnd('\\', '/'));

        var rootNode = new FileTreeNode
        {
            Name = $"HUD \"{rootName}\"",
            RelativePath = string.Empty,
            FullPath = _activeProjectRoot,
            IsDirectory = true,
            IsExpanded = true,
            IconGeometry = TryFindResource("IconWireframe") as Geometry ?? folderIcon,
            IconBrush = resBrush
        };

        var dirMap = new Dictionary<string, FileTreeNode>(StringComparer.OrdinalIgnoreCase)
        {
            [string.Empty] = rootNode
        };

        bool filtering = !string.IsNullOrEmpty(q);

        foreach (var file in filtered)
        {
            var parts = file.RelativePath.Split('/');
            string currentRel = string.Empty;
            FileTreeNode parent = rootNode;

            for (int i = 0; i < parts.Length - 1; i++)
            {
                var part = parts[i];
                currentRel = string.IsNullOrEmpty(currentRel) ? part : $"{currentRel}/{part}";
                if (!dirMap.TryGetValue(currentRel, out var dirNode))
                {
                    dirNode = new FileTreeNode
                    {
                        Name = part,
                        RelativePath = currentRel,
                        FullPath = Path.Combine(_activeProjectRoot, currentRel.Replace('/', Path.DirectorySeparatorChar)),
                        IsDirectory = true,
                        IsExpanded = filtering || currentRel is "cfg" or "resource" or "scripts",
                        IconGeometry = folderIcon,
                        IconBrush = folderBrush
                    };
                    dirMap[currentRel] = dirNode;
                    parent.Children.Add(dirNode);
                }
                if (file.IsModified) dirNode.IsModified = true;
                parent = dirNode;
            }

            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            parent.Children.Add(new FileTreeNode
            {
                Name = file.FileName,
                RelativePath = file.RelativePath,
                FullPath = file.FullPath,
                IsDirectory = false,
                IsModified = file.IsModified,
                IconGeometry = ext == ".res" ? codeIcon : fileIcon,
                IconBrush = ext switch
                {
                    ".res" => resBrush,
                    ".cfg" => cfgBrush,
                    ".txt" => animBrush,
                    _ => vdfBrush
                }
            });
        }

        SortTreeRecursive(rootNode);
        _rootTreeNode = rootNode;
        FileTreeView.ItemsSource = new ObservableCollection<FileTreeNode> { rootNode };
        if (!string.IsNullOrEmpty(_activeFilePath))
            SyncExplorerSelection(_activeFilePath);
    }

    private static void SortTreeRecursive(FileTreeNode node)
    {
        if (node.Children.Count == 0) return;
        var sorted = node.Children
            .OrderByDescending(c => c.IsDirectory)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        node.Children.Clear();
        foreach (var item in sorted)
        {
            node.Children.Add(item);
            if (item.IsDirectory) SortTreeRecursive(item);
        }
    }

    private void ApplySchemeFilter()
    {
        var q = SchemeSearchBox.Text.Trim();
        SchemeListBox.ItemsSource = string.IsNullOrEmpty(q)
            ? _allSchemeItems
            : _allSchemeItems.Where(s =>
                s.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                s.Detail.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private void OpenFile(string fullPath, int? goToLine = null)
    {
        if (!File.Exists(fullPath)) return;

        // Auto-save pending edits before switching to another file so edits never vanish
        if (_isDirty && !string.IsNullOrEmpty(_activeFilePath) &&
            !string.Equals(Path.GetFullPath(_activeFilePath), Path.GetFullPath(fullPath), StringComparison.OrdinalIgnoreCase))
        {
            PersistActiveFile($"Auto-guardado: {Path.GetFileName(_activeFilePath)}", notifyTf2: false);
        }

        _activeFilePath = fullPath;
        _activeRelativePath = Path.GetRelativePath(_activeProjectRoot, fullPath).Replace('\\', '/');
        ActiveFileTitle.Text = _editorMode == HudEditorMode.BasicVisual
            ? GetFriendlyZoneTitle(_activeRelativePath)
            : _activeRelativePath;
        if (_editorMode == HudEditorMode.BasicVisual && !_isCompositeHudView)
            UpdateActiveZonePill(_activeRelativePath);
        _selectedBox = null;
        Wireframe.SelectedKey = null;
        ShowInspectorEmpty();

        var raw = File.ReadAllText(fullPath);
        _undoStack.EnsureInitialized(fullPath, raw);
        CodeEditor.Text = raw;
        SetDirty(false);
        SyncActiveHudToTf2CustomIfCopied();
        UpdateModifiedBadge();
        UpdateUndoRedoButtons();

        ParseAndRefreshActivePreview(raw);
        SyncExplorerSelection(fullPath);

        if (goToLine.HasValue)
            CodeEditor.GoToLine(goToLine.Value);
    }

    private void SyncExplorerSelection(string fullPath)
    {
        if (_rootTreeNode == null || _editorMode == HudEditorMode.BasicVisual) return;
        var targetCanonical = Path.GetFullPath(fullPath);

        var chain = new List<FileTreeNode>();
        if (!FindNodeChain(_rootTreeNode, targetCanonical, chain))
            return;

        _suppressTreeSync = true;
        try
        {
            ClearSelectionRecursive(_rootTreeNode);
            for (int i = 0; i < chain.Count - 1; i++)
                chain[i].IsExpanded = true;

            var leaf = chain[^1];
            leaf.IsSelected = true;

            Dispatcher.BeginInvoke(() =>
            {
                _suppressTreeSync = true;
                try
                {
                    ItemsControl? containerHost = FileTreeView;
                    TreeViewItem? currentTvi = null;
                    foreach (var node in chain)
                    {
                        if (containerHost == null) break;
                        containerHost.UpdateLayout();
                        currentTvi = containerHost.ItemContainerGenerator.ContainerFromItem(node) as TreeViewItem;
                        if (currentTvi == null) break;
                        if (node.IsDirectory) currentTvi.IsExpanded = true;
                        containerHost = currentTvi;
                    }
                    currentTvi?.BringIntoView();
                }
                finally
                {
                    _suppressTreeSync = false;
                }
            }, DispatcherPriority.Loaded);
        }
        finally
        {
            _suppressTreeSync = false;
        }
    }

    private static bool FindNodeChain(FileTreeNode current, string targetCanonical, List<FileTreeNode> chain)
    {
        chain.Add(current);
        if (!current.IsDirectory && !string.IsNullOrEmpty(current.FullPath))
        {
            if (string.Equals(Path.GetFullPath(current.FullPath), targetCanonical, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        foreach (var child in current.Children)
        {
            if (FindNodeChain(child, targetCanonical, chain))
                return true;
        }

        chain.RemoveAt(chain.Count - 1);
        return false;
    }

    private static void ClearSelectionRecursive(FileTreeNode node)
    {
        if (node.IsSelected) node.IsSelected = false;
        foreach (var c in node.Children)
            ClearSelectionRecursive(c);
    }

    private void ParseAndRefreshActivePreview(string text)
    {
        if (_activeFilePath == null) return;
        var ext = Path.GetExtension(_activeFilePath).ToLowerInvariant();
        var fileName = Path.GetFileName(_activeFilePath).ToLowerInvariant();

        if (ext == ".txt" && fileName.Contains("animations"))
        {
            _activeVdfDoc = null;
            _activeAnimDoc = HudAnimationsParser.Parse(text, _activeFilePath);
            Wireframe.Visibility = Visibility.Collapsed;
            AnimTimeline.Visibility = Visibility.Visible;
            AnimTimeline.LoadAnimations(_activeAnimDoc);
            DiagnosticsList.ItemsSource = null;
            ShowInspectorEmpty();
            return;
        }

        AnimTimeline.Visibility = Visibility.Collapsed;
        Wireframe.Visibility = Visibility.Visible;

        if (ext is ".res" or ".vdf" or ".txt")
        {
            _activeAnimDoc = null;
            _activeVdfDoc = VdfParser.Parse(text, _activeFilePath);
            RefreshWireframeAndDiagnostics();
        }
        else
        {
            _activeVdfDoc = null;
            Wireframe.SetScene([], _schemeIndex, _aspectRatio);
            DiagnosticsList.ItemsSource = null;
            ShowInspectorEmpty();
        }
    }

    private void RefreshWireframeAndDiagnostics()
    {
        if (_schemeIndex == null) return;
        SyncCenterCrosshairPreview();
        Wireframe.IsCompositeHudView = _isCompositeHudView;
        Wireframe.ShowTvmPreview = !string.IsNullOrEmpty(_activeProjectRoot) &&
                                   _guideService?.GetTransparentViewmodelsEnabled(_activeProjectRoot!) == true;

        if (_isCompositeHudView && !string.IsNullOrEmpty(_activeProjectRoot))
        {
            var rawComposite = VguiLayoutSolver.SolveCompositeHud(_activeProjectRoot, _aspectRatio, _minmode, includeHidden: Wireframe.ShowHidden);
            var compositeBoxes = _editorMode == HudEditorMode.BasicVisual
                ? HudUnifiedBlocksService.FilterUnifiedBasicBlocks(rawComposite, _aspectRatio)
                : rawComposite;
            Wireframe.SetScene(compositeBoxes, _schemeIndex, _aspectRatio);
            DiagnosticsList.ItemsSource = null;
            AiChatPanel.RefreshContextBadge();
            if (LayersPopup.IsOpen) RebuildLayersList();
            UpdateCanvasFloatingBar();
            return;
        }

        if (_activeVdfDoc == null) return;
        var rawBoxes = VguiLayoutSolver.SolveDocument(_activeProjectRoot, _activeVdfDoc, _aspectRatio, _minmode);
        var boxes = _editorMode == HudEditorMode.BasicVisual
            ? HudUnifiedBlocksService.FilterUnifiedBasicBlocks(
                VguiLayoutSolver.FilterForBasicZone(rawBoxes, _activeRelativePath, _aspectRatio, includeHidden: Wireframe.ShowHidden),
                _aspectRatio)
            : rawBoxes;
        Wireframe.SetScene(boxes, _schemeIndex, _aspectRatio);
        if (LayersPopup.IsOpen) RebuildLayersList();
        UpdateCanvasFloatingBar();
        AiChatPanel.RefreshContextBadge();

        var diags = SchemeIndexer.LintUiDocument(_activeProjectRoot, _activeVdfDoc, _schemeIndex);
        var warnBrush = TryFindResource("DuoYellowBrush") as Brush ?? Brushes.Gold;
        var errBrush = TryFindResource("DuoRedBrush") as Brush ?? Brushes.Red;
        var infoBrush = TryFindResource("DuoBlueBrush") as Brush ?? Brushes.DeepSkyBlue;

        DiagnosticsList.ItemsSource = diags.Select(d => new DiagnosticItem(
            d.Code,
            d.Message,
            $"{Path.GetFileName(d.FilePath)}:{d.Line}",
            d.FilePath,
            d.Line,
            d.Severity switch
            {
                VdfDiagnosticSeverity.Error => errBrush,
                VdfDiagnosticSeverity.Warning => warnBrush,
                _ => infoBrush
            })).ToList();
    }

    private void CodeEditor_TextModified(object? sender, string newText)
    {
        if (_activeFilePath != null)
            _undoStack.PushSnapshot(_activeFilePath, newText);
        SetDirty(true);
        UpdateUndoRedoButtons();
        ParseAndRefreshActivePreview(newText);
    }

    private void EnsureActiveDocForBox(SolvedControlBox box)
    {
        if (string.IsNullOrEmpty(box.SourceFilePath) || !File.Exists(box.SourceFilePath))
            return;
        if (_activeFilePath != null && string.Equals(Path.GetFullPath(_activeFilePath), Path.GetFullPath(box.SourceFilePath), StringComparison.OrdinalIgnoreCase) && _activeVdfDoc != null)
            return;

        _activeFilePath = box.SourceFilePath;
        _activeRelativePath = Path.GetRelativePath(_activeProjectRoot, box.SourceFilePath).Replace('\\', '/');
        var raw = File.ReadAllText(box.SourceFilePath);
        _undoStack.EnsureInitialized(box.SourceFilePath, raw);
        CodeEditor.Text = raw;
        _activeVdfDoc = VdfParser.Parse(raw, box.SourceFilePath);
    }

    private void Wireframe_MultiSelectionChanged(object? sender, IReadOnlyList<SolvedControlBox> boxes)
    {
        _multiSelectedBoxes = [.. boxes];
        if (_multiSelectedBoxes.Count > 1)
        {
            _selectedBox = _multiSelectedBoxes[0];
            ApplyPropertyIntersectionToInspector(_multiSelectedBoxes);
        }
        else if (_multiSelectedBoxes.Count == 1)
        {
            Wireframe_BoxSelected(this, _multiSelectedBoxes[0]);
        }
        else
        {
            _selectedBox = null;
            ShowInspectorEmpty();
        }
    }

    private void Wireframe_BoxSelected(object? sender, SolvedControlBox? box)
    {
        _selectedBox = box;
        if (box == null)
        {
            _multiSelectedBoxes.Clear();
            ShowInspectorEmpty();
            return;
        }

        if (!_multiSelectedBoxes.Any(b => b.SectionKey.Equals(box.SectionKey, StringComparison.OrdinalIgnoreCase)))
            _multiSelectedBoxes = [box];

        EnsureActiveDocForBox(box);
        ApplyPropertyIntersectionToInspector(_multiSelectedBoxes);
    }

    private void ApplyPropertyIntersectionToInspector(IReadOnlyList<SolvedControlBox> selection)
    {
        if (selection.Count == 0)
        {
            ShowInspectorEmpty();
            return;
        }

        InspectorEmptyCard.Visibility = Visibility.Collapsed;
        InspectorForm.Visibility = Visibility.Visible;

        var primary = selection[0];
        bool multi = selection.Count > 1;
        var inter = PropertyIntersectionService.Compute(selection, _schemeIndex);

        if (multi)
        {
            InspControlTitle.Text = $"{inter.SelectionCount} elementos seleccionados";
            InspControlClass.Text = "Arrastra en grupo, alínea o edita propiedades comunes";
        }
        else
        {
            InspControlTitle.Text = _editorMode == HudEditorMode.BasicVisual
                ? HudControlGrouping.GetFriendlyName(primary.SectionKey, primary.FieldName)
                : primary.FieldName;
            InspControlClass.Text = _editorMode == HudEditorMode.BasicVisual
                ? (Path.GetFileName(primary.SourceFilePath ?? _activeRelativePath ?? string.Empty))
                : (string.IsNullOrEmpty(primary.ControlName) ? "VGUI Section" : primary.ControlName);
        }

        InspMultiNote.Visibility = multi ? Visibility.Visible : Visibility.Collapsed;
        JumpLineBtn.Visibility = multi ? Visibility.Collapsed : Visibility.Visible;
        InspInheritedBadge.Visibility = !multi && _editorMode == HudEditorMode.AdvancedCode && primary.IsInheritedFromBase
            ? Visibility.Visible
            : Visibility.Collapsed;

        if (!multi)
        {
            var sec = _activeVdfDoc?.PrimarySection?.FindSectionRecursive(primary.SectionKey);
            InspXpos.Text = sec?.GetValue("xpos", _minmode) ?? ((int)Math.Round(primary.X)).ToString(CultureInfo.InvariantCulture);
            InspYpos.Text = sec?.GetValue("ypos", _minmode) ?? ((int)Math.Round(primary.Y)).ToString(CultureInfo.InvariantCulture);
            InspWide.Text = sec?.GetValue("wide", _minmode) ?? ((int)Math.Round(primary.Width)).ToString(CultureInfo.InvariantCulture);
            InspTall.Text = sec?.GetValue("tall", _minmode) ?? ((int)Math.Round(primary.Height)).ToString(CultureInfo.InvariantCulture);
            InspZpos.Text = sec?.GetValue("zpos", _minmode) ?? primary.ZPos.ToString(CultureInfo.InvariantCulture);
            InspAlpha.Text = sec?.GetValue("Alpha", _minmode) ?? primary.Alpha.ToString(CultureInfo.InvariantCulture);
            InspVisible.IsChecked = primary.Visible;
            InspBasicVisible.IsChecked = primary.Visible;
            InspEnabled.IsChecked = primary.Enabled;

            InspFgColor.Text = primary.FgColorRaw ?? string.Empty;
            InspBgColor.Text = primary.FillColorRaw ?? primary.BgColorRaw ?? string.Empty;
            InspFont.Text = primary.FontName ?? string.Empty;
            InspLabelText.Text = primary.LabelText ?? string.Empty;

            var siblingNames = _activeVdfDoc?.PrimarySection?.Sections
                .Select(s => s.GetValue("fieldName") ?? s.Key)
                .Where(n => !string.Equals(n, primary.FieldName, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n)
                .ToList() ?? [];
            siblingNames.Insert(0, string.Empty);
            InspPinSibling.ItemsSource = siblingNames;
            InspPinSibling.Text = primary.PinToSibling ?? string.Empty;

            var cornerRaw = sec?.GetValue("pin_to_sibling_corner", _minmode) ?? "0";
            InspPinCorner.SelectedIndex = int.TryParse(cornerRaw, out int cIdx) && cIdx >= 0 && cIdx < 8 ? cIdx : 0;
        }
        else
        {
            InspXpos.Text = "(Varios valores)";
            InspYpos.Text = "(Varios valores)";
            InspWide.Text = inter.WidthDisplay;
            InspTall.Text = inter.HeightDisplay;
            InspZpos.Text = "(Varios)";
            InspAlpha.Text = "(Varios)";
            InspVisible.IsChecked = inter.SharedVisible;
            InspBasicVisible.IsChecked = inter.SharedVisible;
            InspFgColor.Text = inter.FgColorDisplay;
            InspBgColor.Text = inter.BgColorDisplay;
            InspFont.Text = inter.FontDisplay;
            InspLabelText.Text = inter.LabelTextDisplay;
        }

        // VS 2026 Property Intersection: hide fields not shared by all selected controls
        BasicSizeRow.Visibility = inter.CanEditSize ? Visibility.Visible : Visibility.Collapsed;
        InspFgRow.Visibility = inter.CanEditFgColor ? Visibility.Visible : Visibility.Collapsed;
        InspBgRow.Visibility = inter.CanEditBgColor ? Visibility.Visible : Visibility.Collapsed;
        InspColorsCard.Visibility = inter.CanEditFgColor || inter.CanEditBgColor || (!multi && _editorMode == HudEditorMode.AdvancedCode)
            ? Visibility.Visible
            : Visibility.Collapsed;
        InspFontRow.Visibility = inter.CanEditFont ? Visibility.Visible : Visibility.Collapsed;
        InspLabelTextRow.Visibility = inter.CanEditText ? Visibility.Visible : Visibility.Collapsed;
        InspPinRow.Visibility = multi ? Visibility.Collapsed : Visibility.Visible;

        bool isSingleCustom = !multi && HudCustomElementsService.IsCustomElementKey(primary.SectionKey);
        bool isSingleCustomLabel = isSingleCustom && primary.SectionKey.StartsWith("CustomLabel_", StringComparison.OrdinalIgnoreCase);
        BasicCustomTextRow.Visibility = isSingleCustomLabel ? Visibility.Visible : Visibility.Collapsed;
        if (isSingleCustomLabel)
        {
            InspBasicLabelBox.Text = primary.LabelText ?? string.Empty;
            _suppressLabelFontSync = true;
            InspBasicLabelFontCombo.SelectedItem = primary.FontName ?? "G_FontMedium";
            _suppressLabelFontSync = false;
        }

        RestoreSingleElementBtn.Visibility = (!multi && !isSingleCustom) ? Visibility.Visible : Visibility.Collapsed;
        DuplicateCustomElementBtn.Visibility = inter.CanDuplicate ? Visibility.Visible : Visibility.Collapsed;
        DeleteCustomElementBtn.Visibility = inter.CanDeleteCustom ? Visibility.Visible : Visibility.Collapsed;

        InspFgPicker.SetValueFromVdf(InspFgColor.Text == "(Varios valores)" ? string.Empty : InspFgColor.Text, _schemeIndex);
        InspBgPicker.SetValueFromVdf(InspBgColor.Text == "(Varios valores)" ? string.Empty : InspBgColor.Text, _schemeIndex);

        AiChatPanel.RefreshContextBadge();
        UpdateCanvasFloatingBar(inter);
    }

    private void UpdateCanvasFloatingBar(PropertyIntersectionResult? precomputed = null)
    {
        if (Wireframe.PureInGamePreview ||
            Wireframe.Visibility != Visibility.Visible ||
            ModelStudio3DView.Visibility == Visibility.Visible ||
            _multiSelectedBoxes.Count == 0)
        {
            CanvasFloatingBar.Visibility = Visibility.Collapsed;
            return;
        }

        var bounds = Wireframe.GetScreenBoundsForBoxes(_multiSelectedBoxes);
        if (bounds.IsEmpty || Wireframe.ActualWidth < 80 || Wireframe.ActualHeight < 80)
        {
            CanvasFloatingBar.Visibility = Visibility.Collapsed;
            return;
        }

        var inter = precomputed ?? PropertyIntersectionService.Compute(_multiSelectedBoxes, _schemeIndex);
        FloatingBarTitle.Text = _multiSelectedBoxes.Count > 1
            ? $"{_multiSelectedBoxes.Count} elem."
            : HudControlGrouping.GetFriendlyName(_multiSelectedBoxes[0].SectionKey, _multiSelectedBoxes[0].FieldName);

        if (FloatingBarTitle.Text.Length > 18)
            FloatingBarTitle.Text = FloatingBarTitle.Text[..17] + "…";

        var colorSample = !string.IsNullOrWhiteSpace(_multiSelectedBoxes[0].FgColorRaw)
            ? _multiSelectedBoxes[0].FgColorRaw
            : (_multiSelectedBoxes[0].FillColorRaw ?? _multiSelectedBoxes[0].BgColorRaw ?? "255 255 255 255");
        FloatingColorPicker.SetValueFromVdf(colorSample, _schemeIndex);
        FloatingVisibleBtn.Content = inter.SharedVisible == false ? "Mostrar" : "Ocultar";
        FloatingDupBtn.Visibility = inter.CanDuplicate ? Visibility.Visible : Visibility.Collapsed;
        FloatingDelBtn.Visibility = inter.CanDeleteCustom ? Visibility.Visible : Visibility.Collapsed;

        CanvasFloatingBar.Visibility = Visibility.Visible;
        CanvasFloatingBar.Margin = new Thickness(0);
        CanvasFloatingBar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double barWidth = Math.Max(180, CanvasFloatingBar.DesiredSize.Width);
        double barHeight = Math.Max(32, CanvasFloatingBar.DesiredSize.Height);
        double maxLeft = Math.Max(6, Wireframe.ActualWidth - barWidth - 8);
        double left = Math.Clamp(bounds.X + (bounds.Width - barWidth) / 2.0, 6, maxLeft);
        double top = bounds.Y - barHeight - 8;
        if (top < 6)
            top = Math.Min(Math.Max(6, Wireframe.ActualHeight - barHeight - 8), bounds.Bottom + 8);

        CanvasFloatingBar.Margin = new Thickness(left, top, 0, 0);
    }

    private void Wireframe_BoxGeometryCommitted(object? sender, (SolvedControlBox Box, double NewX, double NewY, double NewW, double NewH) e)
    {
        EnsureActiveDocForBox(e.Box);
        if (_activeVdfDoc?.PrimarySection == null) return;
        var sec = _activeVdfDoc.PrimarySection.FindSectionRecursive(e.Box.SectionKey)
                  ?? VguiLayoutSolver.MaterializeSectionFromBase(_activeProjectRoot, _activeVdfDoc, e.Box.SectionKey);
        if (sec == null)
        {
            ShowToast("No se encontró la definición VDF de este control", ToastKind.Warning);
            RefreshWireframeAndDiagnostics();
            return;
        }

        double vw = VguiLayoutSolver.GetVirtualWidth(_aspectRatio);
        double vh = VguiLayoutSolver.VirtualHeight;

        double dx = e.NewX - e.Box.X;
        double dy = e.NewY - e.Box.Y;
        bool isResize = Math.Abs(e.NewW - e.Box.Width) > 0.5 || Math.Abs(e.NewH - e.Box.Height) > 0.5;

        if (!isResize && Wireframe.GroupShadows)
        {
            HudControlGrouping.MoveControlGroup(_activeVdfDoc.PrimarySection, e.Box.SectionKey, dx, dy, vw, vh, _minmode);
        }
        else
        {
            string xKey = _minmode && sec.FindProperties("xpos_minmode").Any() ? "xpos_minmode" : "xpos";
            string yKey = _minmode && sec.FindProperties("ypos_minmode").Any() ? "ypos_minmode" : "ypos";
            string wKey = _minmode && sec.FindProperties("wide_minmode").Any() ? "wide_minmode" : "wide";
            string hKey = _minmode && sec.FindProperties("tall_minmode").Any() ? "tall_minmode" : "tall";

            double parentW = vw;
            double parentH = vh;
            if (sec.Parent != null && sec.Parent != _activeVdfDoc.PrimarySection)
            {
                parentW = VguiLayoutSolver.ResolveAxisSize(sec.Parent.GetValue("wide", _minmode), vw, vw);
                parentH = VguiLayoutSolver.ResolveAxisSize(sec.Parent.GetValue("tall", _minmode), vh, vh);
            }

            var oldXProp = sec.GetProperty(xKey);
            var oldYProp = sec.GetProperty(yKey);
            var oldWProp = sec.GetProperty(wKey);
            var oldHProp = sec.GetProperty(hKey);

            bool isKf = e.Box.SectionKey.Equals("HudDeathNotice", StringComparison.OrdinalIgnoreCase);
            if (!isKf)
            {
                sec.SetOrAddProperty(xKey, VguiLayoutSolver.FormatCoordinatePreservingAnchor(oldXProp?.Value, e.NewX - e.Box.ParentOffsetX, parentW, e.NewW), oldXProp?.Condition);
                sec.SetOrAddProperty(yKey, VguiLayoutSolver.FormatCoordinatePreservingAnchor(oldYProp?.Value, e.NewY - e.Box.ParentOffsetY, parentH, e.NewH), oldYProp?.Condition);
                sec.SetOrAddProperty(wKey, ((int)Math.Round(e.NewW)).ToString(CultureInfo.InvariantCulture), oldWProp?.Condition);
                sec.SetOrAddProperty(hKey, ((int)Math.Round(e.NewH)).ToString(CultureInfo.InvariantCulture), oldHProp?.Condition);
            }
            else
            {
                double oldW = VguiLayoutSolver.ResolveAxisSize(oldWProp?.Value, parentW, 628);
                double oldH = VguiLayoutSolver.ResolveAxisSize(oldHProp?.Value, parentH, 468);
                sec.SetOrAddProperty(wKey, ((int)Math.Clamp(Math.Round(oldW + (e.NewW - e.Box.Width)), 220, 720)).ToString(CultureInfo.InvariantCulture), oldWProp?.Condition);
                sec.SetOrAddProperty(hKey, ((int)Math.Clamp(Math.Round(oldH + (e.NewH - e.Box.Height)), 40, 480)).ToString(CultureInfo.InvariantCulture), oldHProp?.Condition);
            }
        }

        var updated = _activeVdfDoc.ToText();
        if (_activeFilePath != null) _undoStack.PushSnapshot(_activeFilePath, updated);
        CodeEditor.Text = updated;
        UpdateUndoRedoButtons();
        PersistActiveFile($"Posición guardada ({HudControlGrouping.GetFriendlyName(e.Box.SectionKey, e.Box.FieldName)})", notifyTf2: true);
        RefreshWireframeAndDiagnostics();
        var updatedBox = e.Box with { X = e.NewX, Y = e.NewY, Width = e.NewW, Height = e.NewH };
        Wireframe_BoxSelected(this, updatedBox);
    }

    private static bool IsConcreteInspectorValue(string? val) =>
        !string.IsNullOrWhiteSpace(val) && !val.TrimStart().StartsWith("(Varios", StringComparison.OrdinalIgnoreCase);

    private void ApplyInspector_Click(object sender, RoutedEventArgs e)
    {
        if (_multiSelectedBoxes.Count > 1)
        {
            ApplyBatchMutation(_multiSelectedBoxes, (_, sec) =>
            {
                if (IsConcreteInspectorValue(InspWide.Text))
                    sec.SetOrAddProperty(_minmode && sec.FindProperties("wide_minmode").Any() ? "wide_minmode" : "wide", InspWide.Text.Trim());
                if (IsConcreteInspectorValue(InspTall.Text))
                    sec.SetOrAddProperty(_minmode && sec.FindProperties("tall_minmode").Any() ? "tall_minmode" : "tall", InspTall.Text.Trim());
                if (InspVisible.IsChecked.HasValue)
                    sec.SetOrAddProperty("visible", InspVisible.IsChecked == true ? "1" : "0");
                if (IsConcreteInspectorValue(InspFgColor.Text))
                {
                    var fgKey = sec.FindProperties("fgcolor_override").Any() ? "fgcolor_override"
                        : sec.FindProperties("defaultFgColor_override").Any() ? "defaultFgColor_override"
                        : "fgcolor";
                    sec.SetOrAddProperty(fgKey, InspFgColor.Text.Trim());
                }
                if (IsConcreteInspectorValue(InspBgColor.Text))
                {
                    var bgKey = sec.FindProperties("fillcolor").Any() ? "fillcolor"
                        : sec.FindProperties("bgcolor_override").Any() ? "bgcolor_override"
                        : sec.FindProperties("defaultBgColor_override").Any() ? "defaultBgColor_override"
                        : "bgcolor";
                    sec.SetOrAddProperty(bgKey, InspBgColor.Text.Trim());
                }
                if (IsConcreteInspectorValue(InspFont.Text)) sec.SetOrAddProperty("font", InspFont.Text.Trim());
                if (IsConcreteInspectorValue(InspLabelText.Text)) sec.SetOrAddProperty("labelText", InspLabelText.Text);
            }, $"Propiedades comunes guardadas en {_multiSelectedBoxes.Count} elementos");
            return;
        }

        if (_selectedBox == null || _activeVdfDoc?.PrimarySection == null) return;
        var sec = _activeVdfDoc.PrimarySection.FindSectionRecursive(_selectedBox.SectionKey);
        if (sec == null)
        {
            MessageBox.Show("Este bloque proviene de #base. Para sobrescribirlo, añade la sección al archivo actual.",
                "Heredado de #base", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (IsConcreteInspectorValue(InspXpos.Text))
            sec.SetOrAddProperty(_minmode && sec.FindProperties("xpos_minmode").Any() ? "xpos_minmode" : "xpos", InspXpos.Text.Trim());
        if (IsConcreteInspectorValue(InspYpos.Text))
            sec.SetOrAddProperty(_minmode && sec.FindProperties("ypos_minmode").Any() ? "ypos_minmode" : "ypos", InspYpos.Text.Trim());
        if (IsConcreteInspectorValue(InspWide.Text))
            sec.SetOrAddProperty(_minmode && sec.FindProperties("wide_minmode").Any() ? "wide_minmode" : "wide", InspWide.Text.Trim());
        if (IsConcreteInspectorValue(InspTall.Text))
            sec.SetOrAddProperty(_minmode && sec.FindProperties("tall_minmode").Any() ? "tall_minmode" : "tall", InspTall.Text.Trim());
        if (IsConcreteInspectorValue(InspZpos.Text))
            sec.SetOrAddProperty("zpos", InspZpos.Text.Trim());
        if (IsConcreteInspectorValue(InspAlpha.Text))
            sec.SetOrAddProperty("Alpha", InspAlpha.Text.Trim());
        if (InspVisible.IsChecked.HasValue)
            sec.SetOrAddProperty("visible", InspVisible.IsChecked == true ? "1" : "0");
        if (InspEnabled.IsChecked.HasValue)
            sec.SetOrAddProperty("enabled", InspEnabled.IsChecked == true ? "1" : "0");

        if (IsConcreteInspectorValue(InspFgColor.Text))
        {
            var fgKey = sec.FindProperties("fgcolor_override").Any() ? "fgcolor_override"
                : sec.FindProperties("defaultFgColor_override").Any() ? "defaultFgColor_override"
                : "fgcolor";
            sec.SetOrAddProperty(fgKey, InspFgColor.Text.Trim());
        }
        if (IsConcreteInspectorValue(InspBgColor.Text))
        {
            var bgKey = sec.FindProperties("fillcolor").Any() ? "fillcolor"
                : sec.FindProperties("bgcolor_override").Any() ? "bgcolor_override"
                : sec.FindProperties("defaultBgColor_override").Any() ? "defaultBgColor_override"
                : "bgcolor";
            sec.SetOrAddProperty(bgKey, InspBgColor.Text.Trim());
        }
        if (IsConcreteInspectorValue(InspFont.Text)) sec.SetOrAddProperty("font", InspFont.Text.Trim());
        if (IsConcreteInspectorValue(InspLabelText.Text)) sec.SetOrAddProperty("labelText", InspLabelText.Text);
        if (!string.IsNullOrWhiteSpace(InspPinSibling.Text))
        {
            sec.SetOrAddProperty("pin_to_sibling", InspPinSibling.Text.Trim());
            if (InspPinCorner.SelectedIndex >= 0)
                sec.SetOrAddProperty("pin_to_sibling_corner", InspPinCorner.SelectedIndex.ToString(CultureInfo.InvariantCulture));
        }

        var updated = _activeVdfDoc.ToText();
        if (_activeFilePath != null) _undoStack.PushSnapshot(_activeFilePath, updated);
        CodeEditor.Text = updated;
        UpdateUndoRedoButtons();
        RefreshWireframeAndDiagnostics();
        PersistActiveFile($"Guardado {_selectedBox.FieldName} en {Path.GetFileName(_activeFilePath ?? "archivo")}", notifyTf2: true);
    }

    private void BuildGuidePanel()
    {
        GuideCardsHost.Children.Clear();
        var cardStyle = TryFindResource("DuoCardStyle") as Style;
        var textPrimary = TryFindResource("TextPrimaryBrush") as Brush ?? Brushes.White;
        var textSecondary = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray;
        var blue = TryFindResource("DuoBlueBrush") as Brush ?? Brushes.DeepSkyBlue;

        foreach (var item in HudGuideService.GetGuideCatalog())
        {
            var card = new Border { Style = cardStyle, Margin = new Thickness(0, 0, 0, 8), Cursor = Cursors.Hand };
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = item.Category.ToUpperInvariant(), FontSize = 10, FontWeight = FontWeights.ExtraBold, Foreground = blue });
            stack.Children.Add(new TextBlock { Text = item.Title, FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = textPrimary, Margin = new Thickness(0, 2, 0, 3) });
            stack.Children.Add(new TextBlock { Text = item.Description, FontSize = 11, TextWrapping = TextWrapping.Wrap, Foreground = textSecondary });
            stack.Children.Add(new TextBlock { Text = $"Elementos: {item.KeyElementsHint}", FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Foreground = textPrimary, Margin = new Thickness(0, 5, 0, 0), Opacity = 0.8 });

            string rel = item.RelativePath;
            card.MouseLeftButtonUp += (_, _) =>
            {
                var full = Path.Combine(_activeProjectRoot, rel.Replace('/', Path.DirectorySeparatorChar));
                OpenFile(full);
            };
            card.Child = stack;
            GuideCardsHost.Children.Add(card);
        }
    }

    private void DesignSubTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string tab) return;
        SelectDesignSubTab(tab);
    }

    private void SelectDesignSubTab(string tab)
    {
        _activeDesignSubTab = tab;
        DesignTabPalettesBtn.IsChecked = tab == "Palettes";
        DesignTabColorsBtn.IsChecked = tab == "Colors";
        DesignTabZonesBtn.IsChecked = tab == "Zones";
        BuildQuickTokensPanel();
    }

    private void BuildQuickTokensPanel()
    {
        TokensHost.Children.Clear();
        AddElementsExtrasHost.Children.Clear();
        if (_guideService == null || string.IsNullOrEmpty(_activeProjectRoot)) return;

        var cardStyle = TryFindResource("DuoCardStyle") as Style;
        var btnBlue = TryFindResource("DuoBlueButton") as Style;
        var btnSec = TryFindResource("DuoSecondaryButton") as Style;
        var inputStyle = TryFindResource("DuoInputBox") as Style;
        bool isBasic = _editorMode == HudEditorMode.BasicVisual;

        // Always populate "+ Agregar" extras (Mira + Viewmodels Transparentes) in its own dedicated panel
        BuildAddElementsExtras(cardStyle, btnBlue, inputStyle, isBasic);

        // Modularized "Diseño" tabs: Palettes | Colors | Zones
        if (_activeDesignSubTab == "Palettes")
        {
            AddPalettesAndThemeCard(cardStyle, btnSec);
            AddTypographyCard(cardStyle, btnSec);
            return;
        }

        if (_activeDesignSubTab == "Zones")
        {
            AddScoreboardAndMenuPresetsCard(cardStyle, btnSec);
            AddCustomVtfConverterCard(cardStyle, btnBlue, btnSec);
            return;
        }

        // Sub-tab "Colors": HUD Color Tokens (6 essential friendly colors in Basic mode, 32 detailed tokens in Advanced)
        var allColors = _guideService.ExtractToonColorTokens(_activeProjectRoot);
        if (isBasic)
        {
            var master = HudUnifiedBlocksService.ReadMasterColors(_activeProjectRoot);
            var masterCard = new Border { Style = cardStyle, Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(10) };
            var masterStack = new StackPanel();
            masterStack.Children.Add(new TextBlock
            {
                Text = "4 Colores Maestros (Todo el HUD)",
                FontWeight = FontWeights.ExtraBold,
                FontSize = 12,
                Foreground = TryFindResource("DuoBlueBrush") as Brush ?? Brushes.DeepSkyBlue
            });
            masterStack.Children.Add(new TextBlock
            {
                Text = "Un toque cambia múltiples controles a la vez.",
                FontSize = 10.5,
                Foreground = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray,
                Margin = new Thickness(0, 2, 0, 8)
            });

            void AddMasterRow(string label, string initialRgba, Func<HudMasterPalette, string, HudMasterPalette> mutate)
            {
                var dock = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
                var picker = new DuoColorPickerControl { VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(picker, Dock.Right);
                picker.SetValueFromVdf(initialRgba, _schemeIndex, allowTokenSelection: false);
                picker.ColorPicked += (_, rgba) =>
                {
                    var latest = HudUnifiedBlocksService.ReadMasterColors(_activeProjectRoot);
                    var next = mutate(latest, rgba);
                    HudUnifiedBlocksService.ApplyMasterColors(_activeProjectRoot, next);
                    RefreshAfterTokenEdit("resource/clientscheme_colors.res");
                    ShowToast($"{label} aplicado en cascada a todo el HUD", ToastKind.Success);
                };
                dock.Children.Add(picker);
                dock.Children.Add(new TextBlock
                {
                    Text = label,
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 11.5,
                    VerticalAlignment = VerticalAlignment.Center
                });
                masterStack.Children.Add(dock);
            }

            AddMasterRow("Principal / Acento (Über, Hover)", master.AccentRgba, (p, v) => p with { AccentRgba = v });
            AddMasterRow("Texto y Números Normales", master.NormalTextRgba, (p, v) => p with { NormalTextRgba = v });
            AddMasterRow("Alerta / Vida y Munición Baja", master.AlertRgba, (p, v) => p with { AlertRgba = v });
            AddMasterRow("Overheal / Curación", master.HealRgba, (p, v) => p with { HealRgba = v });
            masterCard.Child = masterStack;
            TokensHost.Children.Add(masterCard);

            var essentialNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["G_Highlight"] = "Color Principal",
                ["G_HealthValue"] = "Texto de Vida",
                ["G_Overheal"] = "Vida con Overheal",
                ["G_LowHealthValue"] = "Vida Crítica",
                ["G_AmmoClipValue"] = "Munición",
                ["G_PanelBg"] = "Fondo de Paneles"
            };

            foreach (var tok in allColors.Where(c => essentialNames.ContainsKey(c.Name)))
            {
                var cCard = new Border { Style = cardStyle, Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(10) };
                var dock = new DockPanel();
                var picker = new DuoColorPickerControl { VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(picker, Dock.Right);
                var rawVal = SchemeIndexer.FormatRgba(tok.R, tok.G, tok.B, tok.A);
                picker.SetValueFromVdf(rawVal, _schemeIndex, allowTokenSelection: false);

                string tokName = tok.Name;
                picker.ColorPicked += (_, pickedRgba) => UpdateToonColorToken(tokName, pickedRgba);

                dock.Children.Add(picker);
                dock.Children.Add(new TextBlock
                {
                    Text = essentialNames[tok.Name],
                    FontWeight = FontWeights.Bold,
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center
                });
                cCard.Child = dock;
                TokensHost.Children.Add(cCard);
            }
            return;
        }

        foreach (var tok in allColors.Take(32))
        {
            var cCard = new Border { Style = cardStyle, Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(10) };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var picker = new DuoColorPickerControl { VerticalAlignment = VerticalAlignment.Center };
            var rawVal = SchemeIndexer.FormatRgba(tok.R, tok.G, tok.B, tok.A);
            picker.SetValueFromVdf(rawVal, _schemeIndex, allowTokenSelection: false);
            Grid.SetColumn(picker, 0);
            grid.Children.Add(picker);

            var info = new StackPanel { Margin = new Thickness(6, 0, 6, 0) };
            info.Children.Add(new TextBlock { Text = tok.Name, FontWeight = FontWeights.Bold, FontSize = 11.5 });
            if (!string.IsNullOrEmpty(tok.Description))
                info.Children.Add(new TextBlock { Text = tok.Description, FontSize = 10, Foreground = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray, TextTrimming = TextTrimming.CharacterEllipsis });

            var valBox = new TextBox { Style = inputStyle, Text = rawVal, Margin = new Thickness(0, 4, 0, 0), FontSize = 11 };
            info.Children.Add(valBox);
            Grid.SetColumn(info, 1);
            grid.Children.Add(info);

            string tokName = tok.Name;
            string baseVal = tok.BaseRawValue;
            picker.ColorPicked += (_, pickedRgba) =>
            {
                valBox.Text = pickedRgba;
                UpdateToonColorToken(tokName, pickedRgba);
            };

            var btns = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var saveTok = new Button { Style = btnBlue, Content = "OK", Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 0, 4) };
            saveTok.Click += (_, _) =>
            {
                if (SchemeIndexer.TryParseRgba(valBox.Text, out byte nr, out byte ng, out byte nb, out byte na))
                {
                    var formatted = SchemeIndexer.FormatRgba(nr, ng, nb, na);
                    picker.SetValueFromVdf(formatted, _schemeIndex, allowTokenSelection: false);
                    UpdateToonColorToken(tokName, formatted);
                }
            };
            btns.Children.Add(saveTok);

            if (tok.IsModifiedVsBase)
            {
                var resetTok = new Button { Style = btnSec, Content = "Base", Padding = new Thickness(6, 2, 6, 2) };
                resetTok.Click += (_, _) =>
                {
                    valBox.Text = baseVal;
                    UpdateToonColorToken(tokName, baseVal);
                    BuildQuickTokensPanel();
                };
                btns.Children.Add(resetTok);
            }

            Grid.SetColumn(btns, 2);
            grid.Children.Add(btns);
            cCard.Child = grid;
            TokensHost.Children.Add(cCard);
        }
    }

    private void BuildAddElementsExtras(Style? cardStyle, Style? btnBlue, Style? inputStyle, bool isBasic)
    {
        if (_guideService == null) return;

        // 1. Crosshairs Card (1 simple card in Basic mode, all 3 in Advanced)
        var healthVdfPath = Path.Combine(_activeProjectRoot, "resource", "ui", "hudplayerhealth.res");
        var healthVdfDoc = File.Exists(healthVdfPath) ? VdfParser.ParseFile(healthVdfPath) : null;
        var crosshairs = _guideService.ExtractCrosshairTokens(_activeProjectRoot);
        if (isBasic) crosshairs = crosshairs.Take(1).ToList();

        foreach (var xh in crosshairs)
        {
            var xCard = new Border { Style = cardStyle, Margin = new Thickness(0, 0, 0, 10) };
            var xs = new StackPanel();

            var headerRow = new DockPanel();
            var xPicker = new CrosshairPickerControl();
            DockPanel.SetDock(xPicker, Dock.Right);

            var currentImg = healthVdfDoc?.PrimarySection?.FindSection(xh.Name)?.GetValue("image") ?? "replay/thumbnails/xhairs/xhair1";
            var tintColor = Colors.White;
            if (_schemeIndex != null && _schemeIndex.Colors.TryGetValue(xh.DrawColorToken, out var xCol))
                tintColor = Color.FromArgb(xCol.A, xCol.R, xCol.G, xCol.B);
            xPicker.LoadCrosshairs(_activeProjectRoot, currentImg, tintColor);

            string xNameForImg = xh.Name;
            xPicker.CrosshairSelected += (_, newImgPath) =>
            {
                UpdateCrosshairImageInHealth(xNameForImg, newImgPath);
            };

            headerRow.Children.Add(xPicker);
            headerRow.Children.Add(new TextBlock
            {
                Text = isBasic ? "Mira (Crosshair)" : xh.Name,
                FontWeight = FontWeights.Bold,
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center
            });
            xs.Children.Add(headerRow);

            var visCheck = new CheckBox
            {
                Content = isBasic ? "Activar mira del HUD" : "Visible / Habilitado",
                IsChecked = xh.Visible,
                Foreground = TryFindResource("TextPrimaryBrush") as Brush ?? Brushes.White,
                Margin = new Thickness(0, 6, 0, 6)
            };

            if (isBasic)
            {
                int curSize = Math.Clamp(xh.Size, 12, 72);
                var sizeLabel = new TextBlock
                {
                    Text = $"Tamaño de mira: {curSize}px",
                    FontSize = 11,
                    Foreground = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray
                };
                var sizeSlider = new Slider { Minimum = 12, Maximum = 72, Value = curSize, IsSnapToTickEnabled = true, TickFrequency = 2, Margin = new Thickness(0, 2, 0, 6) };
                sizeSlider.ValueChanged += (_, _) => sizeLabel.Text = $"Tamaño de mira: {(int)sizeSlider.Value}px";

                string xName = xh.Name;
                visCheck.Click += (_, _) => UpdateCrosshairInHealth(xName, visCheck.IsChecked == true, ((int)sizeSlider.Value).ToString(CultureInfo.InvariantCulture), "255");
                sizeSlider.PreviewMouseLeftButtonUp += (_, _) => UpdateCrosshairInHealth(xName, visCheck.IsChecked == true, ((int)sizeSlider.Value).ToString(CultureInfo.InvariantCulture), "255");

                xs.Children.Add(visCheck);
                xs.Children.Add(sizeLabel);
                xs.Children.Add(sizeSlider);
            }
            else
            {
                var sizeBox = new TextBox { Style = inputStyle, Text = xh.Size.ToString(CultureInfo.InvariantCulture), Width = 65 };
                var alphaBox = new TextBox { Style = inputStyle, Text = xh.Opacity.ToString(CultureInfo.InvariantCulture), Width = 65 };

                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
                row.Children.Add(new TextBlock { Text = "Tam:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0), FontSize = 11 });
                row.Children.Add(sizeBox);
                row.Children.Add(new TextBlock { Text = "Opac:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0), FontSize = 11 });
                row.Children.Add(alphaBox);

                var applyBtn = new Button { Style = btnBlue, Content = "Aplicar", Padding = new Thickness(10, 4, 10, 4) };
                string xName = xh.Name;
                applyBtn.Click += (_, _) =>
                {
                    UpdateCrosshairInHealth(xName, visCheck.IsChecked == true, sizeBox.Text.Trim(), alphaBox.Text.Trim());
                };

                xs.Children.Add(visCheck);
                xs.Children.Add(row);
                xs.Children.Add(applyBtn);
            }

            xCard.Child = xs;
            AddElementsExtrasHost.Children.Add(xCard);
        }

        // 2. Transparency (TVM) Card
        var tvmCard = new Border { Style = cardStyle, Margin = new Thickness(0, 0, 0, 10) };
        var tvmStack = new StackPanel();
        tvmStack.Children.Add(new TextBlock { Text = "Viewmodels Transparentes", FontWeight = FontWeights.Bold, FontSize = 12.5 });
        var tvmCheck = new CheckBox
        {
            Content = isBasic ? "Hacer armas semitransparentes" : "Activar overlay Transparent en hudlayout.res",
            IsChecked = _guideService.GetTransparentViewmodelsEnabled(_activeProjectRoot),
            Foreground = TryFindResource("TextPrimaryBrush") as Brush ?? Brushes.White,
            Margin = new Thickness(0, 6, 0, 0)
        };
        tvmCheck.Click += (_, _) =>
        {
            _guideService.SetTransparentViewmodelsEnabled(_activeProjectRoot, tvmCheck.IsChecked == true);
            RefreshAfterTokenEdit("scripts/hudlayout.res");
        };
        tvmStack.Children.Add(tvmCheck);
        tvmCard.Child = tvmStack;
        AddElementsExtrasHost.Children.Add(tvmCard);
    }

    private void UpdateCrosshairImageInHealth(string name, string imagePath)
    {
        var path = Path.Combine(_activeProjectRoot, "resource", "ui", "hudplayerhealth.res");
        if (!File.Exists(path)) return;
        var doc = VdfParser.ParseFile(path);
        var sec = doc.PrimarySection?.FindSection(name);
        if (sec == null) return;
        sec.SetOrAddProperty("image", imagePath);
        File.WriteAllText(path, doc.ToText());
        RefreshAfterTokenEdit("resource/ui/hudplayerhealth.res");
    }

    private void UpdateCrosshairInHealth(string name, bool visible, string size, string alpha)
    {
        var path = Path.Combine(_activeProjectRoot, "resource", "ui", "hudplayerhealth.res");
        if (!File.Exists(path)) return;
        var doc = VdfParser.ParseFile(path);
        var sec = doc.PrimarySection?.FindSection(name);
        if (sec == null) return;
        sec.SetOrAddProperty("visible", visible ? "1" : "0");
        sec.SetOrAddProperty("enabled", visible ? "1" : "0");
        sec.SetOrAddProperty("wide", size);
        sec.SetOrAddProperty("tall", size);
        sec.SetOrAddProperty("Alpha", alpha);
        File.WriteAllText(path, doc.ToText());
        RefreshAfterTokenEdit("resource/ui/hudplayerhealth.res");
    }

    private void UpdateToonColorToken(string tokenName, string rgba)
    {
        HudThemePresets.ApplyColorTokens(_activeProjectRoot, new Dictionary<string, string> { [tokenName] = rgba });
        RefreshAfterTokenEdit("resource/clientscheme_colors.res");
    }

    private void SyncActiveHudToTf2CustomIfCopied()
    {
        if (string.IsNullOrEmpty(_activeProjectRoot)) return;
        Tf2CustomDeployer.SyncIfPhysicalCopyExists(
            Tf2CustomPathBox.Text.Trim(),
            CustomHudNameBox.Text.Trim(),
            _activeProjectRoot);
    }

    private void RefreshAfterTokenEdit(string relPath)
    {
        SyncActiveHudToTf2CustomIfCopied();
        RefreshSchemeAndFiles();
        if (string.Equals(_activeRelativePath, relPath, StringComparison.OrdinalIgnoreCase) && _activeFilePath != null)
            OpenFile(_activeFilePath);
        else if (_activeVdfDoc != null || _isCompositeHudView)
            RefreshWireframeAndDiagnostics();

        if (_netCon.IsConnected)
            _netCon.RequestReloadSchemeDebounced();

        ShowToast($"Guardado en {Path.GetFileName(relPath)}", ToastKind.Success);
    }

    private void AddTypographyCard(Style? cardStyle, Style? btnSec)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot)) return;
        var card = new Border { Style = cardStyle, Margin = new Thickness(0, 0, 0, 10) };
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = "Tipografía del HUD", FontWeight = FontWeights.Bold, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 6) });

        var options = HudFontService.ListAvailableFonts(_activeProjectRoot);
        var curFont = HudFontService.GetCurrentPrimaryFont(_activeProjectRoot) ?? "Komika Axis";
        var combo = new ComboBox { Margin = new Thickness(0, 0, 0, 6), DisplayMemberPath = "DisplayName" };
        foreach (var opt in options)
            combo.Items.Add(opt);

        var match = options.FirstOrDefault(o => o.FontFamilyName.Equals(curFont, StringComparison.OrdinalIgnoreCase));
        if (match != null) combo.SelectedItem = match;

        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is not HudFontOption chosen) return;
            int slots = HudFontService.SetPrimaryHudFont(_activeProjectRoot, chosen.FontFamilyName);
            if (slots > 0)
            {
                Wireframe.LoadProjectAssets(_activeProjectRoot);
                RefreshAfterTokenEdit("resource/clientscheme_fonts.res");
                ShowToast($"Fuente cambiada a {chosen.FontFamilyName}", ToastKind.Success);
            }
        };

        var importBtn = new Button { Style = btnSec, Content = "Importar fuente .TTF...", Padding = new Thickness(8, 4, 8, 4) };
        importBtn.Click += (_, _) =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Seleccionar fuente TrueType (.ttf) para el HUD",
                Filter = "Fuentes TrueType (*.ttf)|*.ttf"
            };
            if (dlg.ShowDialog() != true) return;
            ImportCustomTtfFile(dlg.FileName);
        };

        stack.Children.Add(combo);
        stack.Children.Add(importBtn);
        card.Child = stack;
        TokensHost.Children.Add(card);
    }

    private void AddPalettesAndThemeCard(Style? cardStyle, Style? btnSec)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot)) return;
        var card = new Border { Style = cardStyle, Margin = new Thickness(0, 0, 0, 10) };
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = "Paletas 1-Clic y Tema .JSON", FontWeight = FontWeights.Bold, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 6) });

        var wrap = new WrapPanel();
        foreach (var pal in HudThemePresets.GetAllPalettes())
        {
            var swatch = new Border
            {
                Width = 10,
                Height = 10,
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(0, 0, 5, 0),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(pal.AccentHex))
            };
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(swatch);
            content.Children.Add(new TextBlock { Text = pal.Name, FontSize = 10.5 });

            var pBtn = new Button { Style = btnSec, Content = content, Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(0, 0, 4, 4) };
            var kind = pal.Kind;
            pBtn.Click += (_, _) =>
            {
                var msg = HudThemePresets.ApplyColorPalette(_activeProjectRoot, kind);
                RefreshAfterTokenEdit("resource/clientscheme_colors.res");
                BuildQuickTokensPanel();
                ShowToast(msg, ToastKind.Success);
            };
            wrap.Children.Add(pBtn);
        }
        stack.Children.Add(wrap);

        var ioGrid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        ioGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ioGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var exportBtn = new Button { Style = btnSec, Content = "Exportar .json", Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 0, 3, 0), FontSize = 10.5 };
        exportBtn.Click += (_, _) =>
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Exportar paleta y fuente del HUD (.json)",
                FileName = $"{ProjectNameLabel.Text}-theme.json",
                Filter = "Tema TF2 HUD (*.json)|*.json"
            };
            if (dlg.ShowDialog() != true) return;
            ExportThemeJsonToPath(dlg.FileName);
        };

        var importBtn = new Button { Style = btnSec, Content = "Importar .json", Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(3, 0, 0, 0), FontSize = 10.5 };
        importBtn.Click += (_, _) =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Importar tema (.json)",
                Filter = "Tema TF2 HUD (*.json)|*.json"
            };
            if (dlg.ShowDialog() != true) return;
            ImportThemeJsonFromPath(dlg.FileName);
        };

        Grid.SetColumn(exportBtn, 0);
        Grid.SetColumn(importBtn, 1);
        ioGrid.Children.Add(exportBtn);
        ioGrid.Children.Add(importBtn);
        stack.Children.Add(ioGrid);

        card.Child = stack;
        TokensHost.Children.Add(card);
    }

    private void AddScoreboardAndMenuPresetsCard(Style? cardStyle, Style? btnSec)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot)) return;
        var card = new Border { Style = cardStyle, Margin = new Thickness(0, 0, 0, 10) };
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = "Scoreboard y Menú (1-Clic)", FontWeight = FontWeights.Bold, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 6) });

        int sbAlpha = HudZonePresetsService.ReadScoreboardOpacity(_activeProjectRoot);
        var sbAlphaLbl = new TextBlock { Text = $"Opacidad Scoreboard: {sbAlpha}", FontSize = 10.5, Foreground = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray };
        var sbSlider = new Slider { Minimum = 0, Maximum = 255, Value = sbAlpha, IsSnapToTickEnabled = true, TickFrequency = 10, Margin = new Thickness(0, 2, 0, 8) };
        sbSlider.ValueChanged += (_, _) => sbAlphaLbl.Text = $"Opacidad Scoreboard: {(int)sbSlider.Value}";
        sbSlider.PreviewMouseLeftButtonUp += (_, _) =>
        {
            if (HudZonePresetsService.SetScoreboardOpacity(_activeProjectRoot, (int)sbSlider.Value))
                RefreshZoneAfterPresetEdit("resource/ui/scoreboard.res");
        };

        var sbWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        void AddSbBtn(string label, ScoreboardPresetKind kind)
        {
            var b = new Button { Style = btnSec, Content = label, Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(0, 0, 4, 4), FontSize = 10.5 };
            b.Click += (_, _) =>
            {
                var (ok, msg) = HudZonePresetsService.ApplyScoreboardPreset(_activeProjectRoot, kind);
                if (ok)
                {
                    sbSlider.Value = HudZonePresetsService.ReadScoreboardOpacity(_activeProjectRoot);
                    RefreshZoneAfterPresetEdit("resource/ui/scoreboard.res");
                }
                ShowToast(msg, ok ? ToastKind.Success : ToastKind.Warning);
            };
            sbWrap.Children.Add(b);
        }
        AddSbBtn("6v6 Comp", ScoreboardPresetKind.Comp6v6);
        AddSbBtn("12v12 Casual", ScoreboardPresetKind.Casual12v12);
        AddSbBtn("Minimal", ScoreboardPresetKind.MinimalTransparent);
        stack.Children.Add(sbWrap);
        stack.Children.Add(sbAlphaLbl);
        stack.Children.Add(sbSlider);

        int ovAlpha = HudZonePresetsService.ReadMainMenuOverlayOpacity(_activeProjectRoot);
        var ovAlphaLbl = new TextBlock { Text = $"Oscurecer Fondo Menú: {ovAlpha}", FontSize = 10.5, Foreground = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray };
        var ovSlider = new Slider { Minimum = 0, Maximum = 220, Value = ovAlpha, IsSnapToTickEnabled = true, TickFrequency = 10, Margin = new Thickness(0, 2, 0, 0) };
        ovSlider.ValueChanged += (_, _) => ovAlphaLbl.Text = $"Oscurecer Fondo Menú: {(int)ovSlider.Value}";
        ovSlider.PreviewMouseLeftButtonUp += (_, _) =>
        {
            if (HudZonePresetsService.SetMainMenuOverlayOpacity(_activeProjectRoot, (int)ovSlider.Value))
                RefreshZoneAfterPresetEdit("resource/ui/mainmenuoverride.res");
        };

        var menuWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        void AddMenuBtn(string label, MainMenuPresetKind kind)
        {
            var b = new Button { Style = btnSec, Content = label, Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(0, 0, 4, 4), FontSize = 10.5 };
            b.Click += (_, _) =>
            {
                var (ok, msg) = HudZonePresetsService.ApplyMainMenuPreset(_activeProjectRoot, kind);
                if (ok)
                {
                    ovSlider.Value = HudZonePresetsService.ReadMainMenuOverlayOpacity(_activeProjectRoot);
                    RefreshZoneAfterPresetEdit("resource/ui/mainmenuoverride.res");
                }
                ShowToast(msg, ok ? ToastKind.Success : ToastKind.Warning);
            };
            menuWrap.Children.Add(b);
        }
        AddMenuBtn("Menú Moderno", MainMenuPresetKind.ModernMinimal);
        AddMenuBtn("Menú Clásico", MainMenuPresetKind.ClassicFull);
        AddMenuBtn("Fondo Activo", MainMenuPresetKind.CustomBackgroundActive);
        stack.Children.Add(menuWrap);
        stack.Children.Add(ovAlphaLbl);
        stack.Children.Add(ovSlider);

        card.Child = stack;
        TokensHost.Children.Add(card);
    }

    private void AddCustomVtfConverterCard(Style? cardStyle, Style? btnBlue, Style? btnSec)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot)) return;
        var card = new Border { Style = cardStyle, Margin = new Thickness(0, 0, 0, 10) };
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = "Conversor PNG/JPG → VTF", FontWeight = FontWeights.Bold, FontSize = 12.5 });
        stack.Children.Add(new TextBlock
        {
            Text = "Convierte una imagen a textura .vtf + .vmt de TF2 y aplícala como fondo del Menú Principal o ícono.",
            FontSize = 10.5,
            TextWrapping = TextWrapping.Wrap,
            Foreground = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray,
            Margin = new Thickness(0, 3, 0, 8)
        });

        var menuBgBtn = new Button { Style = btnBlue, Content = "Aplicar PNG/JPG a Fondo Menú", Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 0, 5), FontSize = 11 };
        menuBgBtn.Click += (_, _) => ConvertImageToVtf(applyToMainMenu: true);

        var iconVtfBtn = new Button { Style = btnSec, Content = "Solo convertir a .VTF en HUD", Padding = new Thickness(8, 5, 8, 5), FontSize = 11 };
        iconVtfBtn.Click += (_, _) => ConvertImageToVtf(applyToMainMenu: false);

        stack.Children.Add(menuBgBtn);
        stack.Children.Add(iconVtfBtn);
        card.Child = stack;
        TokensHost.Children.Add(card);
    }

    private void ConvertImageToVtf(bool applyToMainMenu)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot)) return;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Elige una imagen PNG o JPG para convertir a VTF",
            Filter = "Imágenes (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp"
        };
        if (dlg.ShowDialog() != true) return;
        ConvertImageFileToVtf(dlg.FileName, applyToMainMenu);
    }

    private void ImportCustomTtfFile(string ttfPath)
    {
        var family = FontPreviewLoader.ExtractTtfFamilyName(ttfPath)
                     ?? Path.GetFileNameWithoutExtension(ttfPath);
        var (_, slots) = HudFontService.ImportAndApplyCustomTtf(_activeProjectRoot, ttfPath, family);
        Wireframe.LoadProjectAssets(_activeProjectRoot);
        RefreshAfterTokenEdit("resource/clientscheme_fonts.res");
        BuildQuickTokensPanel();
        ShowToast($"Fuente '{family}' importada ({slots} estilos)", ToastKind.Success);
    }

    private void ExportThemeJsonToPath(string jsonPath)
    {
        var msg = HudThemePresets.ExportThemeJson(_activeProjectRoot, jsonPath, ProjectNameLabel.Text);
        ShowToast(msg, ToastKind.Success);
    }

    private void ImportThemeJsonFromPath(string jsonPath)
    {
        try
        {
            var msg = HudThemePresets.ImportThemeJson(_activeProjectRoot, jsonPath);
            Wireframe.LoadProjectAssets(_activeProjectRoot);
            RefreshAfterTokenEdit("resource/clientscheme_colors.res");
            BuildQuickTokensPanel();
            ShowToast(msg, ToastKind.Success);
        }
        catch (Exception ex)
        {
            ShowToast($"Error importando tema: {ex.Message}", ToastKind.Warning);
        }
    }

    private void ConvertImageFileToVtf(string imagePath, bool applyToMainMenu)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot)) return;
        try
        {
            var decoder = BitmapDecoder.Create(new Uri(imagePath, UriKind.Absolute),
                BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames.FirstOrDefault();
            if (frame == null)
            {
                ShowToast("No se pudo leer la imagen seleccionada", ToastKind.Warning);
                return;
            }

            int targetW = VtfEncoder.NearestPowerOfTwoClamped(frame.PixelWidth, 1024);
            int targetH = VtfEncoder.NearestPowerOfTwoClamped(frame.PixelHeight, 1024);
            BitmapSource scaled = (targetW != frame.PixelWidth || targetH != frame.PixelHeight)
                ? new TransformedBitmap(frame, new ScaleTransform((double)targetW / frame.PixelWidth, (double)targetH / frame.PixelHeight))
                : frame;

            var bgra = new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[targetW * targetH * 4];
            bgra.CopyPixels(pixels, targetW * 4, 0);

            var subDir = applyToMainMenu ? "console" : "vgui/replay/thumbnails";
            var nameStem = Path.GetFileNameWithoutExtension(imagePath);
            var (vtfPath, _, hudRef) = VtfEncoder.WriteTextureAndMaterial(
                _activeProjectRoot, subDir, nameStem, targetW, targetH, pixels, translucent: !applyToMainMenu);

            if (applyToMainMenu)
            {
                VtfEncoder.ApplyMainMenuBackground(_activeProjectRoot, hudRef);
                Wireframe.LoadProjectAssets(_activeProjectRoot);
                RefreshZoneAfterPresetEdit("resource/ui/mainmenuoverride.res");
                BuildQuickTokensPanel();
                ShowToast($"Fondo VTF ({targetW}x{targetH}) aplicado al Menú Principal", ToastKind.Success);
            }
            else
            {
                Wireframe.LoadProjectAssets(_activeProjectRoot);
                RefreshSchemeAndFiles();
                ShowToast($"Convertido a {Path.GetFileName(vtfPath)} ({targetW}x{targetH})", ToastKind.Success);
            }
        }
        catch (Exception ex)
        {
            ShowToast($"Error convirtiendo imagen a VTF: {ex.Message}", ToastKind.Warning);
        }
    }

    private void RefreshZoneAfterPresetEdit(string targetRelativePath)
    {
        RefreshSchemeAndFiles();
        if (_editorMode == HudEditorMode.BasicVisual &&
            (_isCompositeHudView || !string.Equals(_activeRelativePath, targetRelativePath, StringComparison.OrdinalIgnoreCase)))
        {
            var full = Path.Combine(_activeProjectRoot, targetRelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(full))
            {
                _isCompositeHudView = false;
                OpenFile(full);
            }
        }
        else if (string.Equals(_activeRelativePath, targetRelativePath, StringComparison.OrdinalIgnoreCase) && _activeFilePath != null)
        {
            OpenFile(_activeFilePath);
        }
        else if (_activeVdfDoc != null || _isCompositeHudView)
        {
            RefreshWireframeAndDiagnostics();
        }

        if (_netCon.IsConnected)
            _netCon.RequestReloadSchemeDebounced();
    }

    private void SaveAndReload_Click(object sender, RoutedEventArgs e)
    {
        if (_activeFilePath == null) return;
        PersistActiveFile(null, notifyTf2: true);
        RefreshSchemeAndFiles();
        BuildQuickTokensPanel();
    }

    private void PersistActiveFile(string? customToast, bool notifyTf2)
    {
        if (string.IsNullOrEmpty(_activeFilePath)) return;
        File.WriteAllText(_activeFilePath, CodeEditor.Text);
        if (string.Equals(_activeRelativePath, "resource/ui/huditemeffectmeter.res", StringComparison.OrdinalIgnoreCase))
            HudEffectMetersService.SyncAllMetersFromBase(_activeProjectRoot);
        SyncActiveHudToTf2CustomIfCopied();
        SetDirty(false);
        SyncActiveHudToTf2CustomIfCopied();
        UpdateModifiedBadge();
        UpdateActiveTreeNodeModifiedFlag();

        var fileName = Path.GetFileName(_activeFilePath);
        if (notifyTf2 && _netCon.IsConnected)
        {
            _netCon.RequestReloadSchemeDebounced(60);
            ShowToast(customToast ?? $"Guardado {fileName} · hud_reloadscheme enviado a TF2", ToastKind.Success);
        }
        else
        {
            ShowToast(customToast ?? $"Guardado en {fileName}", ToastKind.Success);
            if (notifyTf2)
                AppendNetConLog($"Guardado {_activeRelativePath}. Conecta NetCon para auto-reload en TF2.");
        }
    }

    private void UpdateActiveTreeNodeModifiedFlag()
    {
        if (_rootTreeNode == null || string.IsNullOrEmpty(_activeRelativePath) || _guideService == null) return;
        bool mod = _guideService.IsFileModifiedVsBase(_activeProjectRoot, _activeRelativePath);
        MarkTreeModifiedRecursive(_rootTreeNode, _activeRelativePath, mod);
    }

    private static bool MarkTreeModifiedRecursive(FileTreeNode node, string relPath, bool isMod)
    {
        if (!node.IsDirectory)
        {
            if (string.Equals(node.RelativePath, relPath, StringComparison.OrdinalIgnoreCase))
            {
                node.IsModified = isMod;
                return isMod;
            }
            return node.IsModified;
        }

        bool anyChildMod = false;
        foreach (var c in node.Children)
        {
            if (MarkTreeModifiedRecursive(c, relPath, isMod))
                anyChildMod = true;
        }
        node.IsModified = anyChildMod;
        return anyChildMod;
    }

    private enum ToastKind { Success, Info, Warning }

    private void ShowToast(string message, ToastKind kind = ToastKind.Success)
    {
        TopToastText.Text = message;
        switch (kind)
        {
            case ToastKind.Info:
                TopToastBanner.Background = TryFindResource("DuoBlueBrush") as Brush ?? Brushes.DeepSkyBlue;
                TopToastBanner.BorderBrush = TryFindResource("DuoBlueLipBrush") as Brush ?? Brushes.DodgerBlue;
                TopToastIcon.Data = TryFindResource("IconGuide") as Geometry;
                break;
            case ToastKind.Warning:
                TopToastBanner.Background = TryFindResource("DuoOrangeBrush") as Brush ?? Brushes.Orange;
                TopToastBanner.BorderBrush = TryFindResource("DuoOrangeLipBrush") as Brush ?? Brushes.DarkOrange;
                TopToastIcon.Data = TryFindResource("IconWarning") as Geometry;
                break;
            default:
                TopToastBanner.Background = TryFindResource("DuoGreenBrush") as Brush ?? Brushes.LimeGreen;
                TopToastBanner.BorderBrush = TryFindResource("DuoGreenLipBrush") as Brush ?? Brushes.Green;
                TopToastIcon.Data = TryFindResource("IconCheck") as Geometry;
                break;
        }

        TopToastBanner.Visibility = Visibility.Visible;
        TopToastBanner.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void HideToast()
    {
        _toastTimer.Stop();
        var fade = new DoubleAnimation(TopToastBanner.Opacity, 0, TimeSpan.FromMilliseconds(220));
        fade.Completed += (_, _) =>
        {
            if (!_toastTimer.IsEnabled)
                TopToastBanner.Visibility = Visibility.Collapsed;
        };
        TopToastBanner.BeginAnimation(OpacityProperty, fade);
    }

    private void RestoreCurrentFile_Click(object sender, RoutedEventArgs e)
    {
        if (_activeRelativePath == null || _guideService == null) return;
        if (_guideService.RestoreFileFromBase(_activeProjectRoot, _activeRelativePath))
        {
            SetDirty(false);
            if (_isCompositeHudView)
            {
                if (_activeFilePath != null && File.Exists(_activeFilePath))
                {
                    var raw = File.ReadAllText(_activeFilePath);
                    _undoStack.PushSnapshot(_activeFilePath, raw);
                    CodeEditor.Text = raw;
                    _activeVdfDoc = VdfParser.Parse(raw, _activeFilePath);
                }
                RefreshSchemeAndFiles();
                BuildQuickTokensPanel();
                ShowCompositeHud();
            }
            else
            {
                OpenFile(_activeFilePath!);
                RefreshSchemeAndFiles();
                BuildQuickTokensPanel();
            }
            ShowToast($"Restaurado {Path.GetFileName(_activeFilePath)} a plantilla base", ToastKind.Info);
        }
    }

    private void UpdateModifiedBadge()
    {
        bool mod = !_isCompositeHudView && _activeRelativePath != null && (_guideService?.IsFileModifiedVsBase(_activeProjectRoot, _activeRelativePath) ?? false);
        ModifiedVsBasePill.Visibility = mod ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetDirty(bool dirty)
    {
        _isDirty = dirty;
        DirtyBadge.Visibility = dirty ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowInspectorEmpty()
    {
        InspectorEmptyCard.Visibility = Visibility.Visible;
        InspectorForm.Visibility = Visibility.Collapsed;
        CanvasFloatingBar.Visibility = Visibility.Collapsed;
    }

    private void SelectSidebar(string tag)
    {
        NavExplorer.IsChecked = tag == "Explorer";
        NavGuide.IsChecked = tag == "Guide";
        NavTokens.IsChecked = tag == "Tokens";
        NavAddElements.IsChecked = tag == "AddElements";
        NavScheme.IsChecked = tag == "Scheme";
        NavDeploy.IsChecked = tag == "Deploy";
        NavUserGuides.IsChecked = tag == "UserGuides";

        UserGuidesPanel.Visibility = tag == "UserGuides" ? Visibility.Visible : Visibility.Collapsed;

        SidebarExplorer.Visibility = tag == "Explorer" ? Visibility.Visible : Visibility.Collapsed;
        SidebarGuide.Visibility = tag == "Guide" ? Visibility.Visible : Visibility.Collapsed;
        SidebarTokens.Visibility = tag == "Tokens" ? Visibility.Visible : Visibility.Collapsed;
        SidebarAddElements.Visibility = tag == "AddElements" ? Visibility.Visible : Visibility.Collapsed;
        SidebarScheme.Visibility = tag == "Scheme" ? Visibility.Visible : Visibility.Collapsed;
        SidebarDeploy.Visibility = tag == "Deploy" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void DeploySubTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string tab) return;
        SelectDeploySubTab(tab);
    }

    private void SelectDeploySubTab(string tab)
    {
        _activeDeploySubTab = tab;
        DeployTabGameBtn.IsChecked = tab == "Game";
        DeployTabAudioBtn.IsChecked = tab == "Audio";
        DeployTabPathsBtn.IsChecked = tab == "Paths";

        DeployGamePanel.Visibility = tab == "Game" ? Visibility.Visible : Visibility.Collapsed;
        DeployAudioPanel.Visibility = tab == "Audio" ? Visibility.Visible : Visibility.Collapsed;
        DeployPathsPanel.Visibility = tab == "Paths" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SidebarNav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string tag) return;
        SelectSidebar(tag);
    }

    private void GoHome_Click(object sender, RoutedEventArgs e)
    {
        if (_isHandingOff) return;

        var launcher = ResolveLauncherExePath();
        if (launcher == null)
        {
            ShowStartHub();
            return;
        }

        if (_isDirty && !string.IsNullOrEmpty(_activeFilePath))
            PersistActiveFile($"Auto-guardado: {Path.GetFileName(_activeFilePath)}", notifyTf2: false);

        _isHandingOff = true;
        var app = Application.Current as App;
        app?.ReleaseSingleInstanceLock();

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = launcher,
                Arguments = "--handoff",
                UseShellExecute = true
            });
            Application.Current.Shutdown(0);
        }
        catch (Exception ex)
        {
            _isHandingOff = false;
            app?.TryReacquireSingleInstanceLock();
            ShowToast($"No se pudo abrir el Launcher: {ex.Message}", ToastKind.Warning);
        }
    }

    private void CloseProject_Click(object sender, RoutedEventArgs e)
    {
        ResetWorkspaceToEmpty();
        SelectSidebar("Explorer");
        ShowToast("Proyecto cerrado — editor listo y vacío", ToastKind.Info);
    }

    private string? ResolveLauncherExePath()
    {
        string[] candidates =
        [
            Path.Combine(AppContext.BaseDirectory, "Tf2HudIde.Launcher.exe"),
            Path.Combine(_ideRoot, "src", "Tf2HudIde.Launcher", "bin", "Release", "net11.0-windows", "Tf2HudIde.Launcher.exe"),
            Path.Combine(_ideRoot, "src", "Tf2HudIde.Launcher", "bin", "Debug", "net11.0-windows", "Tf2HudIde.Launcher.exe")
        ];
        return candidates.FirstOrDefault(File.Exists);
    }

    private void EditorModeToggle_Click(object sender, RoutedEventArgs e)
    {
        var next = EditorModeToggle.IsChecked == true ? HudEditorMode.BasicVisual : HudEditorMode.AdvancedCode;
        ApplyEditorMode(next);
    }

    private void AllHudZone_Click(object sender, RoutedEventArgs e)
    {
        ShowCompositeHud();
    }

    private void BasicZone_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot)) return;
        if (sender is not RadioButton btn || btn.Tag is not string rel) return;
        _isCompositeHudView = false;
        UpdateActiveZonePill(rel);
        var full = Path.Combine(_activeProjectRoot, rel.Replace('/', Path.DirectorySeparatorChar));
        OpenFile(full);

        if (rel.Equals("scripts/hudlayout.res", StringComparison.OrdinalIgnoreCase) && _activeVdfDoc != null)
        {
            var solved = VguiLayoutSolver.FilterForBasicZone(
                VguiLayoutSolver.SolveDocument(_activeProjectRoot, _activeVdfDoc, _aspectRatio, _minmode),
                rel,
                _aspectRatio);
            var kf = solved.FirstOrDefault(b => b.SectionKey.Equals("HudDeathNotice", StringComparison.OrdinalIgnoreCase));
            if (kf != null)
            {
                Wireframe.SelectedKey = kf.SectionKey;
                Wireframe_BoxSelected(this, kf);
            }
        }
    }

    private void SimState_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string raw) return;
        if (Enum.TryParse<HudMockState>(raw, out var st))
        {
            Wireframe.MockState = st;
            UpdateSceneSummaryText();
        }
    }

    private void Backdrop_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string raw) return;
        if (Enum.TryParse<CanvasBackdropMode>(raw, out var mode))
        {
            Wireframe.BackdropMode = mode;
            UpdateSceneSummaryText();
        }
    }

    private void CenterCrosshairToggle_Click(object sender, RoutedEventArgs e)
    {
        SyncCenterCrosshairPreview();
        Wireframe.ShowCenterCrosshair = CenterCrosshairToggle.IsChecked == true;
        UpdateSceneSummaryText();
    }

    private void ScenePopoverBtn_Click(object sender, RoutedEventArgs e)
    {
    }

    private void CloseCanvasPopups_Click(object sender, RoutedEventArgs e) => CloseCanvasPopups();

    private void CloseCanvasPopups()
    {
        ScenePopoverBtn.IsChecked = false;
        LayersPopoverBtn.IsChecked = false;
    }

    private void ShowHiddenToggle_Click(object sender, RoutedEventArgs e)
    {
        bool show = ShowHiddenToggle.IsChecked == true;
        MenuShowHidden.IsChecked = show;
        Wireframe.ShowHidden = show;
        RefreshWireframeAndDiagnostics();
    }

    private void LayersPopoverBtn_Click(object sender, RoutedEventArgs e)
    {
        if (LayersPopoverBtn.IsChecked == true)
        {
            ScenePopoverBtn.IsChecked = false;
            RebuildLayersList();
        }
    }

    private void RebuildLayersList()
    {
        LayersListHost.Children.Clear();
        if (string.IsNullOrEmpty(_activeProjectRoot)) return;

        IReadOnlyList<SolvedControlBox> pool;
        if (_isCompositeHudView)
        {
            var raw = VguiLayoutSolver.SolveCompositeHud(_activeProjectRoot, _aspectRatio, _minmode, includeHidden: true);
            pool = _editorMode == HudEditorMode.BasicVisual
                ? HudUnifiedBlocksService.FilterUnifiedBasicBlocks(raw, _aspectRatio)
                : raw;
        }
        else if (_activeVdfDoc != null)
        {
            var raw = VguiLayoutSolver.SolveDocument(_activeProjectRoot, _activeVdfDoc, _aspectRatio, _minmode);
            pool = _editorMode == HudEditorMode.BasicVisual
                ? HudUnifiedBlocksService.FilterUnifiedBasicBlocks(
                    VguiLayoutSolver.FilterForBasicZone(raw, _activeRelativePath, _aspectRatio, includeHidden: true),
                    _aspectRatio)
                : raw;
        }
        else
        {
            return;
        }

        var btnSec = TryFindResource("DuoSecondaryButton") as Style;
        var muted = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray;
        foreach (var item in pool.OrderByDescending(b => b.Visible).ThenBy(b => b.SectionKey))
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var captured = item;

            var visBtn = new Button
            {
                Style = btnSec,
                Content = captured.Visible ? "Ocultar" : "Mostrar",
                FontSize = 10,
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(6, 0, 0, 0)
            };
            DockPanel.SetDock(visBtn, Dock.Right);
            visBtn.Click += (_, _) =>
            {
                var path = captured.SourceFilePath ?? _activeFilePath;
                if (!string.IsNullOrEmpty(path))
                {
                    bool nextVis = !captured.Visible;
                    HudUnifiedBlocksService.ApplyUnifiedVisibility(path, captured.SectionKey, nextVis, _minmode);
                    FinishCustomElementMutation(path, captured.SectionKey,
                        nextVis ? $"Mostrando '{HudControlGrouping.GetFriendlyName(captured.SectionKey, captured.FieldName)}'" : $"Ocultado '{HudControlGrouping.GetFriendlyName(captured.SectionKey, captured.FieldName)}'",
                        selectCreated: nextVis);
                    RebuildLayersList();
                }
            };
            row.Children.Add(visBtn);

            var selectBtn = new Button
            {
                Style = btnSec,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(7, 3, 7, 3),
                FontSize = 11,
                Opacity = captured.Visible ? 1.0 : 0.65,
                Content = captured.Visible
                    ? HudControlGrouping.GetFriendlyName(captured.SectionKey, captured.FieldName)
                    : $"{HudControlGrouping.GetFriendlyName(captured.SectionKey, captured.FieldName)} (Oculto)"
            };
            selectBtn.Click += (_, _) =>
            {
                if (!captured.Visible && !Wireframe.ShowHidden)
                {
                    ShowHiddenToggle.IsChecked = true;
                    MenuShowHidden.IsChecked = true;
                    Wireframe.ShowHidden = true;
                    RefreshWireframeAndDiagnostics();
                }
                Wireframe.SelectedKey = captured.SectionKey;
                Wireframe_BoxSelected(this, captured);
            };
            row.Children.Add(selectBtn);
            LayersListHost.Children.Add(row);
        }

        if (pool.Count == 0)
            LayersListHost.Children.Add(new TextBlock { Text = "No hay elementos en esta vista.", FontSize = 11, Foreground = muted });
    }

    private void MainWindow_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (ScenePopoverBtn.IsChecked != true && LayersPopoverBtn.IsChecked != true) return;
        if (e.OriginalSource is not DependencyObject d) return;

        // Clicks inside a Popup (ScenePopup/LayersPopup/ComboBox/ColorPicker) live in another PresentationSource
        if (PresentationSource.FromDependencyObject(d) != PresentationSource.FromVisual(this)) return;
        if (IsVisualDescendant(d, ScenePopoverBtn) || IsVisualDescendant(d, LayersPopoverBtn)) return;

        CloseCanvasPopups();
    }

    private static bool IsVisualDescendant(DependencyObject? leaf, DependencyObject ancestor)
    {
        while (leaf != null)
        {
            if (ReferenceEquals(leaf, ancestor)) return true;
            leaf = VisualTreeHelper.GetParent(leaf) ?? LogicalTreeHelper.GetParent(leaf);
        }
        return false;
    }

    private void UpdateSceneSummaryText()
    {
        string stateTxt = Wireframe.MockState switch
        {
            HudMockState.LowHealth => "Vida Crítica",
            HudMockState.Overheal => "Overheal",
            HudMockState.UberReady => "Über 100%",
            _ => "Normal"
        };
        string teamTxt = Wireframe.TeamPreview == HudTeamPreview.Blue ? "BLU" : "RED";
        string bgTxt = Wireframe.BackdropMode switch
        {
            CanvasBackdropMode.BrightSky => "Claro",
            CanvasBackdropMode.DarkMap => "Oscuro",
            CanvasBackdropMode.MapUpward => "pl_upward",
            CanvasBackdropMode.MapBadlands => "cp_badlands",
            _ => "Cuadrícula"
        };
        SceneSummaryText.Text = $"Escena: {stateTxt} · {teamTxt} · {bgTxt}";
    }

    private void SyncCenterCrosshairPreview()
    {
        if (string.IsNullOrEmpty(_activeProjectRoot) || _guideService == null) return;
        var xh = _guideService.ExtractCrosshairTokens(_activeProjectRoot).FirstOrDefault();
        if (xh == null) return;

        var healthPath = Path.Combine(_activeProjectRoot, "resource", "ui", "hudplayerhealth.res");
        if (!File.Exists(healthPath)) return;
        var doc = VdfParser.ParseFile(healthPath);
        var sec = doc.PrimarySection?.FindSection(xh.Name);
        var img = sec?.GetValue("image");
        Wireframe.CenterCrosshairImagePath = string.IsNullOrWhiteSpace(img) ? "replay/thumbnails/xhairs/xhair1" : img;
        Wireframe.CenterCrosshairSize = Math.Clamp(xh.Size, 12, 72);
    }

    private void TeamPreview_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string raw) return;
        if (Enum.TryParse<HudTeamPreview>(raw, out var team))
        {
            Wireframe.TeamPreview = team;
            UpdateSceneSummaryText();
        }
    }

    private void PickTf2Dir_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Selecciona la carpeta 'tf' de Team Fortress 2 (donde está tf2_textures_dir.vpk)"
        };
        if (dialog.ShowDialog() != true) return;

        var chosen = dialog.FolderName;
        if (!VpkArchiveReader.IsValidTf2Dir(chosen))
        {
            ShowToast("Esa carpeta no contiene gameinfo.txt ni tf2_textures_dir.vpk", ToastKind.Warning);
            return;
        }

        VpkArchiveReader.SaveTf2Dir(chosen);
        Tf2DirBox.Text = chosen;
        Wireframe.Tf2Directory = chosen;
        ShowToast($"Ruta TF2 configurada: {chosen}", ToastKind.Success);
    }

    private AnimSimulatorWindow EnsureAnimSimulatorWindow()
    {
        if (_animWindow == null || !_animWindow.IsLoaded)
        {
            _animWindow = new AnimSimulatorWindow(
                () => _activeProjectRoot,
                () => _schemeIndex,
                (frame, label) => Wireframe.SetAnimationFrame(frame, label),
                evName =>
                {
                    RefreshAfterTokenEdit("scripts/toonhudanimations.txt");
                    ShowToast($"Animación {evName} guardada en toonhudanimations.txt", ToastKind.Success);
                })
            {
                Owner = this
            };
            _animWindow.Closed += (_, _) => _animWindow = null;
        }
        return _animWindow;
    }

    private void OpenAnimSimulator_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot))
        {
            ShowToast("Abre o crea primero un HUD para simular animaciones", ToastKind.Warning);
            return;
        }
        var win = EnsureAnimSimulatorWindow();
        win.ReloadDocument();
        win.Show();
        win.Activate();
    }

    private void RestoreSingleElement_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedBox == null || string.IsNullOrEmpty(_activeProjectRoot)) return;
        EnsureActiveDocForBox(_selectedBox);
        if (_activeRelativePath == null || _activeFilePath == null) return;

        int restored = HudControlGrouping.RestoreSingleControlFromBase(
            _baseTemplateRoot, _activeProjectRoot, _activeRelativePath, _selectedBox.SectionKey);
        if (restored == 0)
        {
            ShowToast("No se encontró ese elemento en la plantilla base", ToastKind.Warning);
            return;
        }

        var updated = File.ReadAllText(_activeFilePath);
        _undoStack.PushSnapshot(_activeFilePath, updated);
        CodeEditor.Text = updated;
        _activeVdfDoc = VdfParser.Parse(updated, _activeFilePath);
        UpdateUndoRedoButtons();
        SetDirty(false);
        SyncActiveHudToTf2CustomIfCopied();
        UpdateModifiedBadge();
        UpdateActiveTreeNodeModifiedFlag();
        RefreshWireframeAndDiagnostics();

        if (_netCon.IsConnected) _netCon.RequestReloadSchemeDebounced(60);
        var friendly = HudControlGrouping.GetFriendlyName(_selectedBox.SectionKey, _selectedBox.FieldName);
        ShowToast($"Restaurado solo '{friendly}' a la plantilla base", ToastKind.Success);
    }

    private void AiChatToggle_Click(object sender, RoutedEventArgs e)
    {
        SetAiChatVisible(AiChatToggleBtn.IsChecked == true);
    }

    private void SetAiChatVisible(bool visible)
    {
        _isAiChatOpen = visible;
        AiChatToggleBtn.IsChecked = visible;
        AiSplitter.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        AiChatPanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

        if (visible)
        {
            double avail = WorkspaceGrid.ActualWidth;
            double minCenter = 320;
            double chatWidth = 300;
            if (avail > 800)
            {
                double maxSideSum = Math.Max(450, avail - 60 - 12 - minCenter - chatWidth);
                double curSideSum = SidebarCol.ActualWidth + InspectorCol.ActualWidth;
                if (curSideSum > maxSideSum && curSideSum > 0)
                {
                    double ratio = maxSideSum / curSideSum;
                    SidebarCol.Width = new GridLength(Math.Max(190, Math.Round(SidebarCol.ActualWidth * ratio)));
                    InspectorCol.Width = new GridLength(Math.Max(260, Math.Round(InspectorCol.ActualWidth * ratio)));
                }
            }
            AiSplitterCol.Width = new GridLength(4);
            AiChatCol.Width = new GridLength(chatWidth);
            AiChatCol.MinWidth = 240;
            AiChatPanel.RefreshContextBadge();
        }
        else
        {
            AiSplitterCol.Width = new GridLength(0);
            AiChatCol.MinWidth = 0;
            AiChatCol.Width = new GridLength(0);
        }
    }

    private AiHudContextSnapshot BuildAiContextSnapshot()
    {
        var tokens = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (_schemeIndex != null)
        {
            foreach (var k in new[] { "G_Highlight", "G_PanelBg", "G_HealthValue", "G_Overheal", "G_LowHealthValue", "G_AmmoClipValue", "G_Hit", "G_Heal" })
            {
                if (_schemeIndex.Colors.TryGetValue(k, out var c))
                    tokens[k] = SchemeIndexer.FormatRgba(c.R, c.G, c.B, c.A);
            }
        }

        var activeLabel = _isCompositeHudView ? "Todo el HUD" : (_activeRelativePath ?? "Ninguno");
        var snippet = !_isCompositeHudView && !string.IsNullOrEmpty(CodeEditor.Text)
            ? (CodeEditor.Text.Length <= 2000 ? CodeEditor.Text : CodeEditor.Text[..2000])
            : null;

        return new AiHudContextSnapshot(
            ProjectNameLabel.Text,
            _editorMode.ToString(),
            activeLabel,
            _selectedBox?.SectionKey,
            _selectedBox != null ? HudControlGrouping.GetFriendlyName(_selectedBox.SectionKey, _selectedBox.FieldName) : null,
            tokens,
            string.IsNullOrEmpty(_activeProjectRoot) ? null : HudFontService.GetCurrentPrimaryFont(_activeProjectRoot),
            snippet);
    }

    private void ApplyAiHudActions(IReadOnlyList<AiProposedAction> actions)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot) || actions.Count == 0) return;

        if (_activeFilePath != null && File.Exists(_activeFilePath))
            _undoStack.PushSnapshot(_activeFilePath, CodeEditor.Text);

        var res = AiHudActionExecutor.ExecuteActions(_activeProjectRoot, actions, _aspectRatio, _minmode);
        if (res.AppliedCount == 0)
        {
            ShowToast("Ninguna acción del bloque pudo aplicarse al HUD activo", ToastKind.Warning);
            return;
        }

        foreach (var rel in res.TouchedRelativeFiles)
        {
            var p = Path.Combine(_activeProjectRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(p))
                _undoStack.PushSnapshot(p, File.ReadAllText(p));
        }

        Wireframe.LoadProjectAssets(_activeProjectRoot);
        RefreshSchemeAndFiles();
        BuildQuickTokensPanel();

        if (_activeFilePath != null && File.Exists(_activeFilePath))
        {
            var fresh = File.ReadAllText(_activeFilePath);
            _undoStack.PushSnapshot(_activeFilePath, fresh);
            CodeEditor.Text = fresh;
            _activeVdfDoc = VdfParser.Parse(fresh, _activeFilePath);
        }

        RefreshWireframeAndDiagnostics();
        UpdateUndoRedoButtons();
        if (_netCon.IsConnected) _netCon.RequestReloadSchemeDebounced(60);

        ShowToast($"IA aplicó {res.AppliedCount} cambio(s) al HUD", ToastKind.Success);
    }

    private void QuickAlign_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string align) return;

        if (_multiSelectedBoxes.Count > 1)
        {
            double vwM = VguiLayoutSolver.GetVirtualWidth(_aspectRatio);
            double vhM = VguiLayoutSolver.VirtualHeight;
            double minX = _multiSelectedBoxes.Min(b => b.X);
            double minY = _multiSelectedBoxes.Min(b => b.Y);
            double maxR = _multiSelectedBoxes.Max(b => b.X + b.Width);
            double maxB = _multiSelectedBoxes.Max(b => b.Y + b.Height);
            double gw = maxR - minX;
            double gh = maxB - minY;

            (double tgtX, double tgtY) = align switch
            {
                "TopLeft" => (24.0, 24.0),
                "Center" => ((vwM - gw) / 2.0, (vhM - gh) / 2.0),
                "TopRight" => (vwM - gw - 24.0, 24.0),
                "BottomLeft" => (24.0, vhM - gh - 24.0),
                "BottomCenter" => ((vwM - gw) / 2.0, vhM - gh - 24.0),
                "BottomRight" => (vwM - gw - 24.0, vhM - gh - 24.0),
                _ => (minX, minY)
            };

            Wireframe_MultiBoxesMoved(this, (_multiSelectedBoxes, tgtX - minX, tgtY - minY));
            return;
        }

        if (_selectedBox == null) return;
        EnsureActiveDocForBox(_selectedBox);
        if (_activeVdfDoc?.PrimarySection == null) return;
        if (_activeVdfDoc.PrimarySection.FindSectionRecursive(_selectedBox.SectionKey) == null)
            VguiLayoutSolver.MaterializeSectionFromBase(_activeProjectRoot, _activeVdfDoc, _selectedBox.SectionKey);

        double vw = VguiLayoutSolver.GetVirtualWidth(_aspectRatio);
        double vh = VguiLayoutSolver.VirtualHeight;
        double w = _selectedBox.Width;
        double h = _selectedBox.Height;

        (double targetX, double targetY) = align switch
        {
            "TopLeft" => (24.0, 24.0),
            "Center" => ((vw - w) / 2.0, (vh - h) / 2.0),
            "TopRight" => (vw - w - 24.0, 24.0),
            "BottomLeft" => (24.0, vh - h - 24.0),
            "BottomCenter" => ((vw - w) / 2.0, vh - h - 24.0),
            "BottomRight" => (vw - w - 24.0, vh - h - 24.0),
            _ => (_selectedBox.X, _selectedBox.Y)
        };

        double dx = targetX - _selectedBox.X;
        double dy = targetY - _selectedBox.Y;
        HudControlGrouping.MoveControlGroup(_activeVdfDoc.PrimarySection, _selectedBox.SectionKey, dx, dy, vw, vh, _minmode);

        var updated = _activeVdfDoc.ToText();
        if (_activeFilePath != null) _undoStack.PushSnapshot(_activeFilePath, updated);
        CodeEditor.Text = updated;
        UpdateUndoRedoButtons();
        PersistActiveFile($"Alineado ({HudControlGrouping.GetFriendlyName(_selectedBox.SectionKey, _selectedBox.FieldName)})", notifyTf2: true);
        RefreshWireframeAndDiagnostics();
        var refreshed = Wireframe.SceneBoxes.FirstOrDefault(b => b.SectionKey.Equals(_selectedBox.SectionKey, StringComparison.OrdinalIgnoreCase))
                        ?? (_selectedBox with { X = targetX, Y = targetY });
        Wireframe_BoxSelected(this, refreshed);
    }

    private void ApplyColorPickerSelection(bool isFg, string val)
    {
        if (_multiSelectedBoxes.Count > 1)
        {
            ApplyBatchMutation(_multiSelectedBoxes, (_, sec) =>
            {
                if (isFg)
                {
                    var fgKey = sec.FindProperties("fgcolor_override").Any() ? "fgcolor_override"
                        : sec.FindProperties("defaultFgColor_override").Any() ? "defaultFgColor_override"
                        : "fgcolor";
                    sec.SetOrAddProperty(fgKey, val);
                }
                else
                {
                    var bgKey = sec.FindProperties("fillcolor").Any() ? "fillcolor"
                        : sec.FindProperties("bgcolor_override").Any() ? "bgcolor_override"
                        : sec.FindProperties("defaultBgColor_override").Any() ? "defaultBgColor_override"
                        : "bgcolor";
                    sec.SetOrAddProperty(bgKey, val);
                }
            }, $"Color aplicado a {_multiSelectedBoxes.Count} elementos");
            return;
        }

        if (isFg) InspFgColor.Text = val;
        else InspBgColor.Text = val;
        if (_selectedBox?.SourceFilePath != null && _isCompositeHudView) EnsureActiveDocForBox(_selectedBox);
        ApplyInspector_Click(this, new RoutedEventArgs());
    }

    private void ApplyBatchMutation(
        IReadOnlyList<SolvedControlBox> boxes,
        Action<VdfSectionNode, VdfSectionNode> mutator,
        string toastMessage)
    {
        if (boxes.Count == 0) return;
        foreach (var group in boxes.GroupBy(b => b.SourceFilePath ?? _activeFilePath ?? string.Empty, StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrEmpty(group.Key) || !File.Exists(group.Key)) continue;
            var doc = VdfParser.ParseFile(group.Key);
            if (doc.PrimarySection == null) continue;
            bool dirty = false;
            foreach (var b in group)
            {
                var sec = doc.PrimarySection.FindSectionRecursive(b.SectionKey);
                if (sec == null) continue;
                mutator(doc.PrimarySection, sec);
                dirty = true;
            }
            if (!dirty) continue;
            var updated = doc.ToText();
            File.WriteAllText(group.Key, updated);
            _undoStack.PushSnapshot(group.Key, updated);
            if (_activeFilePath != null && string.Equals(Path.GetFullPath(_activeFilePath), Path.GetFullPath(group.Key), StringComparison.OrdinalIgnoreCase))
            {
                CodeEditor.Text = updated;
                _activeVdfDoc = doc;
            }
        }

        UpdateUndoRedoButtons();
        RefreshSchemeAndFiles();
        RefreshWireframeAndDiagnostics();
        if (_netCon.IsConnected) _netCon.RequestReloadSchemeDebounced(60);
        ShowToast(toastMessage, ToastKind.Success);
    }

    private void ScaleElement_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string raw) return;
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double ratio)) return;
        ApplyScaleToSelection(ratio);
    }

    private void FloatingScaleMinus_Click(object sender, RoutedEventArgs e) => ApplyScaleToSelection(0.85);
    private void FloatingScalePlus_Click(object sender, RoutedEventArgs e) => ApplyScaleToSelection(1.15);

    private void ApplyScaleToSelection(double ratio)
    {
        double vw = VguiLayoutSolver.GetVirtualWidth(_aspectRatio);
        double vh = VguiLayoutSolver.VirtualHeight;

        if (_multiSelectedBoxes.Count > 1)
        {
            ApplyBatchMutation(_multiSelectedBoxes, (root, sec) =>
                HudControlGrouping.ScaleControlGroupAndFont(_activeProjectRoot, root, sec.Key, ratio, vw, vh, _minmode),
                $"Tamaño ajustado en {_multiSelectedBoxes.Count} elementos");
            return;
        }

        if (_selectedBox == null) return;
        EnsureActiveDocForBox(_selectedBox);
        if (_activeVdfDoc?.PrimarySection == null) return;

        HudControlGrouping.ScaleControlGroupAndFont(_activeProjectRoot, _activeVdfDoc.PrimarySection, _selectedBox.SectionKey, ratio, vw, vh, _minmode);

        var updated = _activeVdfDoc.ToText();
        if (_activeFilePath != null) _undoStack.PushSnapshot(_activeFilePath, updated);
        CodeEditor.Text = updated;
        UpdateUndoRedoButtons();
        RefreshSchemeAndFiles();
        PersistActiveFile($"Tamaño ajustado ({HudControlGrouping.GetFriendlyName(_selectedBox.SectionKey, _selectedBox.FieldName)})", notifyTf2: true);
        RefreshWireframeAndDiagnostics();
        Wireframe_BoxSelected(this, _selectedBox with { Width = _selectedBox.Width * ratio, Height = _selectedBox.Height * ratio });
    }

    private void FloatingToggleVisible_Click(object sender, RoutedEventArgs e)
    {
        bool nextVisible = !(InspBasicVisible.IsChecked == true);
        InspBasicVisible.IsChecked = nextVisible;
        InspVisible.IsChecked = nextVisible;
        ApplyVisibilityToSelection(nextVisible);
    }

    private void BasicVisible_Click(object sender, RoutedEventArgs e)
    {
        ApplyVisibilityToSelection(InspBasicVisible.IsChecked == true);
    }

    private void ApplyVisibilityToSelection(bool visible)
    {
        if (_multiSelectedBoxes.Count > 1)
        {
            foreach (var b in _multiSelectedBoxes)
            {
                var path = b.SourceFilePath ?? _activeFilePath;
                if (!string.IsNullOrEmpty(path))
                    HudUnifiedBlocksService.ApplyUnifiedVisibility(path, b.SectionKey, visible, _minmode);
            }
            if (_activeFilePath != null && File.Exists(_activeFilePath))
            {
                var fresh = File.ReadAllText(_activeFilePath);
                CodeEditor.Text = fresh;
                _activeVdfDoc = VdfParser.Parse(fresh, _activeFilePath);
                _undoStack.PushSnapshot(_activeFilePath, fresh);
            }
            _multiSelectedBoxes = _multiSelectedBoxes.Select(b => b with { Visible = visible, Alpha = visible ? 255 : b.Alpha }).ToList();
            if (_selectedBox != null) _selectedBox = _selectedBox with { Visible = visible };
            InspBasicVisible.IsChecked = visible;
            InspVisible.IsChecked = visible;
            FloatingVisibleBtn.Content = visible ? "Ocultar" : "Mostrar";
            UpdateUndoRedoButtons();
            RefreshSchemeAndFiles();
            RefreshWireframeAndDiagnostics();
            if (_netCon.IsConnected) _netCon.RequestReloadSchemeDebounced(60);
            ShowToast(visible ? $"{_multiSelectedBoxes.Count} elementos mostrados" : $"{_multiSelectedBoxes.Count} elementos ocultados", ToastKind.Success);
            return;
        }

        if (_selectedBox == null) return;
        EnsureActiveDocForBox(_selectedBox);
        if (!string.IsNullOrEmpty(_activeFilePath))
        {
            if (_activeVdfDoc?.PrimarySection != null &&
                _activeVdfDoc.PrimarySection.FindSectionRecursive(_selectedBox.SectionKey) == null)
            {
                if (VguiLayoutSolver.MaterializeSectionFromBase(_activeProjectRoot, _activeVdfDoc, _selectedBox.SectionKey) != null)
                    File.WriteAllText(_activeFilePath, _activeVdfDoc.ToText());
            }

            HudUnifiedBlocksService.ApplyUnifiedVisibility(_activeFilePath, _selectedBox.SectionKey, visible, _minmode);
            _selectedBox = _selectedBox with { Visible = visible };
            _multiSelectedBoxes = [_selectedBox];
            FinishCustomElementMutation(_activeFilePath, _selectedBox.SectionKey,
                visible
                    ? "Elemento visible en pantalla"
                    : (Wireframe.ShowHidden
                        ? "Elemento ocultado (mostrando fantasma en lienzo)"
                        : "Elemento ocultado (usa 'Ocultos' o 'Elementos' para restaurarlo)"),
                selectCreated: true);

            InspBasicVisible.IsChecked = visible;
            InspVisible.IsChecked = visible;
            FloatingVisibleBtn.Content = visible ? "Ocultar" : "Mostrar";
        }
    }

    private void ResetZoom_Click(object sender, RoutedEventArgs e)
    {
        Wireframe.ResetZoomAndPan();
    }

    private void PureInGameToggle_Click(object sender, RoutedEventArgs e)
    {
        bool pure = PureInGameToggle.IsChecked == true;
        ApplyPureInGamePreview(pure);
    }

    private void ApplyPureInGamePreview(bool pure)
    {
        PureInGameToggle.IsChecked = pure;
        MenuPureInGame.IsChecked = pure;
        if (pure && !Wireframe.MockInGame)
        {
            Wireframe.MockInGame = true;
            MenuMockInGame.IsChecked = true;
        }
        Wireframe.PureInGamePreview = pure;
        UpdateCanvasFloatingBar();
        ShowToast(pure ? "Vista Pura 1:1 activada (sin cuadrícula ni marcos)." : "Vista de edición restaurada.", ToastKind.Info);
    }

    private void ExportCanvasPng_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot)) return;
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Guardar captura limpia 1:1 del HUD",
            Filter = "Imagen PNG (*.png)|*.png",
            FileName = $"{new DirectoryInfo(_activeProjectRoot).Name}_hud_1a1.png",
            DefaultExt = ".png"
        };
        if (dlg.ShowDialog() != true) return;
        ExportCleanHudPngToPath(dlg.FileName, showToast: true);
    }

    private void ExportCleanHudPngToPath(string pngPath, bool showToast)
    {
        var bmp = Wireframe.RenderCleanHudBitmap();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(pngPath))!);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using var fs = File.Create(pngPath);
        encoder.Save(fs);
        if (showToast)
            ShowToast($"Captura 1:1 exportada ({bmp.PixelWidth}x{bmp.PixelHeight} sin marcos)", ToastKind.Success);
    }

    private void Wireframe_MultiBoxesMoved(object? sender, (IReadOnlyList<SolvedControlBox> Boxes, double DeltaX, double DeltaY) e)
    {
        if (e.Boxes.Count == 0 || (Math.Abs(e.DeltaX) < 0.25 && Math.Abs(e.DeltaY) < 0.25)) return;
        double vw = VguiLayoutSolver.GetVirtualWidth(_aspectRatio);
        double vh = VguiLayoutSolver.VirtualHeight;

        var touchedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in e.Boxes.GroupBy(b => b.SourceFilePath ?? _activeFilePath ?? string.Empty, StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrEmpty(group.Key) || !File.Exists(group.Key)) continue;
            var doc = VdfParser.ParseFile(group.Key);
            if (doc.PrimarySection == null) continue;
            foreach (var box in group)
            {
                if (Wireframe.GroupShadows && IsLinkedShadowAlreadyCovered(box.SectionKey, group))
                    continue;
                HudControlGrouping.MoveControlGroup(doc.PrimarySection, box.SectionKey, e.DeltaX, e.DeltaY, vw, vh, _minmode);
            }
            var text = doc.ToText();
            File.WriteAllText(group.Key, text);
            _undoStack.PushSnapshot(group.Key, text);
            touchedFiles.Add(group.Key);
        }

        if (_activeFilePath != null && touchedFiles.Contains(_activeFilePath))
        {
            var fresh = File.ReadAllText(_activeFilePath);
            CodeEditor.Text = fresh;
            _activeVdfDoc = VdfParser.Parse(fresh, _activeFilePath);
        }

        UpdateUndoRedoButtons();
        RefreshSchemeAndFiles();
        RefreshWireframeAndDiagnostics();
        if (_netCon.IsConnected) _netCon.RequestReloadSchemeDebounced(60);
        ShowToast($"Movidos {e.Boxes.Count} elementos en grupo", ToastKind.Success);
    }

    private static bool IsLinkedShadowAlreadyCovered(string candidateKey, IEnumerable<SolvedControlBox> group)
    {
        if (!HudControlGrouping.IsShadowOrBgKey(candidateKey))
            return false;
        foreach (var primary in group)
        {
            if (primary.SectionKey.Equals(candidateKey, StringComparison.OrdinalIgnoreCase)) continue;
            var pk = primary.SectionKey;
            var stem = pk.StartsWith("G_", StringComparison.OrdinalIgnoreCase) ? pk[2..] : "G_" + pk;
            foreach (var s in new[] { pk, stem })
            {
                if (candidateKey.Equals(s + "Shadow", StringComparison.OrdinalIgnoreCase) ||
                    candidateKey.Equals(s + "BG", StringComparison.OrdinalIgnoreCase) ||
                    candidateKey.Equals(s + "ImageBG", StringComparison.OrdinalIgnoreCase) ||
                    candidateKey.Equals(s + "BonusImage", StringComparison.OrdinalIgnoreCase) ||
                    candidateKey.Equals(s + "BonusImageBG", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return false;
    }

    private void CustomLabelAlign_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedBox == null || sender is not Button btn || btn.Tag is not string align) return;
        EnsureActiveDocForBox(_selectedBox);
        if (string.IsNullOrEmpty(_activeFilePath)) return;
        if (HudCustomElementsService.UpdateLabelStyle(_activeFilePath, _selectedBox.SectionKey, align, null))
            FinishCustomElementMutation(_activeFilePath, _selectedBox.SectionKey, $"Alineación: {align}", selectCreated: true);
    }

    private void InspBasicLabelFontCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressLabelFontSync || _selectedBox == null || InspBasicLabelFontCombo.SelectedItem is not string fontName) return;
        EnsureActiveDocForBox(_selectedBox);
        if (string.IsNullOrEmpty(_activeFilePath)) return;
        if (HudCustomElementsService.UpdateLabelStyle(_activeFilePath, _selectedBox.SectionKey, null, fontName))
            FinishCustomElementMutation(_activeFilePath, _selectedBox.SectionKey, $"Fuente: {fontName}", selectCreated: true);
    }

    private void DuplicateCustomElement_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedBox == null || string.IsNullOrEmpty(_activeProjectRoot)) return;
        EnsureActiveDocForBox(_selectedBox);
        if (string.IsNullOrEmpty(_activeFilePath)) return;

        var (ok, createdKey, msg) = HudCustomElementsService.DuplicateCustomElement(_activeFilePath, _selectedBox.SectionKey);
        if (!ok)
        {
            ShowToast(msg, ToastKind.Warning);
            return;
        }
        FinishCustomElementMutation(_activeFilePath, createdKey, msg, selectCreated: true);
    }

    private string ResolveCustomElementTargetPath()
    {
        if (!_isCompositeHudView &&
            !string.IsNullOrEmpty(_activeFilePath) &&
            File.Exists(_activeFilePath) &&
            _activeRelativePath?.EndsWith(".res", StringComparison.OrdinalIgnoreCase) == true)
        {
            return _activeFilePath;
        }
        return Path.Combine(_activeProjectRoot, "scripts", "hudlayout.res");
    }

    private void AttachToolboxDragSources()
    {
        void BindDrag(Button btn, string kind)
        {
            btn.PreviewMouseLeftButtonDown += (_, e) => _toolboxDragStart = e.GetPosition(btn);
            btn.PreviewMouseLeftButtonUp += (_, _) => _toolboxDragStart = null;
            btn.PreviewMouseMove += (_, e) =>
            {
                if (e.LeftButton != MouseButtonState.Pressed || _toolboxDragStart == null) return;
                var delta = e.GetPosition(btn) - _toolboxDragStart.Value;
                if (Math.Abs(delta.X) > 6 || Math.Abs(delta.Y) > 6)
                {
                    _toolboxDragStart = null;
                    DragDrop.DoDragDrop(btn, new DataObject("Tf2ToolboxKind", kind), DragDropEffects.Copy);
                }
            };
        }

        BindDrag(ToolAddBoxBtn, "box");
        BindDrag(ToolAddLabelBtn, "label");
        BindDrag(ToolAddBarBtn, "bar");
        BindDrag(ToolAddImageBtn, "image");
    }

    private void Wireframe_ComponentDropped(object? sender, (string Kind, double VirtualX, double VirtualY) e)
    {
        CreateCustomElementAt(e.Kind, e.VirtualX, e.VirtualY);
    }

    private void AddCustomBox_Click(object sender, RoutedEventArgs e) => CreateCustomElement("box");
    private void AddCustomLabel_Click(object sender, RoutedEventArgs e) => CreateCustomElement("label");
    private void AddCustomBar_Click(object sender, RoutedEventArgs e) => CreateCustomElement("bar");
    private void AddCustomImage_Click(object sender, RoutedEventArgs e) => CreateCustomElement("image");

    private void CreateCustomElement(string kind)
    {
        double cx = VguiLayoutSolver.GetVirtualWidth(_aspectRatio) / 2.0;
        double cy = VguiLayoutSolver.VirtualHeight / 2.0;
        CreateCustomElementAt(kind, cx, cy);
    }

    private void CreateCustomElementAt(string kind, double cx, double cy)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot)) return;
        string targetPath = ResolveCustomElementTargetPath();
        if (!File.Exists(targetPath))
        {
            ShowToast("No se encontró el archivo destino para agregar elementos", ToastKind.Warning);
            return;
        }

        (bool ok, string createdKey, string msg) result;
        if (kind == "image")
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Elegir imagen PNG/JPG/TGA para convertir a VTF",
                Filter = "Imágenes (*.png;*.jpg;*.jpeg;*.tga;*.bmp)|*.png;*.jpg;*.jpeg;*.tga;*.bmp"
            };
            if (dlg.ShowDialog() != true) return;

            var decoder = BitmapDecoder.Create(new Uri(dlg.FileName), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames.FirstOrDefault();
            if (frame == null)
            {
                ShowToast("No se pudo leer la imagen seleccionada", ToastKind.Warning);
                return;
            }
            int w = VtfEncoder.NearestPowerOfTwoClamped(frame.PixelWidth, 1024);
            int h = VtfEncoder.NearestPowerOfTwoClamped(frame.PixelHeight, 1024);
            BitmapSource scaled = (w != frame.PixelWidth || h != frame.PixelHeight)
                ? new TransformedBitmap(frame, new ScaleTransform((double)w / frame.PixelWidth, (double)h / frame.PixelHeight))
                : frame;
            var bgra = new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[w * h * 4];
            bgra.CopyPixels(pixels, w * 4, 0);

            var stem = "custom_" + HudProjectManager.SanitizeHudName(Path.GetFileNameWithoutExtension(dlg.FileName));
            var (_, _, hudRef) = VtfEncoder.WriteTextureAndMaterial(_activeProjectRoot, "vgui/replay/thumbnails", stem, w, h, pixels, translucent: true);
            Wireframe.LoadProjectAssets(_activeProjectRoot);
            result = HudCustomElementsService.AddCustomImage(targetPath, hudRef, cx, cy, 72, 72);
        }
        else
        {
            result = kind switch
            {
                "label" => HudCustomElementsService.AddCustomLabel(targetPath, "Mi Texto", cx, cy),
                "bar" => HudCustomElementsService.AddCustomAccentBar(targetPath, cx, cy),
                _ => HudCustomElementsService.AddCustomBox(targetPath, cx, cy)
            };
        }

        if (!result.ok)
        {
            ShowToast(result.msg, ToastKind.Warning);
            return;
        }

        FinishCustomElementMutation(targetPath, result.createdKey, result.msg, selectCreated: true);
    }

    private void ApplyBasicText_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedBox == null || string.IsNullOrEmpty(_activeProjectRoot)) return;
        EnsureActiveDocForBox(_selectedBox);
        if (string.IsNullOrEmpty(_activeFilePath) || !File.Exists(_activeFilePath)) return;

        var newText = InspBasicLabelBox.Text.Trim();
        if (!HudCustomElementsService.UpdateCustomLabelText(_activeFilePath, _selectedBox.SectionKey, newText))
        {
            ShowToast("No se pudo actualizar el texto del elemento", ToastKind.Warning);
            return;
        }

        InspLabelText.Text = newText;
        FinishCustomElementMutation(_activeFilePath, _selectedBox.SectionKey, "Texto actualizado", selectCreated: true);
    }

    private void DeleteCustomElement_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot)) return;
        if (_multiSelectedBoxes.Count > 1)
        {
            int removed = 0;
            string? lastPath = null;
            foreach (var b in _multiSelectedBoxes.ToList())
            {
                var p = b.SourceFilePath ?? _activeFilePath;
                if (!string.IsNullOrEmpty(p) && HudCustomElementsService.RemoveElement(p, b.SectionKey))
                {
                    removed++;
                    lastPath = p;
                }
            }
            if (removed == 0)
            {
                ShowToast("Solo se pueden eliminar elementos personalizados agregados", ToastKind.Warning);
                return;
            }
            _selectedBox = null;
            _multiSelectedBoxes.Clear();
            Wireframe.SelectedKey = null;
            ShowInspectorEmpty();
            if (lastPath != null)
                FinishCustomElementMutation(lastPath, string.Empty, $"{removed} elementos eliminados", selectCreated: false);
            return;
        }

        if (_selectedBox == null) return;
        EnsureActiveDocForBox(_selectedBox);
        if (string.IsNullOrEmpty(_activeFilePath) || !File.Exists(_activeFilePath)) return;

        var keyToDelete = _selectedBox.SectionKey;
        if (!HudCustomElementsService.RemoveElement(_activeFilePath, keyToDelete))
        {
            ShowToast("Solo se pueden eliminar elementos personalizados agregados", ToastKind.Warning);
            return;
        }

        _selectedBox = null;
        _multiSelectedBoxes.Clear();
        Wireframe.SelectedKey = null;
        ShowInspectorEmpty();
        FinishCustomElementMutation(_activeFilePath, string.Empty, $"Elemento '{keyToDelete}' eliminado", selectCreated: false);
    }

    private void FinishCustomElementMutation(string targetPath, string selectKey, string toastMessage, bool selectCreated)
    {
        var fresh = File.ReadAllText(targetPath);
        _undoStack.PushSnapshot(targetPath, fresh);

        if (!_isCompositeHudView &&
            !string.IsNullOrEmpty(_activeFilePath) &&
            string.Equals(Path.GetFullPath(_activeFilePath), Path.GetFullPath(targetPath), StringComparison.OrdinalIgnoreCase))
        {
            CodeEditor.Text = fresh;
            _activeVdfDoc = VdfParser.Parse(fresh, targetPath);
        }

        SetDirty(false);
        SyncActiveHudToTf2CustomIfCopied();
        UpdateModifiedBadge();
        UpdateActiveTreeNodeModifiedFlag();
        UpdateUndoRedoButtons();
        RefreshSchemeAndFiles();
        RefreshWireframeAndDiagnostics();

        if (selectCreated && !string.IsNullOrEmpty(selectKey))
        {
            var pool = _isCompositeHudView
                ? VguiLayoutSolver.SolveCompositeHud(_activeProjectRoot, _aspectRatio, _minmode, includeHidden: true)
                : VguiLayoutSolver.SolveDocument(_activeProjectRoot, VdfParser.Parse(fresh, targetPath), _aspectRatio, _minmode);
            var createdBox = pool.FirstOrDefault(b => b.SectionKey.Equals(selectKey, StringComparison.OrdinalIgnoreCase));
            if (createdBox != null)
            {
                Wireframe.SelectedKey = createdBox.SectionKey;
                Wireframe_BoxSelected(this, createdBox);
            }
        }

        if (_netCon.IsConnected) _netCon.RequestReloadSchemeDebounced(60);
        ShowToast(toastMessage, ToastKind.Success);
    }

    private void UserGuidesPanel_GuideActionRequested(object? sender, string actionKey)
    {
        switch (actionKey)
        {
            case "open-wizard":
                ShowStartHub();
                StartHub.ShowWizard();
                break;
            case "open-tokens":
                if (EnsureActiveProjectOrPrompt()) SelectSidebar("Tokens");
                break;
            case "open-wireframe":
                if (EnsureActiveProjectOrPrompt())
                {
                    SelectSidebar(_editorMode == HudEditorMode.BasicVisual ? "Tokens" : "Explorer");
                    SetViewMode("Wireframe");
                }
                break;
            case "open-deploy":
                SelectSidebar("Deploy");
                break;
            case "open-animations":
                if (EnsureActiveProjectOrPrompt())
                {
                    SelectSidebar("Explorer");
                    SetViewMode("Split");
                    var anim = Path.Combine(_activeProjectRoot, "scripts", "toonhudanimations.txt");
                    if (File.Exists(anim)) OpenFile(anim);
                }
                break;
        }
    }

    private bool EnsureActiveProjectOrPrompt()
    {
        if (!string.IsNullOrEmpty(_activeProjectRoot) && Directory.Exists(_activeProjectRoot))
            return true;
        ShowStartHub();
        return false;
    }

    private void ApplyTheme(bool dark)
    {
        var app = (App)Application.Current;
        app.SetTheme(dark);
        MenuThemeToggle.Header = dark ? "Cambiar a Tema Claro" : "Cambiar a Tema Oscuro";
        StartHub.SyncThemeButton(dark);
        StartHub.RefreshRecentList();
        UserGuidesPanel.Initialize(_ideRoot);
        ApplyFileFilter();
        Wireframe.InvalidateVisual();
    }

    private void ThemeToggle_Click(object sender, RoutedEventArgs e)
    {
        var app = (App)Application.Current;
        ApplyTheme(!app.IsDarkTheme);
    }

    private void MenuAspectRatio_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem clicked || clicked.Tag is not string raw) return;
        foreach (var item in new[] { MenuRatio169, MenuRatio1610, MenuRatio43, MenuRatio219 })
            item.IsChecked = item == clicked;

        if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double ar))
        {
            _aspectRatio = ar;
            RefreshWireframeAndDiagnostics();
        }
    }

    private void MenuToggleMinmode_Click(object sender, RoutedEventArgs e)
    {
        _minmode = MenuMinmode.IsChecked;
        RefreshWireframeAndDiagnostics();
    }

    private void MenuToggleHidden_Click(object sender, RoutedEventArgs e)
    {
        bool show = MenuShowHidden.IsChecked;
        ShowHiddenToggle.IsChecked = show;
        Wireframe.ShowHidden = show;
        RefreshWireframeAndDiagnostics();
    }

    private void MenuToggleMock_Click(object sender, RoutedEventArgs e) =>
        Wireframe.MockInGame = MenuMockInGame.IsChecked;

    private void MenuToggleSnap_Click(object sender, RoutedEventArgs e) =>
        Wireframe.SnapEnabled = MenuSnap.IsChecked;

    private void MenuTogglePure_Click(object sender, RoutedEventArgs e) =>
        ApplyPureInGamePreview(MenuPureInGame.IsChecked);

    private void MenuToggleCenterCrosshair_Click(object sender, RoutedEventArgs e)
    {
        CenterCrosshairToggle.IsChecked = MenuCenterCrosshair.IsChecked;
        CenterCrosshairToggle_Click(sender, e);
    }

    private void MenuToggleEditorMode_Click(object sender, RoutedEventArgs e)
    {
        ApplyEditorMode(_editorMode == HudEditorMode.BasicVisual ? HudEditorMode.AdvancedCode : HudEditorMode.BasicVisual);
    }

    private void MenuToggleAiChat_Click(object sender, RoutedEventArgs e) =>
        SetAiChatVisible(!_isAiChatOpen);

    private void MenuToggleBottomPanel_Click(object sender, RoutedEventArgs e)
    {
        BottomRow.Height = BottomRow.Height.Value > 0 ? new GridLength(0) : new GridLength(170);
    }

    private void MenuOpenUserGuides_Click(object sender, RoutedEventArgs e)
    {
        NavUserGuides.IsChecked = true;
        SelectSidebar("UserGuides");
    }

    private void MenuExportVpk_Click(object sender, RoutedEventArgs e) => ExportVpk_Click(sender, e);

    private void ViewMode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton clicked || clicked.Tag is not string mode) return;
        SetViewMode(mode);
    }

    private void SetViewMode(string mode)
    {
        ViewSplitBtn.IsChecked = mode == "Split";
        ViewCodeBtn.IsChecked = mode == "Code";
        ViewWireBtn.IsChecked = mode == "Wireframe";

        if (mode == "Split")
        {
            CodeCol.Width = new GridLength(1, GridUnitType.Star);
            SplitCol.Width = new GridLength(4);
            PreviewCol.Width = new GridLength(1, GridUnitType.Star);
        }
        else if (mode == "Code")
        {
            CodeCol.Width = new GridLength(1, GridUnitType.Star);
            SplitCol.Width = new GridLength(0);
            PreviewCol.Width = new GridLength(0);
        }
        else
        {
            CodeCol.Width = new GridLength(0);
            SplitCol.Width = new GridLength(0);
            PreviewCol.Width = new GridLength(1, GridUnitType.Star);
        }
    }

    private void FileFilterBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFileFilter();
    private void SchemeSearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplySchemeFilter();

    private void FileTreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (_suppressTreeSync || _editorMode == HudEditorMode.BasicVisual) return;
        if (e.NewValue is FileTreeNode node && !node.IsDirectory && File.Exists(node.FullPath))
        {
            if (!_isCompositeHudView &&
                !string.IsNullOrEmpty(_activeFilePath) &&
                string.Equals(Path.GetFullPath(node.FullPath), Path.GetFullPath(_activeFilePath), StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            OpenFile(node.FullPath);
        }
    }

    private void SchemeListBox_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SchemeListBox.SelectedItem is SchemeEntryItem item)
            OpenFile(item.FilePath, item.Line);
    }

    private void DiagnosticsList_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DiagnosticsList.SelectedItem is DiagnosticItem item)
            OpenFile(item.FilePath, item.Line);
    }

    private void JumpToControlLine_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedBox != null)
            CodeEditor.GoToLine(_selectedBox.SourceLine);
    }

    private void BrowseProject_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Selecciona la carpeta raíz de tu HUD (donde está info.vdf)"
        };
        if (dialog.ShowDialog() == true)
            LoadProject(dialog.FolderName);
    }

    private void RefreshDeployStatus()
    {
        var status = Tf2CustomDeployer.InspectLink(Tf2CustomPathBox.Text.Trim(), CustomHudNameBox.Text.Trim(), _activeProjectRoot);
        DeployStatusText.Text = status.Message;
    }

    private void LinkToTf2_Click(object sender, RoutedEventArgs e)
    {
        var customDir = Tf2CustomPathBox.Text.Trim();
        var hudName = CustomHudNameBox.Text.Trim();
        var (ok, msg) = Tf2CustomDeployer.CreateJunction(customDir, hudName, _activeProjectRoot);
        if (!ok && msg.Contains("carpeta física", StringComparison.OrdinalIgnoreCase))
        {
            var confirm = MessageBox.Show(
                $"Ya existe una carpeta física '{hudName}' en tf/custom.\n\n¿Deseas reemplazarla por un enlace en vivo (Junction) para que TF2 cargue automáticamente todos los cambios del IDE?",
                "Reemplazar carpeta en tf/custom",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (confirm == MessageBoxResult.Yes)
                (ok, msg) = Tf2CustomDeployer.CreateJunction(customDir, hudName, _activeProjectRoot, replaceExistingFolder: true);
        }
        DeployStatusText.Text = msg;
        AppendNetConLog(msg);
        if (ok) ShowToast(msg, ToastKind.Success);
    }

    private void CreateWorkCopy_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Elige carpeta destino para crear una copia editable desde ToonHUD Base"
        };
        if (dialog.ShowDialog() == true)
        {
            var (ok, msg) = Tf2CustomDeployer.CopyTemplateToWorkspace(_baseTemplateRoot, dialog.FolderName);
            AppendNetConLog(msg);
            if (ok) LoadProject(dialog.FolderName);
        }
    }

    private async void ConnectNetCon_Click(object sender, RoutedEventArgs e)
    {
        if (_netCon.IsConnected)
        {
            _netCon.Disconnect();
            return;
        }
        int port = int.TryParse(NetConPortBox.Text, out int p) ? p : 2121;
        await _netCon.ConnectAsync("127.0.0.1", port);
    }

    private async void SendReloadOnly_Click(object sender, RoutedEventArgs e) => await _netCon.SendCommandAsync("hud_reloadscheme");
    private async void ToggleTf2DrawTree_Click(object sender, RoutedEventArgs e) => await _netCon.SendCommandAsync("vgui_drawtree 1");
    private async void ToggleTf2Minmode_Click(object sender, RoutedEventArgs e) => await _netCon.SendCommandAsync("toggle cl_hud_minmode 0 1");

    private async void NetConQuickCmd_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string cmd) return;
        await _netCon.SendCommandAsync(cmd);
        ShowToast($"Enviado a TF2: {cmd}", ToastKind.Info);
    }

    private void ExportVpk_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot) || !Directory.Exists(_activeProjectRoot)) return;
        var hudName = Path.GetFileName(_activeProjectRoot.TrimEnd('\\', '/'));
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Exportar HUD como paquete único .VPK para tf/custom",
            FileName = $"{hudName}.vpk",
            Filter = "Valve Pack (*.vpk)|*.vpk"
        };
        if (dialog.ShowDialog() == true)
            ExportProjectVpkToPath(dialog.FileName, showModal: true);
    }

    private (bool Success, string Message) ExportProjectVpkToPath(string vpkPath, bool showModal)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot) || !Directory.Exists(_activeProjectRoot))
            return (false, "Sin proyecto activo.");
        var (ok, _, msg) = VpkWriter.ExportToVpk(_activeProjectRoot, vpkPath);
        AppendNetConLog(msg);
        if (showModal)
            MessageBox.Show(msg, "Exportar HUD (.VPK)", MessageBoxButton.OK, MessageBoxImage.Information);
        else
            ShowToast(msg, ok ? ToastKind.Success : ToastKind.Warning);
        return (ok, msg);
    }

    private void RefreshSnapshotsList()
    {
        if (string.IsNullOrEmpty(_activeProjectRoot) || !Directory.Exists(_activeProjectRoot))
        {
            SnapshotsCombo.ItemsSource = null;
            return;
        }
        var items = _snapshotService.ListSnapshots(_activeProjectRoot);
        SnapshotsCombo.ItemsSource = items;
        if (items.Count > 0) SnapshotsCombo.SelectedIndex = 0;
    }

    private void SaveSnapshot_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot)) return;
        var (ok, _, msg) = _snapshotService.CreateSnapshot(_activeProjectRoot, SnapshotLabelBox.Text);
        RefreshSnapshotsList();
        ShowToast(msg, ok ? ToastKind.Success : ToastKind.Warning);
    }

    private void RestoreSnapshot_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot) || SnapshotsCombo.SelectedItem is not HudSnapshotInfo snap)
        {
            ShowToast("Selecciona primero un Snapshot guardado", ToastKind.Info);
            return;
        }
        var (ok, msg) = _snapshotService.RestoreSnapshot(_activeProjectRoot, snap);
        if (ok)
        {
            Wireframe.LoadProjectAssets(_activeProjectRoot);
            RefreshSchemeAndFiles();
            BuildQuickTokensPanel();
            if (_isCompositeHudView)
                ShowCompositeHud();
            else if (_activeFilePath != null && File.Exists(_activeFilePath))
                OpenFile(_activeFilePath);
            if (_netCon.IsConnected) _netCon.RequestReloadSchemeDebounced(60);
        }
        ShowToast(msg, ok ? ToastKind.Success : ToastKind.Warning);
    }

    private void RefreshSoundDeployStatus()
    {
        if (string.IsNullOrEmpty(_activeProjectRoot))
        {
            HitsoundStatusText.Text = "Sin proyecto activo";
            KillsoundStatusText.Text = "Sin proyecto activo";
            return;
        }

        string Describe(Tf2SoundSlot slot)
        {
            var path = Tf2SoundDeployer.GetSlotAbsolutePath(_activeProjectRoot, slot);
            if (!File.Exists(path)) return "Sin personalizar (usa sonido default de TF2)";
            return Tf2SoundDeployer.ValidateWavFile(path).Summary;
        }

        HitsoundStatusText.Text = Describe(Tf2SoundSlot.Hitsound);
        KillsoundStatusText.Text = Describe(Tf2SoundSlot.Killsound);
    }

    private void ImportHitsound_Click(object sender, RoutedEventArgs e) => ImportWavToSlot(Tf2SoundSlot.Hitsound);
    private void ImportKillsound_Click(object sender, RoutedEventArgs e) => ImportWavToSlot(Tf2SoundSlot.Killsound);
    private void PlayHitsound_Click(object sender, RoutedEventArgs e) => PlaySlotSound(Tf2SoundSlot.Hitsound);
    private void PlayKillsound_Click(object sender, RoutedEventArgs e) => PlaySlotSound(Tf2SoundSlot.Killsound);
    private void ClearHitsound_Click(object sender, RoutedEventArgs e) => ClearSlotSound(Tf2SoundSlot.Hitsound);
    private void ClearKillsound_Click(object sender, RoutedEventArgs e) => ClearSlotSound(Tf2SoundSlot.Killsound);

    private void ImportWavToSlot(Tf2SoundSlot slot)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot)) return;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = slot == Tf2SoundSlot.Hitsound ? "Seleccionar hitsound (.wav)" : "Seleccionar killsound (.wav)",
            Filter = "Audio WAV (*.wav)|*.wav"
        };
        if (dlg.ShowDialog() != true) return;
        InstallSoundFileToSlot(dlg.FileName, slot);
    }

    private void InstallSoundFileToSlot(string wavFilePath, Tf2SoundSlot slot)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot)) return;
        var (ok, msg, val) = Tf2SoundDeployer.InstallSound(_activeProjectRoot, wavFilePath, slot);
        RefreshSoundDeployStatus();
        if (ok) RefreshSchemeAndFiles();
        ShowToast(msg, ok && val.IsTf2Safe ? ToastKind.Success : ToastKind.Warning);
    }

    private void PlaySlotSound(Tf2SoundSlot slot)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot)) return;
        var path = Tf2SoundDeployer.GetSlotAbsolutePath(_activeProjectRoot, slot);
        if (!File.Exists(path))
        {
            ShowToast("Primero importa un archivo .wav para este espacio", ToastKind.Info);
            return;
        }
        try
        {
            _wavPlayer.Stop();
            _wavPlayer.Open(new Uri(path, UriKind.Absolute));
            _wavPlayer.Play();
        }
        catch (Exception ex)
        {
            ShowToast($"No se pudo reproducir el WAV: {ex.Message}", ToastKind.Warning);
        }
    }

    private void ClearSlotSound(Tf2SoundSlot slot)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot)) return;
        if (Tf2SoundDeployer.RemoveSound(_activeProjectRoot, slot))
        {
            _wavPlayer.Stop();
            RefreshSoundDeployStatus();
            RefreshSchemeAndFiles();
            ShowToast($"{Tf2SoundDeployer.GetSlotRelativePath(slot)} eliminado del HUD", ToastKind.Info);
        }
    }

    private async void EnableHitsoundsNetCon_Click(object sender, RoutedEventArgs e)
    {
        await _netCon.SendCommandAsync("tf_dingalingaling 1");
        await _netCon.SendCommandAsync("tf_dingalingaling_lasthit 1");
        await _netCon.SendCommandAsync("snd_restart");
        ShowToast("Comandos de Hitsound/Killsound enviados a TF2", ToastKind.Success);
    }

    private async void SendCustomNetCon_Click(object sender, RoutedEventArgs e)
    {
        var cmd = NetConCmdBox.Text.Trim();
        if (string.IsNullOrEmpty(cmd)) return;
        NetConCmdBox.Clear();
        await _netCon.SendCommandAsync(cmd);
    }

    private void NetConCmdBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SendCustomNetCon_Click(sender, e);
            e.Handled = true;
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SaveAndReload_Click(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.B && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Alt))
        {
            SetAiChatVisible(!_isAiChatOpen);
            e.Handled = true;
        }
        else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control && Keyboard.FocusedElement is not TextBox)
        {
            Undo_Click(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.D && Keyboard.Modifiers == ModifierKeys.Control && Keyboard.FocusedElement is not TextBox)
        {
            DuplicateCustomElement_Click(sender, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.Y && Keyboard.Modifiers == ModifierKeys.Control && Keyboard.FocusedElement is not TextBox)
        {
            Redo_Click(sender, e);
            e.Handled = true;
        }
    }

    private void UpdateUndoRedoButtons()
    {
        UndoBtn.IsEnabled = _undoStack.CanUndo(_activeFilePath);
        RedoBtn.IsEnabled = _undoStack.CanRedo(_activeFilePath);
    }

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_activeFilePath == null) return;
        var prev = _undoStack.Undo(_activeFilePath, CodeEditor.Text);
        if (prev == null) return;
        CodeEditor.Text = prev;
        UpdateUndoRedoButtons();
        ParseAndRefreshActivePreview(prev);
        PersistActiveFile($"Deshecho y guardado en {Path.GetFileName(_activeFilePath)}", notifyTf2: true);
    }

    private void Redo_Click(object sender, RoutedEventArgs e)
    {
        if (_activeFilePath == null) return;
        var next = _undoStack.Redo(_activeFilePath, CodeEditor.Text);
        if (next == null) return;
        CodeEditor.Text = next;
        UpdateUndoRedoButtons();
        ParseAndRefreshActivePreview(next);
        PersistActiveFile($"Rehecho y guardado en {Path.GetFileName(_activeFilePath)}", notifyTf2: true);
    }

    private void ExportZip_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot) || !Directory.Exists(_activeProjectRoot)) return;
        var hudName = Path.GetFileName(_activeProjectRoot.TrimEnd('\\', '/'));
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Exportar HUD completo en .ZIP para tf/custom",
            FileName = $"{hudName}.zip",
            Filter = "Archivo ZIP (*.zip)|*.zip"
        };
        if (dialog.ShowDialog() == true)
            ExportProjectZipToPath(dialog.FileName, showModal: true);
    }

    private (bool Success, string Message) ExportProjectZipToPath(string zipPath, bool showModal)
    {
        if (string.IsNullOrEmpty(_activeProjectRoot) || !Directory.Exists(_activeProjectRoot))
            return (false, "Sin proyecto activo.");
        var (ok, _, msg) = HudExporter.ExportToZip(_activeProjectRoot, zipPath);
        AppendNetConLog(msg);
        if (showModal)
            MessageBox.Show(msg, "Exportar HUD (.ZIP)", MessageBoxButton.OK, MessageBoxImage.Information);
        else
            ShowToast(msg, ok ? ToastKind.Success : ToastKind.Warning);
        return (ok, msg);
    }

    private void ViewDiff_Click(object sender, RoutedEventArgs e)
    {
        if (_activeRelativePath == null || _activeFilePath == null) return;
        var baseFile = Path.Combine(_baseTemplateRoot, _activeRelativePath.Replace('/', Path.DirectorySeparatorChar));
        var baseText = File.Exists(baseFile) ? File.ReadAllText(baseFile) : string.Empty;
        var win = new DiffPreviewWindow(_activeRelativePath, baseText, CodeEditor.Text) { Owner = this };
        win.ShowDialog();
    }

    private void AppendNetConLog(string text)
    {
        NetConLogBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {text}{Environment.NewLine}");
        NetConLogBox.ScrollToEnd();
    }

    public async Task CaptureGuideScreenshotsAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        await WaitForUiRenderAsync();

        // Ensure a sample working copy exists for rendering the project workspace shots
        var sampleProject = Path.Combine(_ideRoot, "projects", "mi-tf2hud");
        if (!Directory.Exists(sampleProject) && Directory.Exists(_baseTemplateRoot))
            _projectManager?.CreateNewHudProject(_baseTemplateRoot, sampleProject, "mi-tf2hud", HudEditorMode.BasicVisual);

        // 5 & 6 belong to Tf2HudIde.Launcher (--render-guide-hub); render IDE workspace screens directly
        EnterIdeWorkspace();
        var activeSample = Directory.Exists(sampleProject) ? sampleProject : _baseTemplateRoot;
        LoadProject(activeSample, HudEditorMode.BasicVisual);

        // 7. Basic Visual Mode (Todo el HUD + Mock por defecto + Nombres Humanos + Toast)
        if (Directory.Exists(_baseTemplateRoot))
        {
            _activeProjectRoot = _baseTemplateRoot;
            Wireframe.LoadProjectAssets(_baseTemplateRoot);
        }
        ShowCompositeHud();
        var compBoxes = VguiLayoutSolver.SolveCompositeHud(_activeProjectRoot, _aspectRatio, _minmode);
        var healthPick = compBoxes.FirstOrDefault(b => b.SectionKey.Equals("PlayerStatusHealthValue", StringComparison.OrdinalIgnoreCase))
                         ?? compBoxes.FirstOrDefault(b => b.SectionKey.Equals("G_PlayerStatusHealthValue", StringComparison.OrdinalIgnoreCase))
                         ?? compBoxes.FirstOrDefault(b => b.Visible && b.Width > 20 && b.Width < 500);
        if (healthPick != null)
        {
            Wireframe.SelectedKey = healthPick.SectionKey;
            Wireframe_BoxSelected(this, healthPick);
        }
        ShowToast("Posición guardada en hudplayerhealth.res", ToastKind.Success);
        await WaitForUiRenderAsync();
        UpdateCanvasFloatingBar();
        await WaitForUiRenderAsync();
        SaveVisualPng(Path.Combine(outDir, "07-modo-basico-visual.png"));
        HideToast();

        // 1. Advanced Mode Dark Theme + Split + Inspector on sample project
        MenuMockInGame.IsChecked = false;
        _activeProjectRoot = activeSample;
        Wireframe.LoadProjectAssets(activeSample);
        RefreshSchemeAndFiles();
        ApplyEditorMode(HudEditorMode.AdvancedCode, persist: false);
        var healthPath = Path.Combine(_activeProjectRoot, "resource", "ui", "hudplayerhealth.res");
        if (File.Exists(healthPath)) OpenFile(healthPath);
        BottomTabs.SelectedIndex = 0;
        SelectSampleBox();
        await WaitForUiRenderAsync();
        SaveVisualPng(Path.Combine(outDir, "01-ide-tema-oscuro-split.png"));

        // 2. Light Theme + Tokens Rápidos ToonHUD + hudplayerhealth.res
        ApplyTheme(false);
        SelectSidebar("Tokens");
        BuildQuickTokensPanel();
        await WaitForUiRenderAsync();
        SaveVisualPng(Path.Combine(outDir, "02-ide-tema-claro-tokens.png"));

        // 3. Dark Theme + Guía ToonHUD + Animaciones Timeline
        ApplyTheme(true);
        SelectSidebar("Guide");
        var animPath = Path.Combine(_activeProjectRoot, "scripts", "toonhudanimations.txt");
        if (File.Exists(animPath))
            OpenFile(animPath);
        await WaitForUiRenderAsync();
        SaveVisualPng(Path.Combine(outDir, "03-ide-guia-toonhud-timeline.png"));

        // 4. Dark Theme + TF2 Deploy + NetCon Console + hudammoweapons.res
        SelectSidebar("Deploy");
        BottomTabs.SelectedIndex = 1;
        AppendNetConLog("Listo para conectar a TF2 en 127.0.0.1:2121 (-netconport 2121)");
        var ammoPath = Path.Combine(_activeProjectRoot, "resource", "ui", "hudammoweapons.res");
        if (File.Exists(ammoPath))
            OpenFile(ammoPath);
        await WaitForUiRenderAsync();
        SaveVisualPng(Path.Combine(outDir, "04-ide-deploy-tf2-netcon.png"));

        // 8. In-app User Guides Hub (below lightning icon, displaying freshly rendered Start Hub screenshot)
        UserGuidesPanel.Initialize(_ideRoot);
        UserGuidesPanel.SelectTutorial("new-hud");
        SelectSidebar("UserGuides");
        await WaitForUiRenderAsync();
        SaveVisualPng(Path.Combine(outDir, "08-guias-de-usuario.png"));

        // 9. VS Code-style AI Chat (BYOK) docked on the right in Basic Visual Mode
        if (Directory.Exists(_baseTemplateRoot))
        {
            _activeProjectRoot = _baseTemplateRoot;
            Wireframe.LoadProjectAssets(_baseTemplateRoot);
        }
        ApplyEditorMode(HudEditorMode.BasicVisual, persist: false);
        ShowCompositeHud();
        Wireframe.ShowCenterCrosshair = true;
        CenterCrosshairToggle.IsChecked = true;
        SetAiChatVisible(true);
        AiChatPanel.AddShowcaseSampleConversation();
        await WaitForUiRenderAsync();
        SaveVisualPng(Path.Combine(outDir, "09-chat-ia-vscode.png"));
        SetAiChatVisible(false);

        // 10. Clean 1:1 HUD Capture without IDE chrome (pl_upward + TVM + Center Crosshair)
        AllHudZone_Click(ZoneAllBtn, new RoutedEventArgs());
        Wireframe.BackdropMode = Controls.CanvasBackdropMode.MapUpward;
        Wireframe.ShowCenterCrosshair = true;
        Wireframe.ShowTvmPreview = true;
        await WaitForUiRenderAsync();
        ExportCleanHudPngToPath(Path.Combine(outDir, "10-hud-puro-1a1.png"), showToast: false);

        Wireframe.ShowTvmPreview = false;
        Wireframe.BackdropMode = Controls.CanvasBackdropMode.Grid;
        Wireframe.ShowCenterCrosshair = false;
        CenterCrosshairToggle.IsChecked = false;

        // 11. Interactive 3D Character Mod Studio
        var sampleModDir = Path.Combine(Path.GetTempPath(), "tf2ide_guide_3d_" + Guid.NewGuid().ToString("N")[..6]);
        try
        {
            _projectManager?.CreateNewModelModProject(sampleModDir, "ScoutWorkshopMod", Tf2ClassTarget.Scout);
            LoadProject(sampleModDir);
            await WaitForUiRenderAsync();
            SaveVisualPng(Path.Combine(outDir, "11-mod-studio-3d.png"));
            ModelStudio3DView.Visibility = Visibility.Collapsed;
        }
        finally
        {
            _projectManager?.RemoveFromRecent(sampleModDir);
            if (Directory.Exists(sampleModDir))
                Directory.Delete(sampleModDir, true);
        }
    }

    private void SelectSampleBox()
    {
        if (_activeVdfDoc == null) return;
        var boxes = VguiLayoutSolver.SolveDocument(_activeProjectRoot, _activeVdfDoc, _aspectRatio, _minmode);
        var pick = boxes.FirstOrDefault(b => b.Visible && b.Width > 20 && b.Width < 500) ?? boxes.FirstOrDefault();
        if (pick != null)
        {
            Wireframe.SelectedKey = pick.SectionKey;
            Wireframe_BoxSelected(this, pick);
        }
    }

    private async Task WaitForUiRenderAsync()
    {
        UpdateLayout();
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
        await Task.Delay(180);
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private void SaveVisualPng(string filePath)
    {
        if (Content is not FrameworkElement root) return;
        int w = Math.Max(1, (int)Math.Round(root.ActualWidth > 0 ? root.ActualWidth : 1480));
        int h = Math.Max(1, (int)Math.Round(root.ActualHeight > 0 ? root.ActualHeight : 900));

        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(root);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(filePath);
        encoder.Save(fs);
    }

    protected override void OnClosed(EventArgs e)
    {
        _animWindow?.Close();
        _toastTimer.Stop();
        _wavPlayer.Stop();
        _wavPlayer.Close();
        _netCon.Dispose();
        base.OnClosed(e);
    }
}
