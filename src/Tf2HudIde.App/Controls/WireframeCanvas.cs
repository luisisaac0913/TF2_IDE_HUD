using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Tf2HudIde.Core.Layout;
using Tf2HudIde.Core.Presets;
using Tf2HudIde.Core.Scheme;

namespace Tf2HudIde.App.Controls;

public enum CanvasBackdropMode
{
    Grid,
    BrightSky,
    DarkMap
}

public sealed class WireframeCanvas : FrameworkElement
{
    private List<SolvedControlBox> _boxes = [];
    private SchemeIndex? _scheme;
    private string _projectRoot = string.Empty;
    private double _aspectRatio = 16.0 / 9.0;
    private string? _selectedKey;
    private string? _hoveredKey;
    private bool _showHidden;
    private bool _mockInGame;
    private bool _snapEnabled = true;
    private bool _groupShadows = true;
    private bool _friendlyLabels;
    private HudMockState _mockState = HudMockState.Normal;
    private CanvasBackdropMode _backdropMode = CanvasBackdropMode.Grid;
    private bool _showCenterCrosshair;
    private string? _centerCrosshairImagePath;
    private double _centerCrosshairSize = 24;
    private HashSet<string> _warningKeys = new(StringComparer.OrdinalIgnoreCase);

    private readonly FontPreviewLoader _fontLoader = new();
    private readonly Dictionary<string, BitmapSource?> _vtfCache = new(StringComparer.OrdinalIgnoreCase);

    // Viewport transform cache
    private Rect _viewportRect;
    private double _scale = 1.0;

    // Drag / Resize / Snap state
    private enum DragMode { None, Move, Resize }
    private DragMode _dragMode = DragMode.None;
    private Point _dragStartMouse;
    private SolvedControlBox? _dragBox;
    private double _dragOrigX, _dragOrigY, _dragOrigW, _dragOrigH;
    private readonly List<(string SectionKey, string? SourceFile, double OrigX, double OrigY)> _dragGroupSiblings = [];
    private double? _snapLineX;
    private double? _snapLineY;

    public event EventHandler<SolvedControlBox?>? BoxSelected;
    public event EventHandler<(SolvedControlBox Box, double NewX, double NewY, double NewW, double NewH)>? BoxGeometryCommitted;

    public WireframeCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    public bool ShowHidden
    {
        get => _showHidden;
        set { _showHidden = value; InvalidateVisual(); }
    }

    public bool MockInGame
    {
        get => _mockInGame;
        set { _mockInGame = value; InvalidateVisual(); }
    }

    public bool SnapEnabled
    {
        get => _snapEnabled;
        set { _snapEnabled = value; InvalidateVisual(); }
    }

    public bool GroupShadows
    {
        get => _groupShadows;
        set { _groupShadows = value; InvalidateVisual(); }
    }

    public bool FriendlyLabels
    {
        get => _friendlyLabels;
        set { _friendlyLabels = value; InvalidateVisual(); }
    }

    public HudMockState MockState
    {
        get => _mockState;
        set { _mockState = value; InvalidateVisual(); }
    }

    public CanvasBackdropMode BackdropMode
    {
        get => _backdropMode;
        set { _backdropMode = value; InvalidateVisual(); }
    }

    public bool ShowCenterCrosshair
    {
        get => _showCenterCrosshair;
        set { _showCenterCrosshair = value; InvalidateVisual(); }
    }

    public string? CenterCrosshairImagePath
    {
        get => _centerCrosshairImagePath;
        set { _centerCrosshairImagePath = value; InvalidateVisual(); }
    }

    public double CenterCrosshairSize
    {
        get => _centerCrosshairSize;
        set { _centerCrosshairSize = Math.Clamp(value, 8, 96); InvalidateVisual(); }
    }

    public string? SelectedKey
    {
        get => _selectedKey;
        set { _selectedKey = value; InvalidateVisual(); }
    }

    public void LoadProjectAssets(string projectRoot)
    {
        _projectRoot = projectRoot;
        _vtfCache.Clear();
        _fontLoader.LoadFromProject(projectRoot);
    }

