using System.Globalization;
using Tf2HudIde.Core.Scheme;
using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.Core.Layout;

public sealed record SolvedControlBox(
    string SectionKey,
    string FieldName,
    string ControlName,
    double X,
    double Y,
    double Width,
    double Height,
    int ZPos,
    bool Visible,
    bool Enabled,
    int Alpha,
    string? FillColorRaw,
    string? FgColorRaw,
    string? BgColorRaw,
    string? LabelText,
    string? FontName,
    string? TextAlignment,
    string? ImagePath,
    string? PinToSibling,
    bool IsInheritedFromBase,
    int SourceLine,
    IReadOnlyList<SolvedControlBox> Children,
    string? SourceFilePath = null,
    string? BorderName = null,
    string? TeamBgRed = null,
    string? TeamBgBlue = null,
    int TextInsetX = 0,
    int TextInsetY = 0,
    bool PaintBackground = true,
    double ParentOffsetX = 0,
    double ParentOffsetY = 0,
    bool PaintBorder = true,
    string? DrawColorRaw = null,
    int SrcCornerWidth = 0,
    int SrcCornerHeight = 0,
    string? DefaultFgColorRaw = null,
    string? DefaultBgColorRaw = null,
    int DrawCornerWidth = -1,
    int DrawCornerHeight = -1
);

public sealed class VguiLayoutSolver
{
    public const double VirtualHeight = 480.0;

    public static double GetVirtualWidth(double aspectRatio) => VirtualHeight * aspectRatio;

    public static List<SolvedControlBox> SolveDocument(
        string hudRoot,
        VdfDocument doc,
        double aspectRatio = 16.0 / 9.0,
        bool minmode = false,
        string platform = "WINDOWS")
    {
        double vw = GetVirtualWidth(aspectRatio);
        var merged = ResolveMergedRoot(hudRoot, doc);
        return SolveSectionChildren(merged.Root, vw, VirtualHeight, minmode, platform, merged.InheritedKeys, doc.FilePath);
    }

