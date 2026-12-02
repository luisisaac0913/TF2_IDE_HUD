using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using Tf2HudIde.Core.Assets;
using Tf2HudIde.Core.Bridge;
using Tf2HudIde.Core.Models3D;

namespace Tf2HudIde.App.Controls;

public partial class ModelPreview3DControl : UserControl
{
    private string _projectRoot = string.Empty;
    private string _tf2Dir = string.Empty;
    private LoadedSourceModel? _loadedModel;
    private double _yawDeg = 25;
    private double _pitchDeg = 12;
    private double _distance = 90;
    private Point3D _targetCenter = new(0, 0, 0);
    private bool _orbiting;
    private Point _lastMouse;

    public event EventHandler<string>? StatusToastRequested;

    public ModelPreview3DControl()
    {
        InitializeComponent();
        TargetClassCombo.ItemsSource = Enum.GetValues<Tf2ClassTarget>();
        TargetClassCombo.SelectedItem = Tf2ClassTarget.Scout;
        UpdateCameraTransform();
    }

    public void LoadModProject(string projectRoot, string tf2Dir)
    {
        _projectRoot = projectRoot;
        _tf2Dir = tf2Dir;
        var manifest = Tf2ClassModelPackager.LoadManifest(projectRoot);
        ModTitleText.Text = manifest?.ModName ?? Path.GetFileName(projectRoot);
        TargetClassCombo.SelectedItem = manifest?.TargetClass ?? Tf2ClassTarget.Scout;
        IncludeHwmCheck.IsChecked = manifest?.ReplaceHwmHighPoly ?? true;

        var mdlPath = !string.IsNullOrWhiteSpace(manifest?.PrimaryModelRelativePath)
            ? Path.Combine(projectRoot, manifest.PrimaryModelRelativePath.Replace('/', Path.DirectorySeparatorChar))
            : Directory.EnumerateFiles(projectRoot, "*.*", SearchOption.AllDirectories)
                .FirstOrDefault(p => p.EndsWith(".mdl", StringComparison.OrdinalIgnoreCase) ||
                                     p.EndsWith(".obj", StringComparison.OrdinalIgnoreCase));

        if (mdlPath != null && File.Exists(mdlPath))
            LoadModelFile(mdlPath);
        else
            RenderFallbackProxyCharacter();
    }

    public bool LoadModelFile(string filePath)
    {
        var loaded = SourceModelReader.LoadModel(filePath, _projectRoot);
        if (loaded == null || loaded.Vertices.Count == 0 || loaded.TriangleIndices.Count < 3)
        {
            RenderFallbackProxyCharacter();
            ModelStatsText.Text = $"Archivo cargado ({Path.GetFileName(filePath)}), pero sin geometría LOD0 legible; mostrando malla guía 3D.";
            return false;
        }

        _loadedModel = loaded;
        ModelStatsText.Text = $"{loaded.ModelName}\n{loaded.FormatSummary}\nTexturas detectadas: {loaded.TextureNames.Count}";

        if (loaded.MissingMaterialWarnings.Count > 0)
        {
            MissingTexCard.Visibility = Visibility.Visible;
            MissingTexText.Text = "Texturas faltantes en materials/: " + string.Join(", ", loaded.MissingMaterialWarnings.Take(5));
        }
        else
        {
            MissingTexCard.Visibility = Visibility.Collapsed;
        }

        BuildWpfMesh(loaded.Vertices, loaded.TriangleIndices, loaded.ResolvedMaterialFiles);
        ViewportOverlayLabel.Text = $"{loaded.ModelName} · {loaded.Vertices.Count} vértices · Arrastra para rotar";
        return true;
    }