    public void SetScene(List<SolvedControlBox> boxes, SchemeIndex? scheme, double aspectRatio)
    {
        _boxes = boxes;
        _scheme = scheme;
        _aspectRatio = aspectRatio;
        _warningKeys = VguiLayoutSolver.DetectOverlapsAndOutOfBounds(
            boxes,
            VguiLayoutSolver.GetVirtualWidth(aspectRatio),
            VguiLayoutSolver.VirtualHeight);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 10 || h <= 10) return;

        var bgBrush = TryFindResource("BgCanvasBrush") as Brush ?? Brushes.Black;
        var gridBrush = TryFindResource("CanvasGridBrush") as Brush ?? Brushes.DimGray;
        var borderStrong = TryFindResource("BorderBrushStrong") as Brush ?? Brushes.Gray;
        var blueBrush = TryFindResource("DuoBlueBrush") as Brush ?? Brushes.DeepSkyBlue;
        var purpleBrush = TryFindResource("DuoPurpleBrush") as Brush ?? Brushes.MediumPurple;
        var greenBrush = TryFindResource("DuoGreenBrush") as Brush ?? Brushes.LimeGreen;
        var yellowBrush = TryFindResource("DuoYellowBrush") as Brush ?? Brushes.Gold;
        var textPrimary = TryFindResource("TextPrimaryBrush") as Brush ?? Brushes.White;
        var textMuted = TryFindResource("TextMutedBrush") as Brush ?? Brushes.Gray;

        dc.DrawRectangle(bgBrush, null, new Rect(0, 0, w, h));

        double vw = VguiLayoutSolver.GetVirtualWidth(_aspectRatio);
        double vh = VguiLayoutSolver.VirtualHeight;

        double pad = 28;
        double availW = Math.Max(40, w - pad * 2);
        double availH = Math.Max(40, h - pad * 2);
        _scale = Math.Min(availW / vw, availH / vh);

        double drawW = vw * _scale;
        double drawH = vh * _scale;
        double vx = (w - drawW) / 2.0;
        double vy = (h - drawH) / 2.0;
        _viewportRect = new Rect(vx, vy, drawW, drawH);

        Brush frameFill = _backdropMode switch
        {
            CanvasBackdropMode.BrightSky => new LinearGradientBrush(
                Color.FromRgb(126, 188, 232),
                Color.FromRgb(210, 198, 174),
                90),
            CanvasBackdropMode.DarkMap => new LinearGradientBrush(
                Color.FromRgb(22, 26, 34),
                Color.FromRgb(42, 34, 30),
                90),
            _ => new SolidColorBrush(Color.FromArgb(24, 28, 176, 246))
        };
        dc.DrawRoundedRectangle(frameFill, new Pen(borderStrong, 2), _viewportRect, 8, 8);

        if (_backdropMode != CanvasBackdropMode.Grid)
        {
            var groundBrush = _backdropMode == CanvasBackdropMode.BrightSky
                ? new SolidColorBrush(Color.FromArgb(140, 148, 128, 102))
                : new SolidColorBrush(Color.FromArgb(140, 16, 18, 24));
            var horizonRect = new Rect(vx, vy + drawH * 0.56, drawW, drawH * 0.44);
            dc.DrawRoundedRectangle(groundBrush, null, horizonRect, 0, 0);
        }

        var gridPen = new Pen(gridBrush, 0.7);
        for (double gx = 24; gx < vw; gx += 24)
        {
            double sx = vx + gx * _scale;
            dc.DrawLine(gridPen, new Point(sx, vy), new Point(sx, vy + drawH));
        }
        for (double gy = 24; gy < vh; gy += 24)
        {
            double sy = vy + gy * _scale;
            dc.DrawLine(gridPen, new Point(vx, sy), new Point(vx + drawW, sy));
        }

        var centerPen = new Pen(blueBrush, 1) { DashStyle = DashStyles.Dash };
        dc.DrawLine(centerPen, new Point(vx + drawW / 2.0, vy), new Point(vx + drawW / 2.0, vy + drawH));
        dc.DrawLine(centerPen, new Point(vx, vy + drawH / 2.0), new Point(vx + drawW, vy + drawH / 2.0));

