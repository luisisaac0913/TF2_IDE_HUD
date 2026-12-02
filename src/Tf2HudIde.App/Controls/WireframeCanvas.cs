using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Tf2HudIde.Core.Assets;
using Tf2HudIde.Core.Layout;
using Tf2HudIde.Core.Presets;
using Tf2HudIde.Core.Scheme;
using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.App.Controls;

public enum CanvasBackdropMode
{
    Grid,
    BrightSky,
    DarkMap,
    MapUpward,
    MapBadlands
}

public sealed class WireframeCanvas : FrameworkElement
{
    private List<SolvedControlBox> _boxes = [];
    private SchemeIndex? _scheme;
    private string _projectRoot = string.Empty;
    private string _tf2Directory = VpkArchiveReader.ResolveTf2Dir();
    private double _aspectRatio = 16.0 / 9.0;
    private string? _selectedKey;
    private string? _hoveredKey;
    private bool _showHidden;
    private bool _mockInGame;
    private bool _snapEnabled = true;
    private bool _groupShadows = true;
    private bool _friendlyLabels;
    private HudMockState _mockState = HudMockState.Normal;
    private HudTeamPreview _teamPreview = HudTeamPreview.Red;
    private CanvasBackdropMode _backdropMode = CanvasBackdropMode.Grid;
    private HudAnimFrameState? _activeAnimFrame;
    private string? _activeAnimLabel;
    private bool _showCenterCrosshair;
    private string? _centerCrosshairImagePath;
    private double _centerCrosshairSize = 24;
    private HashSet<string> _warningKeys = new(StringComparer.OrdinalIgnoreCase);

    private readonly FontPreviewLoader _fontLoader = new();
    private readonly Dictionary<string, BitmapSource?> _vtfCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, BitmapSource?> _backdropCache = new(StringComparer.OrdinalIgnoreCase);
    private string? _lastBackdropSourceNote;

    // Viewport transform cache
    private Rect _viewportRect;
    private double _scale = 1.0;
    private double _zoomFactor = 1.0;
    private Point _panOffset = new(0, 0);
    private readonly HashSet<string> _selectedKeys = new(StringComparer.OrdinalIgnoreCase);

    // Drag / Resize / Snap / Pan state
    private enum DragMode { None, Move, Resize, Pan }
    private DragMode _dragMode = DragMode.None;
    private Point _dragStartMouse;
    private Point _panStartOffset;
    private SolvedControlBox? _dragBox;
    private double _dragOrigX, _dragOrigY, _dragOrigW, _dragOrigH;
    private readonly List<(string SectionKey, string? SourceFile, double OrigX, double OrigY)> _dragGroupSiblings = [];
    private double? _snapLineX;
    private double? _snapLineY;

    public event EventHandler<SolvedControlBox?>? BoxSelected;
    public event EventHandler<(SolvedControlBox Box, double NewX, double NewY, double NewW, double NewH)>? BoxGeometryCommitted;
    public event EventHandler<(IReadOnlyList<SolvedControlBox> Boxes, double DeltaX, double DeltaY)>? MultiBoxesMoved;
    public event EventHandler<double>? ZoomChanged;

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

    public HudTeamPreview TeamPreview
    {
        get => _teamPreview;
        set { _teamPreview = value; InvalidateVisual(); }
    }

    public CanvasBackdropMode BackdropMode
    {
        get => _backdropMode;
        set { _backdropMode = value; InvalidateVisual(); }
    }

    public string Tf2Directory
    {
        get => _tf2Directory;
        set
        {
            _tf2Directory = value ?? string.Empty;
            _backdropCache.Clear();
            _vtfCache.Clear();
            if (!string.IsNullOrEmpty(_projectRoot))
                _fontLoader.LoadFromProject(_projectRoot, _tf2Directory);
            InvalidateVisual();
        }
    }

    public string? LastBackdropSourceNote => _lastBackdropSourceNote;

    public void SetAnimationFrame(HudAnimFrameState? frame, string? label = null)
    {
        _activeAnimFrame = frame;
        _activeAnimLabel = label;
        InvalidateVisual();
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
        set
        {
            _selectedKey = value;
            _selectedKeys.Clear();
            if (!string.IsNullOrEmpty(value)) _selectedKeys.Add(value);
            InvalidateVisual();
        }
    }