    public static List<SolvedControlBox> SolveCompositeHud(
        string hudRoot,
        double aspectRatio = 16.0 / 9.0,
        bool minmode = false,
        string platform = "WINDOWS",
        bool includeHidden = false)
    {
        var files = new[]
        {
            "resource/ui/hudplayerhealth.res",
            "resource/ui/hudammoweapons.res",
            "resource/ui/hudmediccharge.res",
            "resource/ui/targetid.res",
            "resource/ui/huddamageaccount.res",
            "scripts/hudlayout.res"
        };

        double vw = GetVirtualWidth(aspectRatio);
        var combined = new List<SolvedControlBox>();

        // Resolve CMainTargetID container position from hudlayout.res so targetid.res renders in-game below crosshair
        double targetContainerW = 252.0;
        double targetOffsetX = vw / 2.0 - 126.0;
        double targetOffsetY = 280.0;
        var layoutPath = Path.Combine(hudRoot, "scripts", "hudlayout.res");
        if (File.Exists(layoutPath))
        {
            var layoutDoc = VdfParser.ParseFile(layoutPath);
            var targetContainer = layoutDoc.PrimarySection?.FindSection("CMainTargetID");
            if (targetContainer != null)
            {
                targetContainerW = ResolveAxisSize(targetContainer.GetValue("wide", minmode, platform), vw, 252);
                double th = ResolveAxisSize(targetContainer.GetValue("tall", minmode, platform), VirtualHeight, 28);
                targetOffsetX = ResolveAxisPos(targetContainer.GetValue("xpos", minmode, platform), vw, targetContainerW, targetOffsetX);
                targetOffsetY = ResolveAxisPos(targetContainer.GetValue("ypos", minmode, platform), VirtualHeight, th, targetOffsetY);
            }
        }

        foreach (var rel in files)
        {
            var full = Path.Combine(hudRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full)) continue;
            var doc = VdfParser.ParseFile(full);
            var solved = SolveDocument(hudRoot, doc, aspectRatio, minmode, platform);
            bool isDamageFile = rel.EndsWith("huddamageaccount.res", StringComparison.OrdinalIgnoreCase);
            bool isLayoutFile = rel.EndsWith("hudlayout.res", StringComparison.OrdinalIgnoreCase);
            bool isTargetFile = rel.EndsWith("targetid.res", StringComparison.OrdinalIgnoreCase);

            foreach (var box in solved)
            {
                if (isLayoutFile)
                {
                    if (box.SectionKey.StartsWith("Custom", StringComparison.OrdinalIgnoreCase))
                    {
                        combined.Add(box);
                        continue;
                    }
                    if (!box.SectionKey.Equals("HudDeathNotice", StringComparison.OrdinalIgnoreCase))
                        continue;
                    // Compact visual band anchored to HudDeathNotice's right edge (RightJustify 1), preserving X moves in both directions
                    double compactW = Math.Min(box.Width, 240);
                    double compactX = box.X + box.Width - compactW;
                    combined.Add(box with { X = compactX, Width = compactW, Height = Math.Min(box.Height, 74) });
                    continue;
                }

                if (isDamageFile)
                {
                    if (!box.SectionKey.Equals("DamageAccountValue", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (box.Alpha == 0 && !includeHidden)
                        continue;
                    bool visDmg = box.Alpha > 0;
                    combined.Add(box with { Visible = visDmg, Enabled = visDmg, Alpha = box.Alpha == 0 ? 0 : 255 });
                    continue;
                }

                bool isContainer = box.Width >= vw * 0.9 && box.Height >= 440;
                if (isContainer) continue;
                if (!includeHidden && (!box.Visible || box.Alpha == 0)) continue;

                var adj = isTargetFile
                    ? box with
                    {
                        X = box.X + targetOffsetX,
                        Y = box.Y + targetOffsetY,
                        Width = Math.Min(box.Width, Math.Max(20, targetContainerW - Math.Max(0, box.X))),
                        ParentOffsetX = targetOffsetX,
                        ParentOffsetY = targetOffsetY
                    }
                    : box;

                if (adj.X < -200 || adj.Y < -200 || adj.X > vw + 200 || adj.Y > VirtualHeight + 200) continue;
                // Avoid stacking weapon-specific AmmoNoClip, Vaccinator charges, center Crosshair overlays, or engine-toggled condition icons
                if (adj.SectionKey.StartsWith("AmmoNoClip", StringComparison.OrdinalIgnoreCase) ||
                    adj.SectionKey.Equals("IndividualChargesLabel", StringComparison.OrdinalIgnoreCase) ||
                    adj.SectionKey.StartsWith("Crosshair", StringComparison.OrdinalIgnoreCase) ||
                    IsEngineToggledConditionIcon(adj.SectionKey)) continue;
                combined.Add(adj);
            }
        }

        return [.. combined.OrderBy(b => b.ZPos)];
    }

    /// <summary>
    /// Filters a single <c>.res</c> document for beginner-friendly Basic Mode so unrelated engine
    /// panels (for example, 60+ panels inside <c>scripts/hudlayout.res</c> when editing Killfeed)
    /// do not bury the canvas.
    /// </summary>
    public static List<SolvedControlBox> FilterForBasicZone(
        IReadOnlyList<SolvedControlBox> boxes,
        string? relativeFilePath,
        double aspectRatio = 16.0 / 9.0,
        bool includeHidden = false)
    {
        var rel = (relativeFilePath ?? string.Empty).Replace('\\', '/');
        double vw = GetVirtualWidth(aspectRatio);

        if (rel.Equals("scripts/hudlayout.res", StringComparison.OrdinalIgnoreCase))
        {
            var killfeed = new List<SolvedControlBox>();
            foreach (var box in boxes)
            {
                bool isCustom = box.SectionKey.StartsWith("Custom", StringComparison.OrdinalIgnoreCase);
                if (box.SectionKey.Equals("HudDeathNotice", StringComparison.OrdinalIgnoreCase))
                {
                    if (!includeHidden && !box.Visible) continue;
                    double compactW = Math.Min(box.Width, 240);
                    double compactX = box.X + box.Width - compactW;
                    killfeed.Add(box with { X = compactX, Width = compactW, Height = Math.Min(box.Height, 74) });
                }
                else if (isCustom)
                {
                    if (includeHidden || (box.Visible && box.Alpha > 0))
                        killfeed.Add(box);
                }
            }
            return killfeed;
        }

        if (rel.Equals("resource/ui/huddamageaccount.res", StringComparison.OrdinalIgnoreCase))
        {
            var dmg = new List<SolvedControlBox>();
            foreach (var box in boxes)
            {
                bool isCustom = box.SectionKey.StartsWith("Custom", StringComparison.OrdinalIgnoreCase);
                if (box.SectionKey.Equals("DamageAccountValue", StringComparison.OrdinalIgnoreCase))
                {
                    if (box.Alpha == 0 && !includeHidden) continue;
                    bool vis = box.Alpha > 0;
                    dmg.Add(box with { Visible = vis, Enabled = vis, Alpha = box.Alpha == 0 ? 0 : 255 });
                }
                else if (isCustom && (includeHidden || (box.Visible && box.Alpha > 0)))
                {
                    dmg.Add(box);
                }
            }
            return [.. dmg.OrderBy(b => b.ZPos)];
        }

        if (rel.Equals("resource/ui/huditemeffectmeter.res", StringComparison.OrdinalIgnoreCase))
        {
            return boxes.Where(b =>
                b.SectionKey.StartsWith("Custom", StringComparison.OrdinalIgnoreCase) ||
                b.SectionKey.Equals("HudItemEffectMeter", StringComparison.OrdinalIgnoreCase) ||
                b.SectionKey.Equals("ItemEffectMeter", StringComparison.OrdinalIgnoreCase) ||
                b.SectionKey.Equals("ItemEffectMeterLabel", StringComparison.OrdinalIgnoreCase) ||
                b.SectionKey.Equals("OutlineBorder", StringComparison.OrdinalIgnoreCase) ||
                (includeHidden || (b.Visible && b.Alpha > 0))).OrderBy(b => b.ZPos).ToList();
        }

        if (rel.Equals("resource/ui/hudmatchstatus.res", StringComparison.OrdinalIgnoreCase))
        {
            return boxes.Where(b =>
                b.SectionKey.StartsWith("Custom", StringComparison.OrdinalIgnoreCase) ||
                (!b.SectionKey.Equals("RoundSignModel", StringComparison.OrdinalIgnoreCase) &&
                 !b.SectionKey.Equals("FrontParticlePanel", StringComparison.OrdinalIgnoreCase) &&
                 !b.SectionKey.Equals("HudMatchStatus", StringComparison.OrdinalIgnoreCase) &&
                 (includeHidden || (b.Visible && b.Alpha > 0)))).OrderBy(b => b.ZPos).ToList();
        }

        if (rel.Equals("resource/ui/freezepanel_basic.res", StringComparison.OrdinalIgnoreCase))
        {
            // Promote movable FreezeCam children (FreezePanelBG, FreezeLabel, FreezePanelHealth, FreezeLabelKiller)
            var freezeItems = new List<SolvedControlBox>();
            foreach (var box in boxes)
            {
                if (box.SectionKey.Equals("FreezePanel", StringComparison.OrdinalIgnoreCase)) continue;
                if (box.SectionKey.Equals("FreezePanelBase", StringComparison.OrdinalIgnoreCase) && box.Children.Count > 0)
                {
                    foreach (var child in box.Children)
                    {
                        if (includeHidden || (child.Visible && child.Alpha > 0))
                        {
                            freezeItems.Add(child with
                            {
                                X = box.X + child.X,
                                Y = box.Y + child.Y,
                                ParentOffsetX = box.X,
                                ParentOffsetY = box.Y
                            });
                        }
                    }
                }
                else if (includeHidden || (box.Visible && box.Alpha > 0))
                {
                    freezeItems.Add(box);
                }
            }
            return [.. freezeItems.OrderBy(b => b.ZPos)];
        }

        var filtered = new List<SolvedControlBox>();
        foreach (var box in boxes)
        {
            bool isCustom = box.SectionKey.StartsWith("Custom", StringComparison.OrdinalIgnoreCase);
            if (!isCustom)
            {
                bool hasVisualSurface = !string.IsNullOrWhiteSpace(box.FillColorRaw) ||
                                        !string.IsNullOrWhiteSpace(box.BgColorRaw) ||
                                        !string.IsNullOrWhiteSpace(box.ImagePath) ||
                                        !string.IsNullOrWhiteSpace(box.LabelText);
                bool isLargeTransparentWrapper =
                    ((box.Width >= vw * 0.85 && box.Height >= 400) ||
                     (box.Width >= 480 && box.Height >= 340 && box.ZPos >= 1000) ||
                     box.SectionKey.Equals("scores", StringComparison.OrdinalIgnoreCase) ||
                     box.SectionKey.Equals("classmenu", StringComparison.OrdinalIgnoreCase) ||
                     box.SectionKey.Equals("LocalPlayerStatsPanel", StringComparison.OrdinalIgnoreCase)) &&
                    !hasVisualSurface;
                if (isLargeTransparentWrapper)
                {
                    // Still promote direct visible child labels/panels of LocalPlayerStatsPanel
                    if (box.SectionKey.Equals("LocalPlayerStatsPanel", StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (var ch in box.Children.Where(c => includeHidden || (c.Visible && c.Alpha > 0)))
                            filtered.Add(ch with { X = box.X + ch.X, Y = box.Y + ch.Y, ParentOffsetX = box.X, ParentOffsetY = box.Y });
                    }
                    continue;
                }
                if (!includeHidden && (!box.Visible || box.Alpha == 0)) continue;
                if (box.SectionKey.Equals("icon_generator", StringComparison.OrdinalIgnoreCase)) continue;
                if (!includeHidden && (box.X < -200 || box.Y < -200 || box.X > vw + 200 || box.Y > VirtualHeight + 200)) continue;
                if (box.SectionKey.StartsWith("AmmoNoClip", StringComparison.OrdinalIgnoreCase) ||
                    box.SectionKey.Equals("IndividualChargesLabel", StringComparison.OrdinalIgnoreCase) ||
                    box.SectionKey.Equals("Crosshair2", StringComparison.OrdinalIgnoreCase) ||
                    box.SectionKey.Equals("Crosshair3", StringComparison.OrdinalIgnoreCase))
                    continue;
            }
            filtered.Add(box);
        }

        return [.. filtered.OrderBy(b => b.ZPos)];
    }

    /// <summary>
    /// Detects visible non-container controls that extend outside the virtual viewport
    /// or overlap unrelated controls from other HUD zones.
    /// </summary>
    public static HashSet<string> DetectOverlapsAndOutOfBounds(
        IReadOnlyList<SolvedControlBox> boxes,
        double virtualWidth,
        double virtualHeight)
    {
        var flagged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var candidates = boxes.Where(b =>
            b.Visible &&
            b.Alpha > 0 &&
            b.Width >= 8 && b.Height >= 8 &&
            !(b.Width >= virtualWidth * 0.85 && b.Height >= 400)).ToList();

        foreach (var b in candidates)
        {
            if (b.X < -2 || b.Y < -2 || b.X + b.Width > virtualWidth + 2 || b.Y + b.Height > virtualHeight + 2)
                flagged.Add(b.SectionKey);
        }

        for (int i = 0; i < candidates.Count; i++)
        {
            var a = candidates[i];
            if (IsNonBlockingOverlay(a.SectionKey)) continue;

            for (int j = i + 1; j < candidates.Count; j++)
            {
                var b = candidates[j];
                if (IsNonBlockingOverlay(b.SectionKey)) continue;

                // Only warn across distinct HUD files or distinct primary groups so sibling labels inside one panel aren't noisy
                if (string.Equals(a.SourceFilePath, b.SourceFilePath, StringComparison.OrdinalIgnoreCase))
                    continue;

                double ix1 = Math.Max(a.X, b.X);
                double iy1 = Math.Max(a.Y, b.Y);
                double ix2 = Math.Min(a.X + a.Width, b.X + b.Width);
                double iy2 = Math.Min(a.Y + a.Height, b.Y + b.Height);

                if (ix2 - ix1 >= 6 && iy2 - iy1 >= 6)
                {
                    flagged.Add(a.SectionKey);
                    flagged.Add(b.SectionKey);
                }
            }
        }

        return flagged;
    }

    private static bool IsNonBlockingOverlay(string key) =>
        key.EndsWith("Shadow", StringComparison.OrdinalIgnoreCase) ||
        key.EndsWith("BG", StringComparison.OrdinalIgnoreCase) ||
        key.EndsWith("ImageBG", StringComparison.OrdinalIgnoreCase) ||
        key.EndsWith("BonusImage", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("HudDeathNotice", StringComparison.OrdinalIgnoreCase) ||
        key.StartsWith("Target", StringComparison.OrdinalIgnoreCase);

    public static (VdfSectionNode Root, HashSet<string> InheritedKeys) ResolveMergedRoot(string hudRoot, VdfDocument doc)
    {
        var inherited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var chain = new List<(VdfDocument Doc, bool IsBase)>();
        CollectBaseChain(hudRoot, doc, isBase: false, chain, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        // Base-first order
        chain.Reverse();

        var merged = new VdfSectionNode { Key = doc.PrimarySection?.Key ?? "Root" };
        var byKey = new Dictionary<string, VdfSectionNode>(StringComparer.OrdinalIgnoreCase);

        foreach (var (d, isBase) in chain)
        {
            var root = d.PrimarySection;
            if (root == null) continue;

            foreach (var sec in root.Sections)
            {
                if (!byKey.TryGetValue(sec.Key, out var target))
                {
                    target = CloneSectionShallow(sec);
                    byKey[sec.Key] = target;
                    merged.Children.Add(target);
                    if (isBase) inherited.Add(sec.Key);
                }
                else
                {
                    MergeSectionProperties(target, sec);
                    if (!isBase) inherited.Remove(sec.Key);
                }
            }
        }

        return (merged, inherited);
    }

    public static VdfSectionNode? MaterializeSectionFromBase(string hudRoot, VdfDocument doc, string sectionKey)
    {
        if (doc.PrimarySection == null || string.IsNullOrEmpty(hudRoot)) return null;
        var existing = doc.PrimarySection.FindSectionRecursive(sectionKey);
        if (existing != null) return existing;

        var (merged, _) = ResolveMergedRoot(hudRoot, doc);
        var mergedSec = merged.FindSectionRecursive(sectionKey);
        if (mergedSec == null) return null;

        var cloned = CloneSectionShallow(mergedSec);
        cloned.Parent = doc.PrimarySection;
        cloned.LeadingTrivia = "\r\n\r\n\t";
        cloned.BeforeOpenBraceTrivia = "\r\n\t";
        cloned.ClosingLeadingTrivia = "\r\n\t";
        cloned.KeyRaw = $"\"{cloned.Key}\"";
        doc.PrimarySection.Children.Add(cloned);
        return cloned;
    }

    private static void CollectBaseChain(
        string hudRoot,
        VdfDocument doc,
        bool isBase,
        List<(VdfDocument Doc, bool IsBase)> chain,
        HashSet<string> visited)
    {
        if (!string.IsNullOrEmpty(doc.FilePath) && !visited.Add(Path.GetFullPath(doc.FilePath)))
            return;

        chain.Add((doc, isBase));
        var currentDir = string.IsNullOrEmpty(doc.FilePath) ? hudRoot : (Path.GetDirectoryName(doc.FilePath) ?? hudRoot);

        foreach (var dir in doc.Directives)
        {
            if (!dir.Directive.Equals("#base", StringComparison.OrdinalIgnoreCase)) continue;
            var basePath = SchemeIndexer.ResolveBasePath(hudRoot, currentDir, dir.Path);
            if (basePath != null)
            {
                var baseDoc = VdfParser.ParseFile(basePath);
                CollectBaseChain(hudRoot, baseDoc, isBase: true, chain, visited);
            }
        }
    }

    private static VdfSectionNode CloneSectionShallow(VdfSectionNode src)
    {
        var clone = new VdfSectionNode { Key = src.Key, Line = src.Line, Column = src.Column };
        foreach (var node in src.Children)
        {
            if (node is VdfPropertyNode p)
            {
                clone.Children.Add(new VdfPropertyNode
                {
                    Key = p.Key, KeyRaw = p.KeyRaw, Value = p.Value, ValueRaw = p.ValueRaw,
                    Condition = p.Condition, Line = p.Line, Column = p.Column
                });
            }
            else if (node is VdfSectionNode s)
            {
                clone.Children.Add(CloneSectionShallow(s));
            }
        }
        return clone;
    }

    private static void MergeSectionProperties(VdfSectionNode target, VdfSectionNode overlay)
    {
        foreach (var p in overlay.Properties)
        {
            target.SetOrAddProperty(p.Key, p.Value, p.Condition);
        }
        foreach (var childSec in overlay.Sections)
        {
            var existing = target.FindSection(childSec.Key);
            if (existing == null)
                target.Children.Add(CloneSectionShallow(childSec));
            else
                MergeSectionProperties(existing, childSec);
        }
    }

    private static List<SolvedControlBox> SolveSectionChildren(
        VdfSectionNode parentSection,
        double parentW,
        double parentH,
        bool minmode,
        string platform,
        HashSet<string> inheritedKeys,
        string? sourceFilePath = null)
    {
        var rawBoxes = new List<RawControlState>();
        var byName = new Dictionary<string, RawControlState>(StringComparer.OrdinalIgnoreCase);

        foreach (var sec in parentSection.Sections)
        {
            if (IsVguiConditionalOrMetaSection(sec.Key))
                continue;
            if (!string.IsNullOrWhiteSpace(sec.Condition) && !VdfSectionNode.MatchesCondition(sec.Condition, platform))
                continue;

            var fieldName = sec.GetValue("fieldName", minmode, platform) ?? sec.Key;
            var controlName = sec.GetValue("ControlName", minmode, platform) ?? string.Empty;

            // Compute width & height first (handling o-prefixed aspect ratios like "o1.6" or "o0.628")
            var wideRaw = sec.GetValue("wide", minmode, platform);
            var tallRaw = sec.GetValue("tall", minmode, platform);
            double w;
            double h;
            if (!string.IsNullOrWhiteSpace(wideRaw) && wideRaw.Trim().StartsWith("o", StringComparison.OrdinalIgnoreCase))
            {
                h = ResolveAxisSize(tallRaw, parentH, 24, parentW);
                w = ResolveAxisSize(wideRaw, parentW, 60, h);
            }
            else
            {
                w = ResolveAxisSize(wideRaw, parentW, 60, parentH);
                h = ResolveAxisSize(tallRaw, parentH, 24, w);
            }
            double x = ResolveAxisPos(sec.GetValue("xpos", minmode, platform), parentW, w, 0);
            double y = ResolveAxisPos(sec.GetValue("ypos", minmode, platform), parentH, h, 0);

            int.TryParse(sec.GetValue("zpos", minmode, platform) ?? "0", out int zpos);
            bool visible = (sec.GetValue("visible", minmode, platform) ?? "1") != "0";
            bool enabled = (sec.GetValue("enabled", minmode, platform) ?? "1") != "0";
            int alpha = int.TryParse(sec.GetValue("Alpha", minmode, platform) ?? "255", out int a) ? a : 255;

            var state = new RawControlState
            {
                Section = sec,
                SectionKey = sec.Key,
                FieldName = fieldName,
                ControlName = controlName,
                X = x,
                Y = y,
                W = w,
                H = h,
                ZPos = zpos,
                Visible = visible,
                Enabled = enabled,
                Alpha = alpha,
                PinToSibling = sec.GetValue("pin_to_sibling", minmode, platform),
                PinCornerToSibling = ParseCorner(sec.GetValue("pin_corner_to_sibling", minmode, platform)),
                PinToSiblingCorner = ParseCorner(sec.GetValue("pin_to_sibling_corner", minmode, platform)),
                IsInherited = inheritedKeys.Contains(sec.Key)
            };

            rawBoxes.Add(state);
            byName[sec.Key] = state;
            byName[fieldName] = state;
        }

        // Resolve pin_to_sibling (up to 4 passes for chained pins)
        var resolved = new HashSet<RawControlState>();
        for (int pass = 0; pass < 4; pass++)
        {
            foreach (var item in rawBoxes)
            {
                if (resolved.Contains(item) || string.IsNullOrWhiteSpace(item.PinToSibling))
                    continue;

                if (byName.TryGetValue(item.PinToSibling, out var sibling))
                {
                    if (!string.IsNullOrWhiteSpace(sibling.PinToSibling) && !resolved.Contains(sibling) && pass < 3)
                        continue;

                    var (sx, sy) = GetCornerPoint(sibling.X, sibling.Y, sibling.W, sibling.H, item.PinToSiblingCorner);
                    var (ox, oy) = GetCornerOffset(item.W, item.H, item.PinCornerToSibling);
                    // In TF2 VGUI, xpos/ypos acts as offset from the pinned sibling corner
                    item.X = sx - ox - item.X;
                    item.Y = sy - oy - item.Y;
                    resolved.Add(item);
                }
            }
        }

        var result = new List<SolvedControlBox>(rawBoxes.Count);
        foreach (var item in rawBoxes.OrderBy(b => b.ZPos))
        {
            var sec = item.Section;
            var children = sec.Sections.Any()
                ? SolveSectionChildren(sec, Math.Max(1, item.W), Math.Max(1, item.H), minmode, platform, inheritedKeys, sourceFilePath)
                : [];

            var paintBgRaw = sec.GetValue("paintbackground", minmode, platform);
            bool paintBg = string.IsNullOrWhiteSpace(paintBgRaw) || paintBgRaw == "1" ||
                           paintBgRaw.Equals("true", StringComparison.OrdinalIgnoreCase);
            var paintBorderRaw = sec.GetValue("paintborder", minmode, platform);
            bool paintBorder = string.IsNullOrWhiteSpace(paintBorderRaw) || paintBorderRaw == "1" ||
                               paintBorderRaw.Equals("true", StringComparison.OrdinalIgnoreCase);
            var subImageSec = sec.FindSection("SubImage");
            var imagePath = sec.GetValue("image", minmode, platform) ?? subImageSec?.GetValue("image", minmode, platform);
            var drawColorRaw = sec.GetValue("drawcolor", minmode, platform)
                               ?? sec.GetValue("image_drawcolor", minmode, platform)
                               ?? subImageSec?.GetValue("drawcolor", minmode, platform);
            var defaultFgRaw = sec.GetValue("defaultFgColor_override", minmode, platform);
            var defaultBgRaw = sec.GetValue("defaultBgColor_override", minmode, platform);

            int drawCW = int.TryParse(sec.GetValue("draw_corner_width", minmode, platform), out var dcw) ? dcw : -1;
            int drawCH = int.TryParse(sec.GetValue("draw_corner_height", minmode, platform), out var dch) ? dch : -1;

            result.Add(new SolvedControlBox(
                item.SectionKey,
                item.FieldName,
                item.ControlName,
                item.X,
                item.Y,
                item.W,
                item.H,
                item.ZPos,
                item.Visible,
                item.Enabled,
                item.Alpha,
                sec.GetValue("fillcolor", minmode, platform),
                sec.GetValue("fgcolor_override", minmode, platform)
                    ?? sec.GetValue("fgcolor", minmode, platform)
                    ?? defaultFgRaw,
                sec.GetValue("bgcolor_override", minmode, platform)
                    ?? sec.GetValue("bgcolor", minmode, platform)
                    ?? defaultBgRaw,
                sec.GetValue("labelText", minmode, platform),
                sec.GetValue("font", minmode, platform),
                sec.GetValue("textAlignment", minmode, platform),
                imagePath,
                item.PinToSibling,
                item.IsInherited,
                sec.Line,
                children,
                sourceFilePath,
                sec.GetValue("border", minmode, platform) ?? sec.GetValue("border_default", minmode, platform),
                sec.GetValue("teambg_2", minmode, platform),
                sec.GetValue("teambg_3", minmode, platform),
                (int)ParseDouble(sec.GetValue("textinsetx", minmode, platform) ?? "0", 0),
                (int)ParseDouble(sec.GetValue("textinsety", minmode, platform) ?? "0", 0),
                paintBg,
                0,
                0,
                paintBorder,
                drawColorRaw,
                (int)ParseDouble(sec.GetValue("src_corner_width", minmode, platform) ?? "0", 0),
                (int)ParseDouble(sec.GetValue("src_corner_height", minmode, platform) ?? "0", 0),
                defaultFgRaw,
                defaultBgRaw,
                drawCW,
                drawCH));
        }

        return result;
    }

    private static bool IsEngineToggledConditionIcon(string key) =>
        key.Equals("RecIndicator", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("HealthDeathWarning", StringComparison.OrdinalIgnoreCase) ||
        (key.StartsWith("PlayerStatus", StringComparison.OrdinalIgnoreCase) &&
         !key.Contains("Health", StringComparison.OrdinalIgnoreCase));

    private static bool IsVguiConditionalOrMetaSection(string key) =>
        key.StartsWith("if_", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("Colors", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("Fonts", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("Borders", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("model", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("animation", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("button_kv", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("SaxxySettings", StringComparison.OrdinalIgnoreCase);

    public static double ResolveAxisSize(string? expr, double parentSize, double fallback, double otherAxisSize = 0)
    {
        if (string.IsNullOrWhiteSpace(expr)) return fallback;
        var s = expr.Trim().ToLowerInvariant();

        if (s.StartsWith('f'))
        {
            double offset = ParseDouble(s[1..], 0);
            return Math.Max(0, parentSize - offset);
        }
        if (s.StartsWith('p'))
        {
            double pct = ParseDouble(s[1..], 1);
            return parentSize * pct;
        }
        if (s.StartsWith('o'))
        {
            double mult = ParseDouble(s[1..], 1);
            return (otherAxisSize > 0 ? otherAxisSize : parentSize) * mult;
        }
        return ParseDouble(s, fallback);
    }

    public static double ResolveAxisPos(string? expr, double parentSize, double selfSize, double fallback)
    {
        if (string.IsNullOrWhiteSpace(expr)) return fallback;
        var s = expr.Trim().ToLowerInvariant();

        if (s.StartsWith("cs", StringComparison.Ordinal))
        {
            double mult = ParseDouble(s[2..], -0.5);
            return (parentSize / 2.0) + (mult * selfSize);
        }
        if (s.StartsWith('c'))
        {
            double offset = ParseDouble(s[1..], 0);
            return (parentSize / 2.0) + offset;
        }
        if (s.StartsWith("rs", StringComparison.Ordinal))
        {
            double mult = ParseDouble(s[2..], 1.0);
            return parentSize - (mult * selfSize);
        }
        if (s.StartsWith('r'))
        {
            double offset = ParseDouble(s[1..], 0);
            return parentSize - offset;
        }
        if (s.StartsWith('p'))
        {
            double pct = ParseDouble(s[1..], 0);
            return parentSize * pct;
        }
        return ParseDouble(s, fallback);
    }

    public static string FormatCoordinatePreservingAnchor(string? existingExpr, double newPixelValue, double parentSize, double selfSize)
    {
        var s = (existingExpr ?? string.Empty).Trim().ToLowerInvariant();
        if (s.StartsWith('c') && !s.StartsWith("cs", StringComparison.Ordinal))
        {
            int delta = (int)Math.Round(newPixelValue - (parentSize / 2.0));
            return $"c{delta}";
        }
        if (s.StartsWith('r') && !s.StartsWith("rs", StringComparison.Ordinal))
        {
            int delta = (int)Math.Round(parentSize - newPixelValue);
            return $"r{delta}";
        }
        return ((int)Math.Round(newPixelValue)).ToString(CultureInfo.InvariantCulture);
    }

    private static (double X, double Y) GetCornerPoint(double x, double y, double w, double h, int corner) => corner switch
    {
        0 => (x, y),
        1 => (x + w, y),
        2 => (x, y + h),
        3 => (x + w, y + h),
        4 => (x + w / 2.0, y),
        5 => (x + w / 2.0, y + h),
        6 => (x, y + h / 2.0),
        7 => (x + w, y + h / 2.0),
        _ => (x, y)
    };

    private static (double Ox, double Oy) GetCornerOffset(double w, double h, int corner) => corner switch
    {
        0 => (0, 0),
        1 => (w, 0),
        2 => (0, h),
        3 => (w, h),
        4 => (w / 2.0, 0),
        5 => (w / 2.0, h),
        6 => (0, h / 2.0),
        7 => (w, h / 2.0),
        _ => (0, 0)
    };

    private static int ParseCorner(string? val)
    {
        if (string.IsNullOrWhiteSpace(val)) return 0;
        if (int.TryParse(val.Trim(), out int num)) return num;
        return val.Trim().ToUpperInvariant() switch
        {
            "PIN_TOPLEFT" => 0,
            "PIN_TOPRIGHT" => 1,
            "PIN_BOTTOMLEFT" => 2,
            "PIN_BOTTOMRIGHT" => 3,
            "PIN_CENTER_TOP" => 4,
            "PIN_CENTER_BOTTOM" => 5,
            "PIN_CENTER_LEFT" => 6,
            "PIN_CENTER_RIGHT" => 7,
            _ => 0
        };
    }

    private static double ParseDouble(string s, double fallback)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : fallback;
    }

    private sealed class RawControlState
    {
        public required VdfSectionNode Section { get; init; }
        public required string SectionKey { get; init; }
        public required string FieldName { get; init; }
        public required string ControlName { get; init; }
        public double X { get; set; }
        public double Y { get; set; }
        public double W { get; set; }
        public double H { get; set; }
        public int ZPos { get; set; }
        public bool Visible { get; set; }
        public bool Enabled { get; set; }
        public int Alpha { get; set; }
        public string? PinToSibling { get; set; }
        public int PinCornerToSibling { get; set; }
        public int PinToSiblingCorner { get; set; }
        public bool IsInherited { get; set; }
    }
}