        var flatLookup = new Dictionary<string, SolvedControlBox>(StringComparer.OrdinalIgnoreCase);
        FlattenLookup(_boxes, flatLookup);

        dc.PushClip(new RectangleGeometry(_viewportRect));
        DrawBoxList(dc, _boxes, 0, 0, flatLookup, blueBrush, purpleBrush, greenBrush, yellowBrush, textPrimary, textMuted);

        // Magnetic Snap Guides during drag
        if (_snapLineX.HasValue)
        {
            double sx = vx + _snapLineX.Value * _scale;
            dc.DrawLine(new Pen(purpleBrush, 1.5) { DashStyle = DashStyles.Dash }, new Point(sx, vy), new Point(sx, vy + drawH));
        }
        if (_snapLineY.HasValue)
        {
            double sy = vy + _snapLineY.Value * _scale;
            dc.DrawLine(new Pen(purpleBrush, 1.5) { DashStyle = DashStyles.Dash }, new Point(vx, sy), new Point(vx + drawW, sy));
        }

        // Optional Center Crosshair overlay preview
        if (_showCenterCrosshair && !string.IsNullOrWhiteSpace(_centerCrosshairImagePath))
        {
            var xhairBmp = ResolveVtfBitmap(_centerCrosshairImagePath);
            if (xhairBmp != null)
            {
                double cs = _centerCrosshairSize * _scale;
                var cxRect = new Rect(vx + drawW / 2.0 - cs / 2.0, vy + drawH / 2.0 - cs / 2.0, cs, cs);
                dc.DrawImage(xhairBmp, cxRect);
            }
        }
        dc.Pop();