    public IReadOnlyCollection<string> SelectedKeys => _selectedKeys;

    public double ZoomFactor => _zoomFactor;

    public void ResetZoomAndPan()
    {
        _zoomFactor = 1.0;
        _panOffset = new Point(0, 0);
        ZoomChanged?.Invoke(this, _zoomFactor);
        InvalidateVisual();
    }

    public void SetZoomFactor(double factor)
    {
        _zoomFactor = Math.Clamp(factor, 0.5, 4.0);
        ZoomChanged?.Invoke(this, _zoomFactor);
        InvalidateVisual();
    }

    public IReadOnlyList<SolvedControlBox> SceneBoxes => _boxes;

    public void LoadProjectAssets(string projectRoot)
    {
        _projectRoot = projectRoot;
        _vtfCache.Clear();
        _fontLoader.LoadFromProject(projectRoot, _tf2Directory);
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
        _scale = Math.Min(availW / vw, availH / vh) * _zoomFactor;

        double drawW = vw * _scale;
        double drawH = vh * _scale;
        double vx = (w - drawW) / 2.0 + _panOffset.X;
        double vy = (h - drawH) / 2.0 + _panOffset.Y;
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
            CanvasBackdropMode.MapUpward => new LinearGradientBrush(
                Color.FromRgb(118, 166, 206),
                Color.FromRgb(166, 128, 92),
                90),
            CanvasBackdropMode.MapBadlands => new LinearGradientBrush(
                Color.FromRgb(168, 128, 96),
                Color.FromRgb(74, 52, 42),
                90),
            _ => new SolidColorBrush(Color.FromArgb(24, 28, 176, 246))
        };
        dc.DrawRoundedRectangle(frameFill, new Pen(borderStrong, 2), _viewportRect, 8, 8);