    private void BuildWpfMesh(
        IReadOnlyList<ModelVertex3D> verts,
        IReadOnlyList<int> indices,
        IReadOnlyList<string> resolvedTextures)
    {
        MeshRootGroup.Children.Clear();

        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
        foreach (var v in verts)
        {
            minX = Math.Min(minX, v.X); minY = Math.Min(minY, v.Y); minZ = Math.Min(minZ, v.Z);
            maxX = Math.Max(maxX, v.X); maxY = Math.Max(maxY, v.Y); maxZ = Math.Max(maxZ, v.Z);
        }

        double cx = (minX + maxX) / 2.0;
        double cy = (minY + maxY) / 2.0;
        double cz = (minZ + maxZ) / 2.0;
        double span = Math.Max(1e-3, Math.Max(maxX - minX, Math.Max(maxY - minY, maxZ - minZ)));
        double scale = 55.0 / span;

        var mesh = new MeshGeometry3D();
        foreach (var v in verts)
        {
            mesh.Positions.Add(new Point3D((v.X - cx) * scale, (v.Y - cy) * scale, (v.Z - cz) * scale));
            mesh.Normals.Add(new Vector3D(v.Nx, v.Ny, v.Nz));
            mesh.TextureCoordinates.Add(new Point(v.U, v.V));
        }
        foreach (int idx in indices)
            mesh.TriangleIndices.Add(idx);

        Material mat = ResolveDisplayMaterial(resolvedTextures);
        var model = new GeometryModel3D(mesh, mat) { BackMaterial = mat };
        MeshRootGroup.Children.Add(model);

        _targetCenter = new Point3D(0, 0, 0);
        _distance = 128;
        UpdateCameraTransform();
    }

    private void RenderFallbackProxyCharacter()
    {
        MeshRootGroup.Children.Clear();
        bool isRed = TeamRed3DRadio.IsChecked == true;
        var teamColor = isRed ? Color.FromRgb(188, 60, 52) : Color.FromRgb(70, 122, 174);
        var skinColor = Color.FromRgb(235, 188, 152);
        var pantsColor = Color.FromRgb(56, 62, 72);
        var padColor = Color.FromRgb(38, 48, 58);

        void AddLitPart(double cx, double cy, double cz, double hx, double hy, double hz, Color color)
        {
            var mesh = new MeshGeometry3D();
            void AddFace(Point3D p0, Point3D p1, Point3D p2, Point3D p3, Vector3D n)
            {
                int b = mesh.Positions.Count;
                mesh.Positions.Add(p0); mesh.Positions.Add(p1); mesh.Positions.Add(p2); mesh.Positions.Add(p3);
                for (int i = 0; i < 4; i++) mesh.Normals.Add(n);
                mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(b + 1); mesh.TriangleIndices.Add(b + 2);
                mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(b + 2); mesh.TriangleIndices.Add(b + 3);
            }

            double x0 = cx - hx, x1 = cx + hx, y0 = cy - hy, y1 = cy + hy, z0 = cz - hz, z1 = cz + hz;
            AddFace(new(x0, y0, z1), new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1), new(0, 0, 1));
            AddFace(new(x1, y0, z0), new(x0, y0, z0), new(x0, y1, z0), new(x1, y1, z0), new(0, 0, -1));
            AddFace(new(x0, y0, z0), new(x0, y0, z1), new(x0, y1, z1), new(x0, y1, z0), new(-1, 0, 0));
            AddFace(new(x1, y0, z1), new(x1, y0, z0), new(x1, y1, z0), new(x1, y1, z1), new(1, 0, 0));
            AddFace(new(x0, y1, z1), new(x1, y1, z1), new(x1, y1, z0), new(x0, y1, z0), new(0, 1, 0));
            AddFace(new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), new(x0, y0, z1), new(0, -1, 0));