        var stateTag = _mockInGame && _mockState != HudMockState.Normal
            ? _mockState switch
            {
                HudMockState.LowHealth => " · Vida Crítica",
                HudMockState.Overheal => " · Overheal",
                HudMockState.UberReady => " · Über 100%",
                _ => string.Empty
            }
            : string.Empty;
        var modeTag = _mockInGame ? $" · Mock In-Game{stateTag}" : string.Empty;
        var warnTag = _warningKeys.Count > 0 ? $" · {_warningKeys.Count} solape/borde" : string.Empty;
        var ratioLabel = $"{(int)Math.Round(vw)}x480 (TF2 Virtual{modeTag}{warnTag})";
        var ft = CreateText(ratioLabel, 11, textMuted, FontWeights.SemiBold);
        dc.DrawText(ft, new Point(vx + 6, vy - 18));
    }

    private void DrawBoxList(
        DrawingContext dc,
        IReadOnlyList<SolvedControlBox> list,
        double parentX,
        double parentY,
        Dictionary<string, SolvedControlBox> flatLookup,
        Brush blue,
        Brush purple,
        Brush green,
        Brush yellow,
        Brush textPrimary,
        Brush textMuted)
    {
        foreach (var box in list)
        {
            bool isOffscreen = box.X < -500 || box.Y < -500 || box.X > 2000 || box.Y > 1500;
            if (!_showHidden && (!box.Visible || box.Alpha == 0 || isOffscreen))
                continue;

            double absX = parentX + box.X;
            double absY = parentY + box.Y;
            var rect = new Rect(
                _viewportRect.X + absX * _scale,
                _viewportRect.Y + absY * _scale,
                Math.Max(4, box.Width * _scale),
                Math.Max(4, box.Height * _scale));

            bool isSelected = string.Equals(box.SectionKey, _selectedKey, StringComparison.OrdinalIgnoreCase);
            bool isHovered = string.Equals(box.SectionKey, _hoveredKey, StringComparison.OrdinalIgnoreCase);

            bool isFullScreenContainer = box.Width >= _viewportRect.Width / _scale * 0.92 &&
                                         box.Height >= 440 &&
                                         string.IsNullOrWhiteSpace(box.FillColorRaw) &&
                                         string.IsNullOrWhiteSpace(box.BgColorRaw);

            Color baseColor = ResolvePreviewColor(box, blue);
            byte fillAlpha = isFullScreenContainer
                ? (byte)6
                : box.Visible ? (byte)Math.Clamp((int)(baseColor.A * 0.25), 25, 110) : (byte)18;
            var fill = new SolidColorBrush(Color.FromArgb(fillAlpha, baseColor.R, baseColor.G, baseColor.B));

            bool hasOverlapWarn = _warningKeys.Contains(box.SectionKey);
            Brush strokeBrush = isSelected ? yellow :
                hasOverlapWarn ? (TryFindResource("DuoOrangeBrush") as Brush ?? Brushes.DarkOrange) :
                isHovered ? blue :
                box.IsInheritedFromBase ? purple :
                box.Visible ? new SolidColorBrush(Color.FromArgb(isFullScreenContainer ? (byte)90 : (byte)200, baseColor.R, baseColor.G, baseColor.B)) : textMuted;

            var pen = new Pen(strokeBrush, isSelected ? 2.4 : hasOverlapWarn ? 2.0 : isFullScreenContainer ? 0.9 : 1.2);
            if (!box.Visible || isFullScreenContainer) pen.DashStyle = DashStyles.Dot;

            dc.DrawRoundedRectangle(fill, pen, rect, 3, 3);

            // Render VTF thumbnail when available
            if (!string.IsNullOrWhiteSpace(box.ImagePath))
            {
                var vtfBmp = ResolveVtfBitmap(box.ImagePath);
                if (vtfBmp != null)
                    dc.DrawImage(vtfBmp, rect);
            }

            if (!string.IsNullOrWhiteSpace(box.PinToSibling) && flatLookup.TryGetValue(box.PinToSibling, out var sib))
            {
                var p1 = new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
                var p2 = new Point(_viewportRect.X + (sib.X + sib.Width / 2) * _scale, _viewportRect.Y + (sib.Y + sib.Height / 2) * _scale);
                var pinPen = new Pen(purple, 1.1) { DashStyle = DashStyles.DashDot };
                dc.DrawLine(pinPen, p1, p2);
            }

            if (rect.Width > 18 && rect.Height > 12)
            {
                bool skipDuplicateCompanionText = _groupShadows && HudControlGrouping.IsShadowOrBgKey(box.SectionKey);
                if (!skipDuplicateCompanionText && _mockInGame && !isFullScreenContainer &&
                    (box.ControlName.Contains("Label", StringComparison.OrdinalIgnoreCase) ||
                     box.SectionKey.Equals("HudDeathNotice", StringComparison.OrdinalIgnoreCase) ||
                     !string.IsNullOrWhiteSpace(box.LabelText)))
                {
                    DrawMockText(dc, box, rect, textPrimary);
                }
                else if (!skipDuplicateCompanionText)
                {
                    string title = _friendlyLabels
                        ? HudControlGrouping.GetFriendlyName(box.SectionKey, box.FieldName)
                        : (!string.IsNullOrWhiteSpace(box.LabelText) && !box.LabelText.StartsWith('%')
                            ? $"{box.FieldName} \"{box.LabelText}\""
                            : box.FieldName);
                    var labelFt = CreateText(title, Math.Clamp(rect.Height * 0.35, 9, 12.5), textPrimary,
                        isSelected ? FontWeights.Bold : FontWeights.Medium);
                    labelFt.MaxTextWidth = Math.Max(10, rect.Width - 6);
                    labelFt.MaxLineCount = 1;
                    labelFt.Trimming = TextTrimming.CharacterEllipsis;
                    dc.DrawText(labelFt, new Point(rect.X + 4, rect.Y + 2));
                }
            }

            if (isSelected)
            {
                var handle = new Rect(rect.Right - 6, rect.Bottom - 6, 10, 10);
                dc.DrawRoundedRectangle(yellow, new Pen(Brushes.Black, 1), handle, 3, 3);
            }

            if (box.Children.Count > 0)
                DrawBoxList(dc, box.Children, absX, absY, flatLookup, blue, purple, green, yellow, textPrimary, textMuted);
        }
    }

    private void DrawMockText(DrawingContext dc, SolvedControlBox box, Rect rect, Brush fallbackText)
    {
        var text = FontPreviewLoader.GetMockDisplayText(box, _mockState);
        Brush fg = fallbackText;
        string? rawColor = ResolveStateTokenColor(box);
        if (!string.IsNullOrWhiteSpace(rawColor))
        {
            if (SchemeIndexer.TryParseRgba(rawColor, out byte r, out byte g, out byte b, out byte a))
                fg = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            else if (_scheme != null && _scheme.Colors.TryGetValue(rawColor.Trim(), out var def))
                fg = new SolidColorBrush(Color.FromArgb(def.A, def.R, def.G, def.B));
        }

        var family = new FontFamily("Segoe UI Variable Text, Segoe UI");
        double fontPx = Math.Clamp(rect.Height * 0.55, 10, 42);
        var weight = FontWeights.Bold;

        if (!string.IsNullOrWhiteSpace(box.FontName) && _scheme != null && _scheme.Fonts.TryGetValue(box.FontName.Trim(), out var fdef))
        {
            family = _fontLoader.ResolveFontFamily(fdef.FontFamily);
            if (double.TryParse(fdef.Tall, NumberStyles.Float, CultureInfo.InvariantCulture, out double tall))
                fontPx = Math.Clamp(tall * _scale * 0.85, 9, 64);
            if (int.TryParse(fdef.Weight, out int wNum) && wNum >= 600)
                weight = FontWeights.ExtraBold;
        }

        var typeface = new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, fontPx, fg, dpi);

        // Scale down mock numbers/labels cleanly so "100%" or "24" doesn't truncate to "10..."
        double maxFitW = Math.Max(12, rect.Width - 6);
        if (ft.Width > maxFitW && fontPx > 9)
        {
            double shrunkPx = Math.Clamp(fontPx * (maxFitW / ft.Width), 8.5, fontPx);
            ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, shrunkPx, fg, dpi);
        }

        ft.MaxTextWidth = maxFitW;
        ft.MaxLineCount = 1;
        ft.Trimming = TextTrimming.CharacterEllipsis;
        double y = rect.Y + Math.Max(0, (rect.Height - ft.Height) / 2.0);
        dc.DrawText(ft, new Point(rect.X + 4, y));
    }

    private string? ResolveStateTokenColor(SolvedControlBox box)
    {
        var key = box.FieldName;
        if (_mockState == HudMockState.LowHealth)
        {
            if (key.Contains("HealthValue", StringComparison.OrdinalIgnoreCase))
                return "G_LowHealthValue";
            if (key.Contains("Ammo", StringComparison.OrdinalIgnoreCase))
                return "G_LowAmmo";
        }
        else if (_mockState == HudMockState.Overheal && key.Contains("HealthValue", StringComparison.OrdinalIgnoreCase))
        {
            return "G_Overheal";
        }
        else if (_mockState == HudMockState.UberReady && key.Contains("ChargeLabel", StringComparison.OrdinalIgnoreCase))
        {
            return "G_Heal";
        }
        return box.FgColorRaw;
    }

    private BitmapSource? ResolveVtfBitmap(string imagePath)
    {
        if (string.IsNullOrEmpty(_projectRoot)) return null;
        if (_vtfCache.TryGetValue(imagePath, out var cached)) return cached;

        var norm = imagePath.Replace('\\', '/').TrimStart('/');
        if (!norm.EndsWith(".vtf", StringComparison.OrdinalIgnoreCase)) norm += ".vtf";

        var candidate1 = Path.Combine(_projectRoot, "materials", "vgui", norm.Replace('/', Path.DirectorySeparatorChar));
        var candidate2 = Path.Combine(_projectRoot, "materials", norm.Replace('/', Path.DirectorySeparatorChar));
        var target = File.Exists(candidate1) ? candidate1 : File.Exists(candidate2) ? candidate2 : null;

        var bmp = target != null ? CrosshairPickerControl.DecodeToBitmap(target) : null;
        _vtfCache[imagePath] = bmp;
        return bmp;
    }

    private Color ResolvePreviewColor(SolvedControlBox box, Brush fallbackBrush)
    {
        var raw = box.FillColorRaw ?? box.BgColorRaw ?? box.FgColorRaw;
        if (!string.IsNullOrWhiteSpace(raw))
        {
            if (SchemeIndexer.TryParseRgba(raw, out byte r, out byte g, out byte b, out byte a))
                return Color.FromArgb(a, r, g, b);
            if (_scheme != null && _scheme.Colors.TryGetValue(raw.Trim(), out var def))
                return Color.FromArgb(def.A, def.R, def.G, def.B);
        }

        if (box.ControlName.Contains("Label", StringComparison.OrdinalIgnoreCase))
            return Color.FromRgb(28, 176, 246);
        if (box.ControlName.Contains("Image", StringComparison.OrdinalIgnoreCase))
            return Color.FromRgb(88, 204, 2);
        if (box.ControlName.Contains("Button", StringComparison.OrdinalIgnoreCase))
            return Color.FromRgb(255, 150, 0);

        return fallbackBrush is SolidColorBrush sc ? sc.Color : Color.FromRgb(28, 176, 246);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var pt = e.GetPosition(this);

        if (_dragMode != DragMode.None && _dragBox != null && _scale > 0)
        {
            double dx = (pt.X - _dragStartMouse.X) / _scale;
            double dy = (pt.Y - _dragStartMouse.Y) / _scale;

            if (_dragMode == DragMode.Move)
            {
                var (nx, ny) = ApplyMagneticSnap(_dragBox.SectionKey, _dragOrigX + dx, _dragOrigY + dy, _dragOrigW, _dragOrigH);
                double moveDx = nx - _dragOrigX;
                double moveDy = ny - _dragOrigY;
                UpdateTempGeometry(_dragBox.SectionKey, nx, ny, _dragOrigW, _dragOrigH, _dragBox.SourceFilePath);
                foreach (var sib in _dragGroupSiblings)
                    UpdateTempPositionOnly(sib.SectionKey, sib.OrigX + moveDx, sib.OrigY + moveDy, sib.SourceFile);
            }
            else if (_dragMode == DragMode.Resize)
            {
                _snapLineX = _snapLineY = null;
                UpdateTempGeometry(_dragBox.SectionKey, _dragOrigX, _dragOrigY, Math.Max(4, _dragOrigW + dx), Math.Max(4, _dragOrigH + dy));
            }
            return;
        }

        var hit = HitTestBox(pt, out _);
        var key = hit?.SectionKey;
        if (!string.Equals(key, _hoveredKey, StringComparison.OrdinalIgnoreCase))
        {
            _hoveredKey = key;
            Cursor = hit != null ? Cursors.Hand : Cursors.Arrow;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        var pt = e.GetPosition(this);
        var hit = HitTestBox(pt, out bool onResizeHandle);
        _selectedKey = hit?.SectionKey;
        BoxSelected?.Invoke(this, hit);

        if (hit != null)
        {
            _dragBox = hit;
            _dragStartMouse = pt;
            _dragOrigX = hit.X;
            _dragOrigY = hit.Y;
            _dragOrigW = hit.Width;
            _dragOrigH = hit.Height;
            _dragMode = onResizeHandle ? DragMode.Resize : DragMode.Move;

            _dragGroupSiblings.Clear();
            if (_groupShadows && _dragMode == DragMode.Move)
            {
                foreach (var other in _boxes)
                {
                    if (string.Equals(other.SectionKey, hit.SectionKey, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.Equals(other.SourceFilePath ?? string.Empty, hit.SourceFilePath ?? string.Empty, StringComparison.OrdinalIgnoreCase)) continue;
                    if (IsSiblingLinkedInGroup(hit.SectionKey, other.SectionKey))
                        _dragGroupSiblings.Add((other.SectionKey, other.SourceFilePath, other.X, other.Y));
                }
            }

            CaptureMouse();
        }
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_dragMode != DragMode.None && _dragBox != null)
        {
            var pt = e.GetPosition(this);
            double dx = (pt.X - _dragStartMouse.X) / _scale;
            double dy = (pt.Y - _dragStartMouse.Y) / _scale;

            if (Math.Abs(dx) > 0.5 || Math.Abs(dy) > 0.5)
            {
                double nx = _dragOrigX + dx;
                double ny = _dragOrigY + dy;
                if (_dragMode == DragMode.Move)
                    (nx, ny) = ApplyMagneticSnap(_dragBox.SectionKey, nx, ny, _dragOrigW, _dragOrigH);
                else
                {
                    nx = _dragOrigX;
                    ny = _dragOrigY;
                }
                double nw = _dragMode == DragMode.Resize ? Math.Max(4, _dragOrigW + dx) : _dragOrigW;
                double nh = _dragMode == DragMode.Resize ? Math.Max(4, _dragOrigH + dy) : _dragOrigH;
                BoxGeometryCommitted?.Invoke(this, (_dragBox, nx, ny, nw, nh));
            }
        }
        _dragMode = DragMode.None;
        _dragBox = null;
        _snapLineX = _snapLineY = null;
        ReleaseMouseCapture();
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (string.IsNullOrEmpty(_selectedKey)) return;

        var box = _boxes.FirstOrDefault(b => string.Equals(b.SectionKey, _selectedKey, StringComparison.OrdinalIgnoreCase));
        if (box == null) return;

        double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10.0 : 1.0;
        double dx = 0, dy = 0;

        switch (e.Key)
        {
            case Key.Left: dx = -step; break;
            case Key.Right: dx = step; break;
            case Key.Up: dy = -step; break;
            case Key.Down: dy = step; break;
            default: return;
        }

        double nx = box.X + dx;
        double ny = box.Y + dy;
        UpdateTempGeometry(box.SectionKey, nx, ny, box.Width, box.Height);
        BoxGeometryCommitted?.Invoke(this, (box, nx, ny, box.Width, box.Height));
        e.Handled = true;
    }

    private (double X, double Y) ApplyMagneticSnap(string selfKey, double x, double y, double w, double h)
    {
        _snapLineX = _snapLineY = null;
        if (!_snapEnabled) return (x, y);

        const double threshold = 4.0;
        double vw = VguiLayoutSolver.GetVirtualWidth(_aspectRatio);
        double vh = VguiLayoutSolver.VirtualHeight;

        double bestDx = threshold + 1;
        double bestDy = threshold + 1;
        double snappedX = x;
        double snappedY = y;

        // Viewport center and edges
        void CheckX(double candidateX, double guideLineX)
        {
            double dist = Math.Abs(candidateX - x);
            if (dist < bestDx) { bestDx = dist; snappedX = candidateX; _snapLineX = guideLineX; }
        }
        void CheckY(double candidateY, double guideLineY)
        {
            double dist = Math.Abs(candidateY - y);
            if (dist < bestDy) { bestDy = dist; snappedY = candidateY; _snapLineY = guideLineY; }
        }

        CheckX(0, 0);
        CheckX(vw - w, vw);
        CheckX(vw / 2.0 - w / 2.0, vw / 2.0);
        CheckX(vw / 2.0, vw / 2.0);

        CheckY(0, 0);
        CheckY(vh - h, vh);
        CheckY(vh / 2.0 - h / 2.0, vh / 2.0);
        CheckY(vh / 2.0, vh / 2.0);

        foreach (var sib in _boxes)
        {
            if (string.Equals(sib.SectionKey, selfKey, StringComparison.OrdinalIgnoreCase) || !sib.Visible) continue;
            if (sib.Width >= vw * 0.9 && sib.Height >= 440) continue;

            CheckX(sib.X, sib.X);
            CheckX(sib.X + sib.Width - w, sib.X + sib.Width);
            CheckX(sib.X + sib.Width, sib.X + sib.Width);
            CheckY(sib.Y, sib.Y);
            CheckY(sib.Y + sib.Height - h, sib.Y + sib.Height);
            CheckY(sib.Y + sib.Height, sib.Y + sib.Height);
        }

        return (snappedX, snappedY);
    }

    private void UpdateTempGeometry(string key, double x, double y, double w, double h, string? sourceFile = null)
    {
        for (int i = 0; i < _boxes.Count; i++)
        {
            if (string.Equals(_boxes[i].SectionKey, key, StringComparison.OrdinalIgnoreCase) &&
                (sourceFile == null || string.Equals(_boxes[i].SourceFilePath ?? string.Empty, sourceFile, StringComparison.OrdinalIgnoreCase)))
            {
                _boxes[i] = _boxes[i] with { X = x, Y = y, Width = w, Height = h };
                InvalidateVisual();
                return;
            }
        }
    }

    private void UpdateTempPositionOnly(string key, double x, double y, string? sourceFile)
    {
        for (int i = 0; i < _boxes.Count; i++)
        {
            if (string.Equals(_boxes[i].SectionKey, key, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(_boxes[i].SourceFilePath ?? string.Empty, sourceFile ?? string.Empty, StringComparison.OrdinalIgnoreCase))
            {
                _boxes[i] = _boxes[i] with { X = x, Y = y };
                InvalidateVisual();
                return;
            }
        }
    }

    private static bool IsSiblingLinkedInGroup(string primaryKey, string candidateKey)
    {
        var stems = new[] { primaryKey, primaryKey.StartsWith("G_", StringComparison.OrdinalIgnoreCase) ? primaryKey[2..] : "G_" + primaryKey };
        foreach (var stem in stems)
        {
            if (string.Equals(candidateKey, stem + "Shadow", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(candidateKey, stem + "BG", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(candidateKey, stem + "ImageBG", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(candidateKey, stem + "BonusImage", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(candidateKey, stem + "BonusImageBG", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private SolvedControlBox? HitTestBox(Point pt, out bool onResizeHandle)
    {
        onResizeHandle = false;
        if (_scale <= 0) return null;

        double vw = VguiLayoutSolver.GetVirtualWidth(_aspectRatio);
        SolvedControlBox? fallbackContainer = null;
        SolvedControlBox? fallbackShadow = null;

        for (int i = _boxes.Count - 1; i >= 0; i--)
        {
            var b = _boxes[i];
            bool isOffscreen = b.X < -500 || b.Y < -500 || b.X > 2000 || b.Y > 1500;
            if (!_showHidden && (!b.Visible || b.Alpha == 0 || isOffscreen))
                continue;

            var rect = new Rect(
                _viewportRect.X + b.X * _scale,
                _viewportRect.Y + b.Y * _scale,
                Math.Max(8, b.Width * _scale),
                Math.Max(8, b.Height * _scale));

            if (string.Equals(b.SectionKey, _selectedKey, StringComparison.OrdinalIgnoreCase))
            {
                var handle = new Rect(rect.Right - 8, rect.Bottom - 8, 14, 14);
                if (handle.Contains(pt))
                {
                    onResizeHandle = true;
                    return b;
                }
            }

            if (rect.Contains(pt))
            {
                if (b.Width >= vw * 0.92 && b.Height >= 440)
                    fallbackContainer ??= b;
                else if (_groupShadows && HudControlGrouping.IsShadowOrBgKey(b.SectionKey))
                    fallbackShadow ??= b;
                else
                    return b;
            }
        }

        if (fallbackShadow != null)
        {
            var primary = _boxes.FirstOrDefault(other =>
                string.Equals(other.SourceFilePath ?? string.Empty, fallbackShadow.SourceFilePath ?? string.Empty, StringComparison.OrdinalIgnoreCase) &&
                IsSiblingLinkedInGroup(other.SectionKey, fallbackShadow.SectionKey));
            return primary ?? fallbackShadow;
        }

        return fallbackContainer;
    }

    private static void FlattenLookup(IReadOnlyList<SolvedControlBox> boxes, Dictionary<string, SolvedControlBox> map)
    {
        foreach (var b in boxes)
        {
            map[b.SectionKey] = b;
            map[b.FieldName] = b;
            if (b.Children.Count > 0) FlattenLookup(b.Children, map);
        }
    }

    private FormattedText CreateText(string text, double size, Brush brush, FontWeight weight)
    {
        return new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal),
            size,
            brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }
}