        dc.PushClip(new RectangleGeometry(_viewportRect));
        bool hasMapPhoto = false;
        if (_backdropMode is CanvasBackdropMode.MapUpward or CanvasBackdropMode.MapBadlands)
        {
            var mapBmp = ResolveMapBackdropBitmap(_backdropMode.ToString());
            if (mapBmp != null)
            {
                hasMapPhoto = true;
                double imgAspect = (double)mapBmp.PixelWidth / Math.Max(1, mapBmp.PixelHeight);
                double viewAspect = drawW / Math.Max(1, drawH);
                Rect destRect = imgAspect >= viewAspect
                    ? new Rect(vx - (drawH * imgAspect - drawW) / 2.0, vy, drawH * imgAspect, drawH)
                    : new Rect(vx, vy - (drawW / imgAspect - drawH) / 2.0, drawW, drawW / imgAspect);
                dc.DrawImage(mapBmp, destRect);
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(32, 0, 0, 0)), null, _viewportRect);
            }
        }
        else
        {
            _lastBackdropSourceNote = null;
        }

        if (_backdropMode != CanvasBackdropMode.Grid && !hasMapPhoto)
        {
            var groundBrush = _backdropMode == CanvasBackdropMode.BrightSky
                ? new SolidColorBrush(Color.FromArgb(140, 148, 128, 102))
                : _backdropMode == CanvasBackdropMode.MapBadlands
                    ? new SolidColorBrush(Color.FromArgb(165, 118, 72, 48))
                    : _backdropMode == CanvasBackdropMode.MapUpward
                        ? new SolidColorBrush(Color.FromArgb(155, 96, 86, 68))
                        : new SolidColorBrush(Color.FromArgb(140, 16, 18, 24));
            var horizonRect = new Rect(vx, vy + drawH * 0.56, drawW, drawH * 0.44);
            dc.DrawRoundedRectangle(groundBrush, null, horizonRect, 0, 0);
        }

        var gridColor = gridBrush is SolidColorBrush gsc ? gsc.Color : Colors.DimGray;
        byte gridAlpha = hasMapPhoto ? (byte)36 : _mockInGame ? (byte)70 : gridColor.A;
        var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(gridAlpha, gridColor.R, gridColor.G, gridColor.B)), 0.7);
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

        var centerPen = new Pen(blueBrush, _mockInGame ? 0.6 : 1.0) { DashStyle = DashStyles.Dash };
        dc.DrawLine(centerPen, new Point(vx + drawW / 2.0, vy), new Point(vx + drawW / 2.0, vy + drawH));
        dc.DrawLine(centerPen, new Point(vx, vy + drawH / 2.0), new Point(vx + drawW, vy + drawH / 2.0));

        var flatLookup = new Dictionary<string, SolvedControlBox>(StringComparer.OrdinalIgnoreCase);
        FlattenLookup(_boxes, flatLookup);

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
        var teamTag = _mockInGame ? $" · {(_teamPreview == HudTeamPreview.Red ? "RED" : "BLU")}" : string.Empty;
        var animTag = !string.IsNullOrWhiteSpace(_activeAnimLabel) ? $" · ▶ {_activeAnimLabel}" : string.Empty;
        var mapTag = !string.IsNullOrWhiteSpace(_lastBackdropSourceNote) ? $" · {_lastBackdropSourceNote}" : string.Empty;
        var modeTag = _mockInGame ? $" · Mock In-Game{stateTag}{teamTag}" : string.Empty;
        var warnTag = _warningKeys.Count > 0 ? $" · {_warningKeys.Count} solape/borde" : string.Empty;
        var ratioLabel = $"{(int)Math.Round(vw)}x480 (TF2 Virtual{modeTag}{animTag}{mapTag}{warnTag})";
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
            double animAlphaOverride = -1;
            if (_activeAnimFrame != null &&
                (_activeAnimFrame.AlphaOverrides.TryGetValue(box.SectionKey, out double aOv) ||
                 _activeAnimFrame.AlphaOverrides.TryGetValue(box.FieldName, out aOv)))
            {
                animAlphaOverride = aOv;
            }

            bool isOffscreen = box.X < -500 || box.Y < -500 || box.X > 2000 || box.Y > 1500;
            bool isHiddenOrZero = !box.Visible || (box.Alpha == 0 && animAlphaOverride <= 0);
            if (!_showHidden && (isHiddenOrZero || isOffscreen))
                continue;

            double absX = parentX + box.X;
            double absY = parentY + box.Y;
            var rect = new Rect(
                _viewportRect.X + absX * _scale,
                _viewportRect.Y + absY * _scale,
                Math.Max(4, box.Width * _scale),
                Math.Max(4, box.Height * _scale));

            bool isSelected = string.Equals(box.SectionKey, _selectedKey, StringComparison.OrdinalIgnoreCase) ||
                              _selectedKeys.Contains(box.SectionKey);
            bool isHovered = string.Equals(box.SectionKey, _hoveredKey, StringComparison.OrdinalIgnoreCase);

            bool isFullScreenContainer = box.Width >= _viewportRect.Width / _scale * 0.92 &&
                                         box.Height >= 440 &&
                                         string.IsNullOrWhiteSpace(box.FillColorRaw) &&
                                         string.IsNullOrWhiteSpace(box.BgColorRaw) &&
                                         string.IsNullOrWhiteSpace(box.ImagePath);

            double animAlphaFactor = 1.0;
            if (_activeAnimFrame != null)
            {
                if (_activeAnimFrame.AlphaOverrides.TryGetValue(box.SectionKey, out double ovA) ||
                    _activeAnimFrame.AlphaOverrides.TryGetValue(box.FieldName, out ovA))
                {
                    animAlphaFactor = Math.Clamp(ovA / 255.0, 0.0, 1.0);
                }
            }

            Color baseColor = ResolvePreviewColor(box, blue);
            if (_activeAnimFrame != null &&
                (_activeAnimFrame.BgColorOverrides.TryGetValue(box.SectionKey, out var bgOv) ||
                 _activeAnimFrame.BgColorOverrides.TryGetValue(box.FieldName, out bgOv)))
            {
                baseColor = Color.FromArgb(bgOv.A, bgOv.R, bgOv.G, bgOv.B);
            }

            bool hasExplicitPanelFill = box.PaintBackground &&
                (!string.IsNullOrWhiteSpace(box.FillColorRaw) || !string.IsNullOrWhiteSpace(box.BgColorRaw));

            byte fillAlpha;
            if (isFullScreenContainer)
                fillAlpha = (byte)6;
            else if (!box.Visible)
                fillAlpha = (byte)18;
            else if (_mockInGame && hasExplicitPanelFill)
                fillAlpha = (byte)Math.Clamp((int)Math.Round(baseColor.A * animAlphaFactor), 0, 240);
            else if (_mockInGame)
                fillAlpha = (byte)Math.Clamp((int)Math.Round(24 * animAlphaFactor), 0, 60);
            else
                fillAlpha = (byte)Math.Clamp((int)(baseColor.A * 0.25 * animAlphaFactor), 25, 110);

            var fill = new SolidColorBrush(Color.FromArgb(fillAlpha, baseColor.R, baseColor.G, baseColor.B));

            bool hasOverlapWarn = _warningKeys.Contains(box.SectionKey);
            byte strokeAlpha = _mockInGame && !isSelected && !isHovered && !hasOverlapWarn
                ? (byte)55
                : (byte)(isFullScreenContainer ? 90 : 200);
            Brush strokeBrush = isSelected ? yellow :
                hasOverlapWarn ? (TryFindResource("DuoOrangeBrush") as Brush ?? Brushes.DarkOrange) :
                isHovered ? blue :
                box.IsInheritedFromBase ? purple :
                box.Visible ? new SolidColorBrush(Color.FromArgb(strokeAlpha, baseColor.R, baseColor.G, baseColor.B)) : textMuted;

            var pen = new Pen(strokeBrush, isSelected ? 2.4 : hasOverlapWarn ? 2.0 : isFullScreenContainer ? 0.9 : _mockInGame ? 0.65 : 1.2);
            if (!box.Visible || isFullScreenContainer) pen.DashStyle = DashStyles.Dot;

            dc.DrawRoundedRectangle(fill, pen, rect, 3, 3);

            // Render team-aware VTF thumbnail when available
            var preferredImg = _teamPreview == HudTeamPreview.Red
                ? (box.TeamBgRed ?? box.ImagePath)
                : (box.TeamBgBlue ?? box.ImagePath);
            if (!string.IsNullOrWhiteSpace(preferredImg))
            {
                var vtfBmp = ResolveVtfBitmap(preferredImg);
                if (vtfBmp != null)
                {
                    if (animAlphaFactor < 0.99) dc.PushOpacity(animAlphaFactor);
                    dc.DrawImage(vtfBmp, rect);
                    if (animAlphaFactor < 0.99) dc.Pop();
                }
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
                if (_mockInGame && box.SectionKey.Equals("G_MenuPanel", StringComparison.OrdinalIgnoreCase))
                {
                    DrawMenuPanelMock(dc, rect);
                }
                else if (_mockInGame &&
                         (box.SectionKey.Equals("RedPlayerList", StringComparison.OrdinalIgnoreCase) ||
                          box.SectionKey.Equals("BluePlayerList", StringComparison.OrdinalIgnoreCase)))
                {
                    bool isBlue = box.SectionKey.StartsWith("Blue", StringComparison.OrdinalIgnoreCase);
                    DrawScoreboardListMock(dc, rect, isBlue);
                }
                else if (!skipDuplicateCompanionText && _mockInGame && !isFullScreenContainer &&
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
        if (box.FieldName.Equals("HudDeathNotice", StringComparison.OrdinalIgnoreCase))
        {
            DrawKillfeedMockPill(dc, box, rect);
            return;
        }

        var text = FontPreviewLoader.GetMockDisplayText(box, _mockState, _teamPreview);
        Color fgColor = fallbackText is SolidColorBrush fbSc ? fbSc.Color : Colors.White;

        if (_activeAnimFrame != null &&
            (_activeAnimFrame.FgColorOverrides.TryGetValue(box.SectionKey, out var animFg) ||
             _activeAnimFrame.FgColorOverrides.TryGetValue(box.FieldName, out animFg) ||
             _activeAnimFrame.FgColorOverrides.TryGetValue("G_" + box.FieldName, out animFg)))
        {
            fgColor = Color.FromArgb(animFg.A, animFg.R, animFg.G, animFg.B);
        }
        else
        {
            string? rawColor = ResolveStateTokenColor(box);
            if (!string.IsNullOrWhiteSpace(rawColor))
            {
                if (SchemeIndexer.TryParseRgba(rawColor, out byte r, out byte g, out byte b, out byte a))
                    fgColor = Color.FromArgb(a, r, g, b);
                else if (_scheme != null && _scheme.Colors.TryGetValue(rawColor.Trim(), out var def))
                    fgColor = Color.FromArgb(def.A, def.R, def.G, def.B);
            }
        }

        Brush fg = new SolidColorBrush(fgColor);
        var family = new FontFamily("Segoe UI Variable Text, Segoe UI");
        double fontPx = Math.Clamp(rect.Height * 0.55, 10, 42);
        var weight = FontWeights.Bold;
        bool dropShadow = false;
        bool outline = false;

        if (!string.IsNullOrWhiteSpace(box.FontName) && _scheme != null && _scheme.Fonts.TryGetValue(box.FontName.Trim(), out var fdef))
        {
            family = _fontLoader.ResolveFontFamily(fdef.FontFamily);
            if (double.TryParse(fdef.Tall, NumberStyles.Float, CultureInfo.InvariantCulture, out double tall))
                fontPx = Math.Clamp(tall * _scale * 0.90, 8, 96);
            if (int.TryParse(fdef.Weight, out int wNum) && wNum >= 600)
                weight = FontWeights.ExtraBold;
            dropShadow = fdef.Dropshadow;
            outline = fdef.Outline;
        }

        var typeface = new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double insetX = box.TextInsetX * _scale;
        double maxFitW = Math.Max(12, rect.Width - 6 - Math.Abs(insetX));

        FormattedText BuildFt(double px, Brush brush)
        {
            var f = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, px, brush, dpi)
            {
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis
            };
            return f;
        }

        var ft = BuildFt(fontPx, fg);
        if (ft.Width > maxFitW && fontPx > 9)
        {
            fontPx = Math.Clamp(fontPx * (maxFitW / ft.Width), 8.5, fontPx);
            ft = BuildFt(fontPx, fg);
        }
        ft.MaxTextWidth = maxFitW;

        var align = (box.TextAlignment ?? "west").Trim().ToLowerInvariant();
        double x = align.Contains("center", StringComparison.Ordinal) || align is "north" or "south"
            ? rect.X + Math.Max(2, (rect.Width - ft.Width) / 2.0)
            : align.Contains("east", StringComparison.Ordinal)
                ? rect.Right - ft.Width - Math.Max(3, insetX)
                : rect.X + 3 + Math.Max(0, insetX);

        double y = align.StartsWith("north", StringComparison.Ordinal)
            ? rect.Y + 2
            : align.StartsWith("south", StringComparison.Ordinal)
                ? rect.Bottom - ft.Height - 2
                : rect.Y + Math.Max(0, (rect.Height - ft.Height) / 2.0);

        if (outline)
        {
            var olBrush = new SolidColorBrush(Color.FromArgb((byte)Math.Min(230, (int)fgColor.A), 12, 12, 16));
            double d = Math.Max(1.0, _scale * 0.9);
            foreach (var (ox, oy) in new[] { (-d, 0.0), (d, 0.0), (0.0, -d), (0.0, d) })
            {
                var olFt = BuildFt(fontPx, olBrush);
                olFt.MaxTextWidth = maxFitW;
                dc.DrawText(olFt, new Point(x + ox, y + oy));
            }
        }
        else if (dropShadow || box.FieldName.Contains("HealthValue", StringComparison.OrdinalIgnoreCase) || box.FieldName.Contains("Ammo", StringComparison.OrdinalIgnoreCase))
        {
            var shBrush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(fgColor.A * 0.55), 0, 0, 0));
            var shFt = BuildFt(fontPx, shBrush);
            shFt.MaxTextWidth = maxFitW;
            dc.DrawText(shFt, new Point(x + Math.Max(1.0, _scale), y + Math.Max(1.0, _scale)));
        }

        dc.DrawText(ft, new Point(x, y));
    }

    private void DrawKillfeedMockPill(DrawingContext dc, SolvedControlBox box, Rect rect)
    {
        var bg = new SolidColorBrush(Color.FromArgb(205, 226, 222, 214));
        var pillRect = new Rect(rect.X + 2, rect.Y + 2, Math.Max(40, rect.Width - 4), Math.Clamp(rect.Height * 0.42, 18, 28));
        dc.DrawRoundedRectangle(bg, new Pen(new SolidColorBrush(Color.FromArgb(180, 35, 35, 40)), 1), pillRect, 4, 4);

        var killerCol = _teamPreview == HudTeamPreview.Red ? Color.FromRgb(189, 58, 58) : Color.FromRgb(82, 128, 165);
        var victimCol = _teamPreview == HudTeamPreview.Red ? Color.FromRgb(82, 128, 165) : Color.FromRgb(189, 58, 58);

        var family = _fontLoader.ResolveFontFamily("TF2 Secondary");
        double px = Math.Clamp(pillRect.Height * 0.52, 9, 16);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        var killerFt = new FormattedText("Scout", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(family, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), px, new SolidColorBrush(killerCol), dpi);
        var iconFt = new FormattedText("  ✦  ", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(family, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), px, Brushes.DimGray, dpi);
        var victimFt = new FormattedText("Medic", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(family, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), px, new SolidColorBrush(victimCol), dpi);

        double totalW = killerFt.Width + iconFt.Width + victimFt.Width;
        double startX = pillRect.X + Math.Max(6, (pillRect.Width - totalW) / 2.0);
        double textY = pillRect.Y + Math.Max(1, (pillRect.Height - killerFt.Height) / 2.0);
        dc.DrawText(killerFt, new Point(startX, textY));
        dc.DrawText(iconFt, new Point(startX + killerFt.Width, textY));
        dc.DrawText(victimFt, new Point(startX + killerFt.Width + iconFt.Width, textY));
    }

    private void DrawMenuPanelMock(DrawingContext dc, Rect rect)
    {
        var items = new[] { ("ARTÍCULOS", true), ("TIENDA", false), ("OPCIONES", false), ("OPC. AVANZADAS", false) };
        double btnH = Math.Clamp((rect.Height - 16) / items.Length, 14, 28);
        double gap = 3;
        var font = _fontLoader.ResolveFontFamily("TF2 Secondary");
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double fontPx = Math.Clamp(btnH * 0.52, 8, 13);

        for (int i = 0; i < items.Length; i++)
        {
            double by = rect.Y + 4 + i * (btnH + gap);
            if (by + btnH > rect.Bottom) break;
            var r = new Rect(rect.X + 4, by, Math.Max(20, rect.Width - 8), btnH);
            var bg = items[i].Item2 ? Color.FromArgb(235, 165, 58, 48) : Color.FromArgb(230, 224, 212, 196);
            var fg = items[i].Item2 ? Colors.White : Color.FromRgb(42, 36, 32);
            dc.DrawRoundedRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(Color.FromRgb(30, 26, 22)), 1), r, 3, 3);
            var ft = new FormattedText(items[i].Item1, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(font, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), fontPx, new SolidColorBrush(fg), dpi)
            {
                MaxLineCount = 1,
                MaxTextWidth = Math.Max(10, r.Width - 12),
                Trimming = TextTrimming.CharacterEllipsis
            };
            dc.DrawText(ft, new Point(r.X + 8, r.Y + Math.Max(1, (r.Height - ft.Height) / 2.0)));
        }
    }

    private void DrawScoreboardListMock(DrawingContext dc, Rect rect, bool isBlue)
    {
        var rows = isBlue
            ? new[] { ("Scout_BLU", "38", "19"), ("Soldier_BLU", "31", "24"), ("Demoman_BLU", "27", "31"), ("Medic_BLU", "25", "18"), ("Sniper_BLU", "14", "42") }
            : new[] { ("Scout_RED", "42", "16"), ("Soldier_RED", "35", "22"), ("Pyro_RED", "29", "28"), ("Medic_RED", "26", "19"), ("Spy_RED", "18", "35") };

        Color teamCol = isBlue ? Color.FromRgb(82, 128, 165) : Color.FromRgb(189, 58, 58);
        if (_scheme != null && _scheme.Colors.TryGetValue(isBlue ? "G_ScoreboardBlue" : "G_ScoreboardRed", out var sc))
            teamCol = Color.FromArgb(Math.Max((byte)95, sc.A), sc.R, sc.G, sc.B);

        var font = _fontLoader.ResolveFontFamily("TF2 Secondary");
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double rowH = Math.Clamp(rect.Height / 10.0, 12, 22);
        double fontPx = Math.Clamp(rowH * 0.56, 8, 12);

        for (int i = 0; i < rows.Length; i++)
        {
            double ry = rect.Y + 4 + i * (rowH + 2);
            if (ry + rowH > rect.Bottom) break;
            var r = new Rect(rect.X + 4, ry, Math.Max(20, rect.Width - 8), rowH);
            byte rowAlpha = (byte)(i % 2 == 0 ? 150 : 110);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(rowAlpha, teamCol.R, teamCol.G, teamCol.B)), null, r, 2, 2);

            var (name, score, ping) = rows[i];
            var nameFt = new FormattedText(name, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), fontPx, Brushes.White, dpi)
            {
                MaxLineCount = 1,
                MaxTextWidth = Math.Max(10, r.Width * 0.55),
                Trimming = TextTrimming.CharacterEllipsis
            };
            var statFt = new FormattedText($"{score}   {ping}ms", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(font, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), fontPx, new SolidColorBrush(Color.FromRgb(235, 225, 200)), dpi);
            dc.DrawText(nameFt, new Point(r.X + 8, r.Y + Math.Max(0, (r.Height - nameFt.Height) / 2.0)));
            dc.DrawText(statFt, new Point(Math.Max(r.X + 8, r.Right - statFt.Width - 8), r.Y + Math.Max(0, (r.Height - statFt.Height) / 2.0)));
        }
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

    private BitmapSource? ResolveMapBackdropBitmap(string backdropKey)
    {
        if (_backdropCache.TryGetValue(backdropKey, out var cached))
        {
            _lastBackdropSourceNote = cached != null ? $"TF2 VPK ({backdropKey})" : "Respaldo (define carpeta TF2)";
            return cached;
        }

        var tfDir = VpkArchiveReader.ResolveTf2Dir(_tf2Directory);
        var decoded = VpkArchiveReader.TryLoadTf2Backdrop(tfDir, backdropKey, out var note);
        BitmapSource? bmp = decoded == null ? null : BgraToBitmapSource(decoded);
        _backdropCache[backdropKey] = bmp;
        _lastBackdropSourceNote = note ?? (bmp == null ? "Respaldo (sin carpeta TF2)" : "TF2 VPK");
        return bmp;
    }

    private static BitmapSource BgraToBitmapSource(VtfImage vtf)
    {
        var wb = new WriteableBitmap(vtf.Width, vtf.Height, 96, 96, PixelFormats.Bgra32, null);
        wb.WritePixels(new Int32Rect(0, 0, vtf.Width, vtf.Height), vtf.Bgra32Pixels, vtf.Width * 4, 0);
        wb.Freeze();
        return wb;
    }

    private BitmapSource? ResolveVtfBitmap(string imagePath)
    {
        if (string.IsNullOrEmpty(_projectRoot)) return null;
        if (_vtfCache.TryGetValue(imagePath, out var cached)) return cached;

        var norm = imagePath.Replace('\\', '/').TrimStart('/');
        while (norm.StartsWith("../", StringComparison.Ordinal))
            norm = norm[3..];
        if (!norm.EndsWith(".vtf", StringComparison.OrdinalIgnoreCase)) norm += ".vtf";

        var candidate1 = Path.Combine(_projectRoot, "materials", "vgui", norm.Replace('/', Path.DirectorySeparatorChar));
        var candidate2 = Path.Combine(_projectRoot, "materials", norm.Replace('/', Path.DirectorySeparatorChar));
        var target = File.Exists(candidate1) ? candidate1 : File.Exists(candidate2) ? candidate2 : null;

        BitmapSource? bmp = target != null ? CrosshairPickerControl.DecodeToBitmap(target) : null;
        if (bmp == null && !string.IsNullOrWhiteSpace(_tf2Directory))
        {
            var vpkDir = Path.Combine(VpkArchiveReader.ResolveTf2Dir(_tf2Directory), "tf2_textures_dir.vpk");
            if (File.Exists(vpkDir))
            {
                var raw = VpkArchiveReader.ExtractEntryBytes(vpkDir, $"materials/vgui/{norm}")
                          ?? VpkArchiveReader.ExtractEntryBytes(vpkDir, $"materials/{norm}");
                var decoded = raw != null ? VtfDecoder.Decode(raw) : null;
                if (decoded != null)
                    bmp = BgraToBitmapSource(decoded);
            }
        }

        _vtfCache[imagePath] = bmp;
        return bmp;
    }

    private Color ResolvePreviewColor(SolvedControlBox box, Brush fallbackBrush)
    {
        var key = box.FieldName;
        if (_mockInGame && (key.Contains("TargetIDBG", StringComparison.OrdinalIgnoreCase) || key.Equals("G_TargetBg", StringComparison.OrdinalIgnoreCase)))
        {
            return _teamPreview == HudTeamPreview.Red
                ? Color.FromArgb(200, 145, 42, 42)
                : Color.FromArgb(200, 52, 86, 122);
        }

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

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        double factor = e.Delta > 0 ? 1.12 : 1.0 / 1.12;
        double oldZoom = _zoomFactor;
        double newZoom = Math.Clamp(oldZoom * factor, 0.5, 4.0);
        if (Math.Abs(newZoom - oldZoom) < 0.001) return;

        var cursor = e.GetPosition(this);
        double ratio = newZoom / oldZoom;
        double cx = ActualWidth / 2.0;
        double cy = ActualHeight / 2.0;
        _panOffset = new Point(
            cursor.X - cx - (cursor.X - cx - _panOffset.X) * ratio,
            cursor.Y - cy - (cursor.Y - cy - _panOffset.Y) * ratio);
        _zoomFactor = newZoom;
        ZoomChanged?.Invoke(this, _zoomFactor);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.ChangedButton == MouseButton.Middle)
        {
            _dragMode = DragMode.Pan;
            _dragStartMouse = e.GetPosition(this);
            _panStartOffset = _panOffset;
            Cursor = Cursors.ScrollAll;
            CaptureMouse();
            e.Handled = true;
        }
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.ChangedButton == MouseButton.Middle && _dragMode == DragMode.Pan)
        {
            _dragMode = DragMode.None;
            Cursor = Cursors.Arrow;
            ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var pt = e.GetPosition(this);

        if (_dragMode == DragMode.Pan)
        {
            _panOffset = new Point(_panStartOffset.X + (pt.X - _dragStartMouse.X), _panStartOffset.Y + (pt.Y - _dragStartMouse.Y));
            InvalidateVisual();
            return;
        }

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
        if (Keyboard.IsKeyDown(Key.Space))
        {
            _dragMode = DragMode.Pan;
            _dragStartMouse = pt;
            _panStartOffset = _panOffset;
            Cursor = Cursors.ScrollAll;
            CaptureMouse();
            return;
        }

        var hit = HitTestBox(pt, out bool onResizeHandle);
        if (hit != null && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            if (!_selectedKeys.Add(hit.SectionKey))
                _selectedKeys.Remove(hit.SectionKey);
            _selectedKey = _selectedKeys.LastOrDefault();
            BoxSelected?.Invoke(this, hit);
            InvalidateVisual();
            return;
        }

        _selectedKey = hit?.SectionKey;
        _selectedKeys.Clear();
        if (hit != null) _selectedKeys.Add(hit.SectionKey);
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
            if (_selectedKeys.Count > 1 && _dragMode == DragMode.Move)
            {
                foreach (var multiKey in _selectedKeys)
                {
                    if (string.Equals(multiKey, hit.SectionKey, StringComparison.OrdinalIgnoreCase)) continue;
                    var other = _boxes.FirstOrDefault(b => string.Equals(b.SectionKey, multiKey, StringComparison.OrdinalIgnoreCase));
                    if (other != null)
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
        if (_dragMode == DragMode.Pan)
        {
            _dragMode = DragMode.None;
            Cursor = Cursors.Arrow;
            ReleaseMouseCapture();
            return;
        }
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

                if (_dragMode == DragMode.Move && _selectedKeys.Count > 1)
                {
                    var movedList = _boxes.Where(b => _selectedKeys.Contains(b.SectionKey)).ToList();
                    MultiBoxesMoved?.Invoke(this, (movedList, nx - _dragOrigX, ny - _dragOrigY));
                }
                else
                {
                    BoxGeometryCommitted?.Invoke(this, (_dragBox, nx, ny, nw, nh));
                }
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
        UpdateTempGeometry(box.SectionKey, nx, ny, box.Width, box.Height, box.SourceFilePath);
        if (_groupShadows)
        {
            foreach (var other in _boxes.ToList())
            {
                if (string.Equals(other.SectionKey, box.SectionKey, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.Equals(other.SourceFilePath ?? string.Empty, box.SourceFilePath ?? string.Empty, StringComparison.OrdinalIgnoreCase)) continue;
                if (IsSiblingLinkedInGroup(box.SectionKey, other.SectionKey))
                    UpdateTempPositionOnly(other.SectionKey, other.X + dx, other.Y + dy, other.SourceFilePath);
            }
        }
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