            var mat = new MaterialGroup
            {
                Children = { new DiffuseMaterial(new SolidColorBrush(color)), new SpecularMaterial(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), 24) }
            };
            MeshRootGroup.Children.Add(new GeometryModel3D(mesh, mat) { BackMaterial = mat });
        }

        AddLitPart(0, 21, 0, 5.5, 6.5, 5.5, skinColor);     // Head
        AddLitPart(0, 4, 0, 9.5, 11.5, 5.5, teamColor);    // Torso
        AddLitPart(-13.5, 5, 0, 3.5, 10.5, 3.8, teamColor);// Left Arm
        AddLitPart(13.5, 5, 0, 3.5, 10.5, 3.8, teamColor); // Right Arm
        AddLitPart(-4.8, -17.5, 0, 3.8, 10.5, 4.5, pantsColor); // Left Leg
        AddLitPart(4.8, -17.5, 0, 3.8, 10.5, 4.5, pantsColor);  // Right Leg
        AddLitPart(0, -28.8, 0, 26, 0.8, 26, padColor);    // Stage Pedestal

        _targetCenter = new Point3D(0, 0, 0);
        _distance = 128;
        UpdateCameraTransform();
    }

    private Material ResolveDisplayMaterial(IReadOnlyList<string> resolvedTextures)
    {
        foreach (var path in resolvedTextures)
        {
            if (path.EndsWith(".vtf", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
            {
                var vtf = VtfDecoder.DecodeFile(path);
                if (vtf != null)
                {
                    var wb = new WriteableBitmap(vtf.Width, vtf.Height, 96, 96, PixelFormats.Bgra32, null);
                    wb.WritePixels(new Int32Rect(0, 0, vtf.Width, vtf.Height), vtf.Bgra32Pixels, vtf.Width * 4, 0);
                    wb.Freeze();
                    return new DiffuseMaterial(new ImageBrush(wb));
                }
            }
        }

        bool isRed = TeamRed3DRadio.IsChecked == true;
        var brush = new SolidColorBrush(isRed ? Color.FromRgb(186, 62, 56) : Color.FromRgb(82, 128, 168));
        return new MaterialGroup
        {
            Children = { new DiffuseMaterial(brush), new SpecularMaterial(Brushes.White, 28) }
        };
    }

    private void UpdateCameraTransform()
    {
        double yawRad = _yawDeg * Math.PI / 180.0;
        double pitchRad = _pitchDeg * Math.PI / 180.0;
        double x = _targetCenter.X + _distance * Math.Cos(pitchRad) * Math.Sin(yawRad);
        double y = _targetCenter.Y + _distance * Math.Sin(pitchRad);
        double z = _targetCenter.Z + _distance * Math.Cos(pitchRad) * Math.Cos(yawRad);
        OrbitCamera.Position = new Point3D(x, y, z);
        OrbitCamera.LookDirection = new Vector3D(_targetCenter.X - x, _targetCenter.Y - y, _targetCenter.Z - z);
    }

    private void ImportModel_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_projectRoot)) return;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Selecciona modelo compilado (.mdl) o malla (.obj / .smd)",
            Filter = "Modelos TF2/3D (*.mdl;*.obj;*.smd)|*.mdl;*.obj;*.smd"
        };
        if (dlg.ShowDialog() != true) return;

        if (dlg.FileName.EndsWith(".mdl", StringComparison.OrdinalIgnoreCase))
        {
            var (ok, msg, copiedMdl) = Tf2ClassModelPackager.ImportCompiledModelPackage(_projectRoot, dlg.FileName);
            if (ok && copiedMdl != null) LoadModelFile(copiedMdl);
            StatusToastRequested?.Invoke(this, msg);
        }
        else
        {
            LoadModelFile(dlg.FileName);
            StatusToastRequested?.Invoke(this, $"Malla cargada en visor 3D: {Path.GetFileName(dlg.FileName)}");
        }
    }

    private void CompileQc_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_projectRoot)) return;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Selecciona archivo fuente .qc para compilar con studiomdl.exe",
            Filter = "Source QC (*.qc)|*.qc"
        };
        if (dlg.ShowDialog() != true) return;

        var tfDir = VpkArchiveReader.ResolveTf2Dir(_tf2Dir);
        var (ok, log, outMdl) = Tf2StudioMdlCompiler.CompileQc(tfDir, dlg.FileName, _projectRoot);
        if (ok && outMdl != null && File.Exists(outMdl))
        {
            var existing = Tf2ClassModelPackager.LoadManifest(_projectRoot);
            Tf2ClassModelPackager.SaveManifest(_projectRoot, new Tf2ModManifest(
                existing?.ModName ?? Path.GetFileName(_projectRoot),
                existing?.TargetClass ?? Tf2ClassTarget.Scout,
                Path.GetRelativePath(_projectRoot, outMdl).Replace('\\', '/'),
                existing?.ReplaceHwmHighPoly ?? true,
                DateTime.UtcNow));
            LoadModelFile(outMdl);
        }
        StatusToastRequested?.Invoke(this, ok ? "Modelo .QC compilado con studiomdl.exe" : "Error compilando .QC (revisa ruta TF2)");
        if (!ok)
            MessageBox.Show(log, "studiomdl.exe", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void OpenHlmv_Click(object sender, RoutedEventArgs e)
    {
        var tfDir = VpkArchiveReader.ResolveTf2Dir(_tf2Dir);
        var hlmv = Tf2StudioMdlCompiler.LocateHlmv(tfDir);
        if (hlmv == null)
        {
            StatusToastRequested?.Invoke(this, "No se encontró hlmv.exe en la carpeta bin/ de TF2.");
            return;
        }
        var args = _loadedModel?.SourceFilePath.EndsWith(".mdl", StringComparison.OrdinalIgnoreCase) == true
            ? $"-game \"{tfDir}\" \"{_loadedModel.SourceFilePath}\""
            : $"-game \"{tfDir}\"";
        Process.Start(new ProcessStartInfo { FileName = hlmv, Arguments = args, UseShellExecute = true });
    }

    private void BuildDeployVpk_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_projectRoot)) return;
        var targetCls = TargetClassCombo.SelectedItem is Tf2ClassTarget c ? c : Tf2ClassTarget.Scout;
        var customDir = Directory.Exists(Tf2CustomDeployer.DefaultTf2CustomPath)
            ? Tf2CustomDeployer.DefaultTf2CustomPath
            : _projectRoot;
        var outVpk = Path.Combine(customDir, $"{Path.GetFileName(_projectRoot)}_{targetCls.ToString().ToLowerInvariant()}.vpk");
        var (ok, msg, _) = Tf2ClassModelPackager.BuildAndDeployClassReplacementVpk(
            _projectRoot,
            targetCls,
            outVpk,
            IncludeHwmCheck.IsChecked == true);
        DeployVpkStatusText.Text = msg;
        StatusToastRequested?.Invoke(this, ok ? $"VPK instalado para {targetCls}" : msg);
    }

    private void Team3D_Click(object sender, RoutedEventArgs e)
    {
        if (_loadedModel != null)
            BuildWpfMesh(_loadedModel.Vertices, _loadedModel.TriangleIndices, _loadedModel.ResolvedMaterialFiles);
        else
            RenderFallbackProxyCharacter();
    }

    private void ResetCamera_Click(object sender, RoutedEventArgs e)
    {
        _yawDeg = 25;
        _pitchDeg = 12;
        _distance = 128;
        UpdateCameraTransform();
    }

    private void Viewport_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _orbiting = true;
        _lastMouse = e.GetPosition(this);
        ((UIElement)sender).CaptureMouse();
    }

    private void Viewport_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_orbiting) return;
        var pt = e.GetPosition(this);
        _yawDeg -= (pt.X - _lastMouse.X) * 0.55;
        _pitchDeg = Math.Clamp(_pitchDeg + (pt.Y - _lastMouse.Y) * 0.45, -80, 80);
        _lastMouse = pt;
        UpdateCameraTransform();
    }

    private void Viewport_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _orbiting = false;
        ((UIElement)sender).ReleaseMouseCapture();
    }

    private void Viewport_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        _distance = Math.Clamp(_distance * (e.Delta > 0 ? 0.90 : 1.11), 25, 280);
        UpdateCameraTransform();
    }
}
