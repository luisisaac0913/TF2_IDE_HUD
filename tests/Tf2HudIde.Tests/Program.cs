using System.Diagnostics;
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
using Tf2HudIde.Core.Updates;
using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.Tests;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    public static int Main()
    {
        var templateRoot = Path.GetFullPath(@"c:\Users\luisi\Downloads\tf2-hud-ide\templates\toonhud-base");
        Assert(Directory.Exists(templateRoot), $"Template root exists: {templateRoot}");

        RunSuite("VdfRoundTripTests (311 .res + .vdf + animations)", () => TestVdfRoundTrip(templateRoot));
        RunSuite("VdfSurgicalEditTests (preserve comments & conditionals)", () => TestSurgicalEdits(templateRoot));
        RunSuite("SchemeAndGuideTests (#base, G_* tokens, crosshairs, diff)", () => TestSchemeAndGuide(templateRoot));
        RunSuite("VguiSolverTests (480p math, minmode, #base, pin_to_sibling)", () => TestVguiSolver(templateRoot));
        RunSuite("ProjectManagerTests (Start Hub, info.vdf naming, Basic vs Advanced)", () => TestProjectManager(templateRoot));
        RunSuite("UndoStackTests (per-file Undo/Redo)", TestUndoStack);
        RunSuite("VtfDecoderTests (DXT5 64x64 & 128x128)", () => TestVtfDecoder(templateRoot));
        RunSuite("ExporterAndPresetsTests (ZIP, Diff, Presets lossless)", () => TestExporterAndPresets(templateRoot));
        RunSuite("HudGroupingAndCompositeTests (Shadow group move, font+box scale, composite HUD)", () => TestHudGroupingAndComposite(templateRoot));
        RunSuite("StudioV3AndAiActionsTests (Palettes, .ttf fonts, single restore, overlaps, AI BYOK)", () => TestStudioV3AndAiActions(templateRoot));
        RunSuite("LauncherAndUpdaterTests (CLI launch options, GitHub commits/releases, HUD git init)", () => TestLauncherAndUpdater(templateRoot));
        RunSuite("Tf2FidelityAndAssetsTests (VPK reader, VTF encoder, Anim sim, Scoreboard/Menu presets, WAV)", () => TestTf2FidelityAndAssets(templateRoot));
        RunSuite("NextLevelRenderingTests (Borders, VGUI properties, TF2 localization, VPK sprites)", () => TestNextLevelRendering(templateRoot));
        RunSuite("CreatorStudioV5Tests (Minimal starter, Unified blocks, 4 Master Colors, Property intersection, 3D Models & VPK)", () => TestCreatorStudioV5(templateRoot));
        RunSuite("WhatIfAdversarialTests (Edge cases, corrupt inputs, empty workspace, security & recovery)", () => TestWhatIfAdversarial(templateRoot));

        Console.WriteLine();
        Console.WriteLine($"TOTAL: {_passed} passed, {_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }

    private static void TestVdfRoundTrip(string root)
    {
        var resFiles = Directory.GetFiles(root, "*.res", SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(root, "*.vdf", SearchOption.TopDirectoryOnly))
            .ToList();

        Assert(resFiles.Count >= 311, $"Expected >= 311 .res/.vdf files, found {resFiles.Count}");

        int exactMatches = 0;
        foreach (var file in resFiles)
        {
            var bytes = File.ReadAllBytes(file);
            var hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            var original = hasBom
                ? System.Text.Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3)
                : System.Text.Encoding.UTF8.GetString(bytes);

            var doc = VdfParser.ParseFile(file);
            var serialized = doc.ToText();

            if (!string.Equals(original, serialized, StringComparison.Ordinal))
            {
                int diffIdx = FirstDiffIndex(original, serialized);
                Assert(false, $"Round-trip mismatch in {Path.GetRelativePath(root, file)} at char {diffIdx}: " +
                              $"orig='{Excerpt(original, diffIdx)}' vs ser='{Excerpt(serialized, diffIdx)}'");
            }
            else
            {
                exactMatches++;
            }
        }
        Console.WriteLine($"  Exact VDF round-trip verified on {exactMatches}/{resFiles.Count} files.");

        var animPath = Path.Combine(root, "scripts", "toonhudanimations.txt");
        var animOrig = File.ReadAllText(animPath);
        var animDoc = HudAnimationsParser.ParseFile(animPath);
        Assert(animDoc.Events.Count >= 10, $"Expected >= 10 animation events, got {animDoc.Events.Count}");
        Assert(string.Equals(animOrig, animDoc.ToText(), StringComparison.Ordinal),
            "Exact round-trip failed for toonhudanimations.txt");
        Console.WriteLine($"  Exact animation round-trip verified ({animDoc.Events.Count} events).");
    }

    private static void TestSurgicalEdits(string root)
    {
        var healthPath = Path.Combine(root, "resource", "ui", "hudplayerhealth.res");
        var doc = VdfParser.ParseFile(healthPath);
        var xh1 = doc.PrimarySection?.FindSection("Crosshair1");
        Assert(xh1 != null, "Crosshair1 section exists");
        xh1!.SetOrAddProperty("wide", "36");
        var updated = doc.ToText();
        Assert(updated.Contains("\"36\" // Crosshair1 size", StringComparison.Ordinal),
            "Inline comment '// Crosshair1 size' preserved after surgical edit");

        // Verify G_PlayerStatusHealthValue position edit round-trips cleanly
        var healthVal = doc.PrimarySection?.FindSection("G_PlayerStatusHealthValue");
        Assert(healthVal != null, "G_PlayerStatusHealthValue exists");
        healthVal!.SetOrAddProperty("xpos", "c-100");
        healthVal.SetOrAddProperty("ypos", "r140");
        var reparsed = VdfParser.Parse(doc.ToText(), healthPath);
        var reparsedVal = reparsed.PrimarySection?.FindSection("G_PlayerStatusHealthValue");
        Assert(reparsedVal?.GetValue("xpos") == "c-100" && reparsedVal?.GetValue("ypos") == "r140",
            "G_PlayerStatusHealthValue position persisted after reparse");

        var fontsPath = Path.Combine(root, "resource", "clientscheme_fonts.res");
        var fontsDoc = VdfParser.ParseFile(fontsPath);
        var slash = fontsDoc.PrimarySection?.FindSection("Fonts")?.FindSection("G_Slash")?.FindSection("1");
        Assert(slash != null, "G_Slash/1 exists");
        var winTall = slash!.GetValue("tall", false, "WINDOWS");
        var posixTall = slash.GetValue("tall", false, "POSIX");
        Assert(winTall == "23", $"Expected WINDOWS tall=23, got {winTall}");
        Assert(posixTall == "37", $"Expected POSIX tall=37, got {posixTall}");
    }

    private static void TestSchemeAndGuide(string root)
    {
        var scheme = SchemeIndexer.Build(root);
        Assert(scheme.Colors.ContainsKey("G_Highlight"), "Indexed G_Highlight color");
        Assert(scheme.Colors.ContainsKey("G_HealthValue"), "Indexed G_HealthValue color");
        Assert(scheme.Fonts.ContainsKey("G_MenuArrowBig"), "Indexed G_MenuArrowBig font");
        Assert(scheme.Borders.ContainsKey("G_HealthBorder"), "Indexed G_HealthBorder border");
        Assert(scheme.CustomFontFiles.Count == 11, $"Expected 11 .ttf files, got {scheme.CustomFontFiles.Count}");

        var tempProj = Path.Combine(Path.GetTempPath(), "tf2hud_test_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Tf2HudIde.Core.Bridge.Tf2CustomDeployer.CopyTemplateToWorkspace(root, tempProj);
            var guide = new HudGuideService(root);
            Assert(!guide.IsFileModifiedVsBase(tempProj, "resource/clientscheme_colors.res"),
                "Fresh copy should have zero diff vs base");

            var colors = guide.ExtractToonColorTokens(tempProj);
            Assert(colors.Count > 20, $"Extracted {colors.Count} G_* tokens");

            var crosshairs = guide.ExtractCrosshairTokens(tempProj);
            Assert(crosshairs.Count == 3, $"Expected 3 crosshairs, got {crosshairs.Count}");

            // Modify a color and verify diff + restore
            var colorsFile = Path.Combine(tempProj, "resource", "clientscheme_colors.res");
            var doc = VdfParser.ParseFile(colorsFile);
            doc.PrimarySection!.FindSection("Colors")!.SetOrAddProperty("G_Highlight", "0 255 0 255");
            File.WriteAllText(colorsFile, doc.ToText());

            Assert(guide.IsFileModifiedVsBase(tempProj, "resource/clientscheme_colors.res"),
                "Modified colors file detected vs base");
            Assert(guide.RestoreFileFromBase(tempProj, "resource/clientscheme_colors.res"),
                "RestoreFileFromBase succeeded");
            Assert(!guide.IsFileModifiedVsBase(tempProj, "resource/clientscheme_colors.res"),
                "Restored file matches base again");
        }
        finally
        {
            if (Directory.Exists(tempProj)) Directory.Delete(tempProj, recursive: true);
        }
    }

    private static void TestVguiSolver(string root)
    {
        // Unit math checks
        double vw169 = VguiLayoutSolver.GetVirtualWidth(16.0 / 9.0);
        Assert(Math.Abs(vw169 - 853.3333) < 0.1, $"16:9 virtual width ~853.33, got {vw169}");
        Assert(Math.Abs(VguiLayoutSolver.ResolveAxisPos("cs-0.5", 800, 24, 0) - 388) < 0.01, "cs-0.5 math");
        Assert(Math.Abs(VguiLayoutSolver.ResolveAxisSize("f0", 800, 0) - 800) < 0.01, "f0 math");
        Assert(Math.Abs(VguiLayoutSolver.ResolveAxisPos("c-4", 800, 8, 0) - 396) < 0.01, "c-4 math");

        // Solve HudPlayerHealth.res
        var healthDoc = VdfParser.ParseFile(Path.Combine(root, "resource", "ui", "hudplayerhealth.res"));
        var boxes = VguiLayoutSolver.SolveDocument(root, healthDoc, 16.0 / 9.0, minmode: false);
        var xh1 = boxes.FirstOrDefault(b => b.SectionKey == "Crosshair1");
        Assert(xh1 != null && !xh1.Visible, "Crosshair1 solved and initially hidden");
        var hit = boxes.FirstOrDefault(b => b.SectionKey == "Hitmarker");
        Assert(hit != null && Math.Abs(hit.X - (vw169 / 2.0 - 4.0)) < 0.1, "Hitmarker c-4 solved accurately");

        // Solve #base inheritance (cleaver meter inherits HudItemEffectMeter.res)
        var cleaverDoc = VdfParser.ParseFile(Path.Combine(root, "resource", "ui", "huditemeffectmeter_cleaver.res"));
        var cleaverBoxes = VguiLayoutSolver.SolveDocument(root, cleaverDoc);
        Assert(cleaverBoxes.Any(b => b.IsInheritedFromBase), "Inherited #base controls detected in cleaver meter");

        // Solve pin_to_sibling
        var loadoutDoc = VdfParser.ParseFile(Path.Combine(root, "resource", "ui", "charinfoloadoutsubpanel.res"));
        var loadoutBoxes = VguiLayoutSolver.SolveDocument(root, loadoutDoc);
        Assert(loadoutBoxes.Any(b => !string.IsNullOrEmpty(b.PinToSibling)), "pin_to_sibling resolved in loadout panel");
    }

    private static void TestProjectManager(string root)
    {
        var tempIde = Path.Combine(Path.GetTempPath(), "tf2ide_mgr_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(tempIde);
            var mgr = new HudProjectManager(tempIde);
            var dest = Path.Combine(tempIde, "projects", "MiHudDePrueba");

            var (ok, _, rec) = mgr.CreateNewHudProject(root, dest, "MiHudDePrueba", HudEditorMode.BasicVisual);
            Assert(ok && rec != null, "CreateNewHudProject succeeded");
            Assert(rec!.Mode == HudEditorMode.BasicVisual, "Saved mode is BasicVisual");

            var infoDoc = VdfParser.ParseFile(Path.Combine(dest, "info.vdf"));
            Assert(infoDoc.PrimarySection?.Key == "MiHudDePrueba", "info.vdf updated with new HUD name");
            Assert(infoDoc.PrimarySection?.GetValue("ui_version") == "3", "ui_version 3 preserved in info.vdf");

            var recent = mgr.LoadRecentProjects();
            Assert(recent.Count == 1 && recent[0].Name == "MiHudDePrueba", "Recent projects persisted");

            mgr.SetProjectMode(dest, HudEditorMode.AdvancedCode);
            Assert(mgr.GetProjectMode(dest) == HudEditorMode.AdvancedCode, "Project mode switched and persisted");
        }
        finally
        {
            if (Directory.Exists(tempIde)) Directory.Delete(tempIde, recursive: true);
        }
    }

    private static void TestUndoStack()
    {
        var stack = new DocumentUndoStack();
        var file = "c:\\fake\\hudplayerhealth.res";
        stack.EnsureInitialized(file, "v0");
        Assert(!stack.CanUndo(file), "Cannot undo initially");

        stack.PushSnapshot(file, "v1");
        stack.PushSnapshot(file, "v2");
        Assert(stack.CanUndo(file), "Can undo after pushing snapshots");
        Assert(stack.Undo(file, "v2") == "v1", "Undo returns v1");
        Assert(stack.Undo(file, "v1") == "v0", "Undo returns v0");
        Assert(stack.Redo(file, "v0") == "v1", "Redo returns v1");
    }

    private static void TestVtfDecoder(string root)
    {
        var xhair = Path.Combine(root, "materials", "vgui", "replay", "thumbnails", "xhairs", "xhair1.vtf");
        var img1 = VtfDecoder.DecodeFile(xhair);
        Assert(img1 != null, "Decoded xhair1.vtf");
        Assert(img1!.Width == 64 && img1.Height == 64, $"xhair1.vtf 64x64, got {img1.Width}x{img1.Height}");
        Assert(img1.Bgra32Pixels.Length == 64 * 64 * 4, "xhair1.vtf pixel buffer length matches BGRA32");

        var hit = Path.Combine(root, "materials", "vgui", "replay", "thumbnails", "hitmarker_red.vtf");
        var img2 = VtfDecoder.DecodeFile(hit);
        Assert(img2 != null && img2.Width == 128 && img2.Height == 128, "Decoded hitmarker_red.vtf 128x128");
    }

    private static void TestExporterAndPresets(string root)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "tf2exp_" + Guid.NewGuid().ToString("N")[..8]);
        var zipPath = Path.Combine(Path.GetTempPath(), "tf2exp_" + Guid.NewGuid().ToString("N")[..8] + ".zip");
        try
        {
            var mgr = new HudProjectManager(tempDir);
            var proj = Path.Combine(tempDir, "TestHud");
            mgr.CreateNewHudProject(root, proj, "TestHud", HudEditorMode.BasicVisual);

            var msg = HudLayoutPresets.ApplyPreset(proj, HudPresetKind.CompetitiveCentered);
            Assert(msg.Contains("Competitivo"), "Preset applied message");

            var healthText = File.ReadAllText(Path.Combine(proj, "resource", "ui", "hudplayerhealth.res"));
            Assert(healthText.Contains("\"c-195\""), "Competitive preset updated xpos");
            Assert(healthText.Contains("// Crosshair1 size"), "Preset preserved inline VDF comments");

            var baseText = File.ReadAllText(Path.Combine(root, "resource", "ui", "hudplayerhealth.res"));
            var diff = HudExporter.ComputeLineDiff(baseText, healthText);
            Assert(diff.Any(d => d.Kind == DiffLineKind.Added), "Diff detected added lines");

            var (ok, count, _) = HudExporter.ExportToZip(proj, zipPath);
            Assert(ok && count >= 490 && File.Exists(zipPath), $"Exported {count} files to ZIP");
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
            if (File.Exists(zipPath)) File.Delete(zipPath);
        }
    }

    private static void TestHudGroupingAndComposite(string root)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "tf2grp_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var mgr = new HudProjectManager(tempDir);
            var proj = Path.Combine(tempDir, "GrpHud");
            mgr.CreateNewHudProject(root, proj, "GrpHud", HudEditorMode.BasicVisual);

            var healthPath = Path.Combine(proj, "resource", "ui", "hudplayerhealth.res");
            var doc = VdfParser.ParseFile(healthPath);
            var rootSec = doc.PrimarySection!;

            var group = HudControlGrouping.FindLinkedGroupKeys(rootSec, "G_PlayerStatusHealthValue");
            Assert(group.Contains("G_PlayerStatusHealthValue") && group.Contains("G_PlayerStatusHealthValueShadow"),
                "Group includes G_PlayerStatusHealthValue and G_PlayerStatusHealthValueShadow");
            Assert(HudControlGrouping.FindPrimaryControlKey(rootSec, "G_PlayerStatusHealthValueShadow") == "G_PlayerStatusHealthValue",
                "Clicking shadow resolves back to primary control");

            double vw = VguiLayoutSolver.GetVirtualWidth(16.0 / 9.0);
            HudControlGrouping.MoveControlGroup(rootSec, "G_PlayerStatusHealthValue", 20, -10, vw, 480, false);
            Assert(rootSec.FindSection("G_PlayerStatusHealthValue")?.GetValue("xpos") == "c-204", "Primary xpos shifted by +20");
            Assert(rootSec.FindSection("G_PlayerStatusHealthValueShadow")?.GetValue("xpos") == "c-202", "Shadow xpos shifted by +20 preserving +2px offset");

            HudControlGrouping.ScaleControlGroupAndFont(proj, rootSec, "G_PlayerStatusHealthValue", 1.2, vw, 480, false);
            Assert(rootSec.FindSection("G_PlayerStatusHealthValue")?.GetValue("wide") == "149", "Primary wide scaled by 1.2x");
            Assert(rootSec.FindSection("G_PlayerStatusHealthValueShadow")?.GetValue("wide") == "149", "Shadow wide scaled by 1.2x");

            var composite = VguiLayoutSolver.SolveCompositeHud(proj, 16.0 / 9.0, false);
            Assert(composite.Any(b => b.SectionKey == "G_PlayerStatusHealthValue" && b.SourceFilePath != null),
                "Composite HUD includes health with SourceFilePath");
            Assert(composite.Any(b => b.SectionKey == "AmmoInClip" && b.SourceFilePath != null),
                "Composite HUD includes ammo with SourceFilePath");
            Assert(composite.Any(b => b.SectionKey == "DamageAccountValue"),
                "Composite HUD includes DamageAccountValue");
            Assert(composite.Any(b => b.SectionKey == "HudDeathNotice"),
                "Composite HUD includes HudDeathNotice (Killfeed)");
            Assert(!composite.Any(b => b.SectionKey == "IndividualChargesLabel" || b.SectionKey.StartsWith("Crosshair", StringComparison.OrdinalIgnoreCase)),
                "Composite HUD omits noisy Vaccinator/Crosshair overlays");

            // Regression: Killfeed (HudDeathNotice) must stay where moved left instead of snapping back right
            var layoutPath = Path.Combine(proj, "scripts", "hudlayout.res");
            var layoutDoc = VdfParser.ParseFile(layoutPath);
            double kfBeforeX = composite.First(b => b.SectionKey == "HudDeathNotice").X;
            HudControlGrouping.MoveControlGroup(layoutDoc.PrimarySection!, "HudDeathNotice", -150, 20, vw, 480, false);
            File.WriteAllText(layoutPath, layoutDoc.ToText());
            var compositeAfterKf = VguiLayoutSolver.SolveCompositeHud(proj, 16.0 / 9.0, false);
            double kfAfterX = compositeAfterKf.First(b => b.SectionKey == "HudDeathNotice").X;
            Assert(Math.Abs((kfBeforeX - 150) - kfAfterX) < 1.5,
                $"HudDeathNotice moved left without snapping back ({kfBeforeX} -> {kfAfterX})");

            // Regression: [$WIN32] conditional coordinates update in-place instead of being shadowed
            var condVdf = VdfParser.Parse("\"Root\" { \"Item\" { \"xpos\" \"100\" [$WIN32] \"ypos\" \"20\" [$WIN32] \"wide\" \"40\" \"tall\" \"20\" } }", "cond.res");
            HudControlGrouping.MoveControlGroup(condVdf.PrimarySection!, "Item", -30, 15, vw, 480, false);
            Assert(condVdf.PrimarySection!.FindSectionRecursive("Item")!.GetValue("xpos", false, "WINDOWS") == "70",
                "Conditional [$WIN32] xpos updated in place (-30)");
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                foreach (var f in Directory.GetFiles(tempDir, "*", SearchOption.AllDirectories))
                    File.SetAttributes(f, FileAttributes.Normal);
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private static void TestStudioV3AndAiActions(string root)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "tf2v3_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var mgr = new HudProjectManager(tempDir);
            var proj = Path.Combine(tempDir, "StudioV3Hud");
            mgr.CreateNewHudProject(root, proj, "StudioV3Hud", HudEditorMode.BasicVisual);

            // 1. Palettes + Export/Import JSON theme
            var palMsg = HudThemePresets.ApplyColorPalette(proj, HudColorPaletteKind.CyberNeon);
            Assert(palMsg.Contains("Cyber", StringComparison.OrdinalIgnoreCase), "Applied CyberNeon palette");
            var scheme = SchemeIndexer.Build(proj);
            Assert(scheme.Colors["G_Highlight"].R == 217 && scheme.Colors["G_Highlight"].G == 70, "CyberNeon updated G_Highlight");

            var themeJson = Path.Combine(tempDir, "my-theme.json");
            HudThemePresets.ExportThemeJson(proj, themeJson, "CyberTest");
            Assert(File.Exists(themeJson), "Exported lightweight theme JSON");

            // 2. Fonts service + custom TTF import
            int fontSlots = HudFontService.SetPrimaryHudFont(proj, "Montserrat");
            Assert(fontSlots > 0 && string.Equals(HudFontService.GetCurrentPrimaryFont(proj), "Montserrat", StringComparison.OrdinalIgnoreCase),
                "SetPrimaryHudFont updated Primary font entries");

            var dummyTtf = Path.Combine(tempDir, "MyArenaFont.ttf");
            File.WriteAllBytes(dummyTtf, [0, 1, 0, 0]);
            var (relTtf, _) = HudFontService.ImportAndApplyCustomTtf(proj, dummyTtf, "MyArenaFont");
            Assert(relTtf == "resource/fonts/MyArenaFont.ttf" && File.Exists(Path.Combine(proj, "resource", "fonts", "MyArenaFont.ttf")),
                "Copied custom .ttf to resource/fonts/");
            var fontsText = File.ReadAllText(Path.Combine(proj, "resource", "clientscheme_fonts.res"));
            Assert(fontsText.Contains("resource/fonts/MyArenaFont.ttf", StringComparison.Ordinal),
                "Registered custom font in CustomFontFiles");

            // Import previous theme JSON back -> restores Komika Axis + CyberNeon G_Highlight
            HudThemePresets.ImportThemeJson(proj, themeJson);
            Assert(string.Equals(HudFontService.GetCurrentPrimaryFont(proj), "Komika Axis", StringComparison.OrdinalIgnoreCase),
                "Theme JSON import restored Komika Axis");

            // 3. Single control restore leaves sibling controls untouched
            var healthPath = Path.Combine(proj, "resource", "ui", "hudplayerhealth.res");
            var hDoc = VdfParser.ParseFile(healthPath);
            hDoc.PrimarySection!.FindSection("G_PlayerStatusHealthValue")!.SetOrAddProperty("xpos", "c+50");
            hDoc.PrimarySection.FindSection("PlayerStatusHealthImage")!.SetOrAddProperty("xpos", "300");
            File.WriteAllText(healthPath, hDoc.ToText());

            int restored = HudControlGrouping.RestoreSingleControlFromBase(root, proj, "resource/ui/hudplayerhealth.res", "G_PlayerStatusHealthValue");
            Assert(restored >= 1, "RestoreSingleControlFromBase restored at least primary control");
            var afterDoc = VdfParser.ParseFile(healthPath);
            Assert(afterDoc.PrimarySection!.FindSection("G_PlayerStatusHealthValue")!.GetValue("xpos") != "c+50",
                "Restored G_PlayerStatusHealthValue to base xpos");
            Assert(afterDoc.PrimarySection.FindSection("PlayerStatusHealthImage")!.GetValue("xpos") == "300",
                "Unrelated PlayerStatusHealthImage kept custom xpos");

            // 4. Overlap & out-of-bounds detection
            var boxA = new SolvedControlBox("HealthBox", "HealthBox", "CExLabel", 100, 100, 80, 40, 1, true, true, 255, null, null, null, null, null, null, null, null, false, 1, [], "a.res");
            var boxB = new SolvedControlBox("AmmoBox", "AmmoBox", "CExLabel", 130, 110, 80, 40, 1, true, true, 255, null, null, null, null, null, null, null, null, false, 1, [], "b.res");
            var boxOff = new SolvedControlBox("OffBox", "OffBox", "CExLabel", -40, 100, 40, 20, 1, true, true, 255, null, null, null, null, null, null, null, null, false, 1, [], "c.res");
            var flagged = VguiLayoutSolver.DetectOverlapsAndOutOfBounds([boxA, boxB, boxOff], 853, 480);
            Assert(flagged.Contains("HealthBox") && flagged.Contains("AmmoBox") && flagged.Contains("OffBox"),
                "Detected overlapping boxes across files and out-of-bounds control");

            // 5. AI Config Store + Action Parser + Safe Executor
            var cfgPath = Path.Combine(tempDir, "ai-config.json");
            var store = new AiConfigStore(cfgPath);
            store.Save(new AiSettings(AiProviderKind.OpenAiCompatible, "https://api.openai.com/v1/chat/completions", "gpt-4o-mini", "sk-test-secret", true));
            var loadedCfg = store.Load();
            Assert(loadedCfg.ApiKey == "sk-test-secret" && loadedCfg.AutoApplyActions, "AiConfigStore round-tripped settings outside HUD dir");
            Assert(!Directory.GetFiles(proj, "*ai-config*", SearchOption.AllDirectories).Any(), "No AI config inside HUD folder");

            var sampleReply = """
                Ajustando el HUD ahora:
                ```hud-actions
                [
                  { "type": "set_color_token", "colorToken": "G_Highlight", "rgba": "10 20 30 255", "summary": "Color [test]" },
                  { "type": "set_control_property", "targetFile": "../../outside.res", "controlKey": "Bad", "propertyKey": "xpos", "propertyValue": "0" },
                  { "type": "move_group", "targetFile": "resource/ui/hudplayerhealth.res", "controlKey": "G_PlayerStatusHealthValue", "deltaX": 12, "deltaY": 0, "summary": "Mover +12" }
                ]
                ```
                """;
            var parsedActions = AiAssistantService.ParseProposedActions(sampleReply);
            Assert(parsedActions.Count == 3 && parsedActions[0].Summary == "Color [test]",
                "Parsed 3 proposed actions preserving brackets inside strings");
            var execRes = AiHudActionExecutor.ExecuteActions(proj, parsedActions);
            Assert(execRes.AppliedCount == 2, "Executed 2 safe actions and blocked path traversal");
            Assert(SchemeIndexer.Build(proj).Colors["G_Highlight"].R == 10, "AI action updated G_Highlight");

            bool rejectedInvalidScheme = false;
            try
            {
                AiAssistantService.SendChatAsync(
                    new AiSettings(AiProviderKind.OpenAiCompatible, "ftp://bad-host/api", "gpt-4o-mini", "sk-x"),
                    [new AiChatTurn("user", "hola")],
                    new AiHudContextSnapshot("h", "BasicVisual", "Todo el HUD", null, null, new Dictionary<string, string>(), null, null))
                    .GetAwaiter().GetResult();
            }
            catch (InvalidOperationException)
            {
                rejectedInvalidScheme = true;
            }
            Assert(rejectedInvalidScheme, "Rejected non-HTTP(S) AI endpoint URL");

            // 6. Gemini legacy 2.5-flash migration + 404 suggested-model fallback
            var legacyCfg = Path.Combine(tempDir, "legacy-gemini.json");
            var legacyStore = new AiConfigStore(legacyCfg);
            legacyStore.Save(new AiSettings(AiProviderKind.GoogleGemini, "https://generativelanguage.googleapis.com/v1beta", "gemini-2.5-flash", "AIza-test", false));
            Assert(legacyStore.Load().ModelName == "gemini-3.8-flash", "Migrated deprecated gemini-2.5-flash to gemini-3.8-flash");

            var fakeHandler = new FakeGeminiFallbackHandler();
            using var fakeClient = new HttpClient(fakeHandler);
            var fallbackResp = AiAssistantService.SendChatAsync(
                new AiSettings(AiProviderKind.GoogleGemini, "https://generativelanguage.googleapis.com/v1beta", "gemini-2.5-flash", "AIza-test"),
                [new AiChatTurn("user", "hola")],
                new AiHudContextSnapshot("h", "BasicVisual", "Todo el HUD", null, null, new Dictionary<string, string>(), null, null),
                fakeClient).GetAwaiter().GetResult();
            Assert(fallbackResp.ReplyText == "ok-3.8" && fakeHandler.CalledUrls.Any(u => u.Contains("gemini-3.8-flash", StringComparison.Ordinal)),
                "Gemini 404 automatically retried using suggested gemini-3.8-flash");
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                foreach (var f in Directory.GetFiles(tempDir, "*", SearchOption.AllDirectories))
                    File.SetAttributes(f, FileAttributes.Normal);
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private static void TestLauncherAndUpdater(string root)
    {
        // 1. CLI launch arguments parsing & round-trip formatting
        var projDir = root;
        var optsProj = EditorLaunchOptions.Parse(["--project", projDir, "--mode", "BasicVisual", "--autolink", "MiHud"]);
        Assert(!optsProj.OpenEmpty && optsProj.ProjectPath == projDir && optsProj.ExplicitMode == HudEditorMode.BasicVisual && optsProj.AutoLinkHudName == "MiHud",
            "Parsed --project --mode BasicVisual --autolink");
        var cli = optsProj.BuildCliArguments();
        Assert(cli.Contains("--project", StringComparison.Ordinal) && cli.Contains("BasicVisual", StringComparison.Ordinal),
            "Built CLI arguments for editor process");

        var optsEmpty = EditorLaunchOptions.Parse([]);
        Assert(optsEmpty.OpenEmpty && optsEmpty.ProjectPath == null, "Default direct launch opens clean empty editor");

        var optsGuides = EditorLaunchOptions.Parse(["--guides"]);
        Assert(optsGuides.OpenGuides && !optsGuides.OpenEmpty, "Parsed --guides flag");

        // 2. GitHub commits & releases parsing
        var commitJson = "{\"sha\":\"11223344556677889900aabbccddeeff\",\"commit\":{\"message\":\"feat: split launcher\\n\\ndetails\"}}";
        var stNew = GitHubUpdaterService.ParseCommitResponse(commitJson, "00000000000000000000000000000000", UpdateSourceMode.SourceGitBuild);
        Assert(stNew.CheckedSuccessfully && stNew.IsUpdateAvailable && stNew.RemoteVersionLabel == "1122334",
            "Detected available remote GitHub commit update");

        var stSame = GitHubUpdaterService.ParseCommitResponse(commitJson, "11223344556677889900aabbccddeeff", UpdateSourceMode.SourceGitBuild, "feat/test");
        Assert(stSame.CheckedSuccessfully && !stSame.IsUpdateAvailable && stSame.SummaryMessage.Contains("feat/test", StringComparison.Ordinal),
            "Reported up-to-date on active branch when local SHA matches remote SHA");
        Assert(!string.IsNullOrWhiteSpace(GitHubUpdaterService.GetCurrentBranch(Path.GetFullPath(Path.Combine(root, "..", "..")))),
            "Resolved current active Git branch cleanly");

        var relJson = "{\"tag_name\":\"v3.2.0\",\"assets\":[{\"name\":\"Tf2HudStudio-v3.2.0.zip\",\"browser_download_url\":\"https://example.com/studio.zip\"}]}";
        var stRel = GitHubUpdaterService.ParseReleaseResponse(relJson, "3.1.0", UpdateSourceMode.ReleaseZip);
        Assert(stRel.IsUpdateAvailable && stRel.DownloadUrl == "https://example.com/studio.zip",
            "Parsed GitHub Release ZIP download URL");

        // 3. Optional local Git init inside newly created HUD project
        var tempDir = Path.Combine(Path.GetTempPath(), "tf2git_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var mgr = new HudProjectManager(tempDir);
            var dest = Path.Combine(tempDir, "GitHud");
            var (ok, _, proj) = mgr.CreateNewHudProject(root, dest, "GitHud", HudEditorMode.BasicVisual);
            Assert(ok && proj != null, "Created HUD for Git init test");
            if (HudProjectManager.FindGitExecutable() != null)
            {
                var (gitOk, _) = HudProjectManager.InitializeLocalGitRepo(dest);
                Assert(gitOk && Directory.Exists(Path.Combine(dest, ".git")), "Initialized local Git repo inside new HUD");
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                foreach (var f in Directory.GetFiles(tempDir, "*", SearchOption.AllDirectories))
                    File.SetAttributes(f, FileAttributes.Normal);
                Directory.Delete(tempDir, recursive: true);
            }
        }

        // 4. Cross-app Single-Instance & Handoff guard
        Assert(SingleAppInstanceGuard.HasHandoffFlag(["--empty", "--handoff"]), "Detected --handoff flag");
        Assert(!SingleAppInstanceGuard.HasHandoffFlag(["--empty"]), "Ignored missing --handoff flag");
        Assert(EditorLaunchOptions.Parse(["--empty", "--handoff"]).OpenEmpty, "--handoff keeps EditorLaunchOptions clean");

        var testMutex = @"Local\Tf2HudStudio_TestLock_" + Guid.NewGuid().ToString("N");
        using var acquiredReady = new ManualResetEventSlim(false);
        using var releaseSignal = new ManualResetEventSlim(false);
        bool firstAcquired = false;
        var holderTask = Task.Factory.StartNew(() =>
        {
            using var first = SingleAppInstanceGuard.TryAcquire(TimeSpan.Zero, testMutex);
            firstAcquired = first != null;
            acquiredReady.Set();
            releaseSignal.Wait(TimeSpan.FromSeconds(5));
        }, TaskCreationOptions.LongRunning);

        acquiredReady.Wait(TimeSpan.FromSeconds(5));
        Assert(firstAcquired, "First instance acquired shared mutex");
        using (var duplicate = SingleAppInstanceGuard.TryAcquire(TimeSpan.Zero, testMutex))
        {
            Assert(duplicate == null, "Blocked second simultaneous instance (IDE or Launcher)");
        }

        _ = Task.Delay(120).ContinueWith(_ => releaseSignal.Set());
        using var handoff = SingleAppInstanceGuard.TryAcquire(TimeSpan.FromSeconds(3), testMutex);
        Assert(handoff != null, "Handoff acquired shared mutex cleanly after previous instance released it");
        holderTask.Wait(TimeSpan.FromSeconds(5));
    }

    private static void TestTf2FidelityAndAssets(string root)
    {
        // 1. VtfEncoder -> VtfDecoder lossless BGRA8888 round-trip + VMT generation
        Assert(VtfEncoder.NearestPowerOfTwoClamped(1920, 1024) == 1024, "Clamped 1920px to 1024 power-of-two");
        Assert(VtfEncoder.NearestPowerOfTwoClamped(500, 1024) == 512, "Snapped 500px to 512 power-of-two");

        int w = 64, h = 32;
        var srcPixels = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++)
        {
            srcPixels[i * 4 + 0] = (byte)(i % 256); // B
            srcPixels[i * 4 + 1] = (byte)((i * 3) % 256); // G
            srcPixels[i * 4 + 2] = 210; // R
            srcPixels[i * 4 + 3] = 255; // A
        }
        var encodedVtf = VtfEncoder.EncodeBgra8888(w, h, srcPixels);
        var decodedVtf = VtfDecoder.Decode(encodedVtf);
        Assert(decodedVtf != null && decodedVtf.Width == w && decodedVtf.Height == h &&
               decodedVtf.Bgra32Pixels[0] == srcPixels[0] && decodedVtf.Bgra32Pixels[2] == 210,
            "VtfEncoder -> VtfDecoder round-trip preserved BGRA8888 pixels");

        var vmt = VtfEncoder.GenerateUnlitVmt("materials/console/custom_bg.vtf");
        Assert(vmt.Contains("\"$basetexture\"", StringComparison.Ordinal) && vmt.Contains("console/custom_bg", StringComparison.Ordinal),
            "Generated valid UnlitGeneric .VMT");

        // 2. VPK Archive Reader against TF2 installation (if present locally)
        if (VpkArchiveReader.IsValidTf2Dir(VpkArchiveReader.DefaultTf2Dir))
        {
            var upwardImg = VpkArchiveReader.TryLoadTf2Backdrop(VpkArchiveReader.DefaultTf2Dir, "MapUpward", out _);
            Assert(upwardImg != null && upwardImg.Width >= 256 && upwardImg.Height >= 256,
                "Extracted & decoded real pl_upward backdrop from TF2 VPK");

            var badlandsImg = VpkArchiveReader.TryLoadTf2Backdrop(VpkArchiveReader.DefaultTf2Dir, "MapBadlands", out _);
            Assert(badlandsImg != null && badlandsImg.Width >= 128,
                "Extracted & decoded real cp_badlands backdrop from TF2 VPK");
        }

        // 3. HudAnimationSimulator evaluation & lossless update
        var animDoc = HudAnimationsParser.ParseFile(Path.Combine(root, "scripts", "toonhudanimations.txt"));
        var scheme = SchemeIndexer.Build(root);
        var dyingFrame = HudAnimationSimulator.Evaluate(animDoc, scheme, "HudHealthDyingPulse", 0.25, (255, 60, 60, 255));
        Assert(dyingFrame.FgColorOverrides.ContainsKey("PlayerStatusHealthValue") &&
               dyingFrame.AlphaOverrides.ContainsKey("PlayerStatusHealthBonusImage"),
            "Evaluated live FgColor and Alpha keyframes for HudHealthDyingPulse");

        var uberFrame = HudAnimationSimulator.Evaluate(animDoc, scheme, "HudMedicChargedBlink", 0.45);
        var (uberPrimaryColor, _) = HudAnimationSimulator.ReadPrimaryVisualSettings(animDoc, "HudMedicChargedBlink");
        var hitFrame = HudAnimationSimulator.Evaluate(animDoc, scheme, "Hitmarker", 0.1);
        Assert(uberFrame.FgColorOverrides.ContainsKey("ChargeLabel") &&
               uberPrimaryColor.Equals("G_Heal", StringComparison.OrdinalIgnoreCase) &&
               hitFrame.AlphaOverrides.TryGetValue("Hitmarker", out double hmAlpha) && hmAlpha > 0,
            "Evaluated Über 100% (G_Heal) and Hitmarker visible alpha fade");

        var composite = VguiLayoutSolver.SolveCompositeHud(root);
        var targetBg = composite.FirstOrDefault(b => b.SectionKey.Equals("TargetIDBG", StringComparison.OrdinalIgnoreCase));
        var targetName = composite.FirstOrDefault(b => b.SectionKey.Equals("TargetNameLabel", StringComparison.OrdinalIgnoreCase));
        Assert(targetBg != null && targetBg.Y >= 200 && targetBg.ParentOffsetY >= 200 &&
               targetName != null && targetName.Width <= 252,
            "Positioned TargetID below crosshair via CMainTargetID offset and clamped label width");

        // 4. Scoreboard & MainMenu presets + VTF write + WAV deployer in temp HUD workspace
        var tempDir = Path.Combine(Path.GetTempPath(), "tf2fid_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var mgr = new HudProjectManager(tempDir);
            var dest = Path.Combine(tempDir, "FidHud");
            var (ok, _, _) = mgr.CreateNewHudProject(root, dest, "FidHud", HudEditorMode.BasicVisual);
            Assert(ok, "Created temp HUD for fidelity tests");

            var (vtfPath, vmtPath, hudRef) = VtfEncoder.WriteTextureAndMaterial(dest, "console", "My Custom BG!", w, h, srcPixels);
            Assert(File.Exists(vtfPath) && File.Exists(vmtPath) && hudRef == "../console/my_custom_bg",
                "Wrote custom .vtf + .vmt inside HUD materials/console/");

            bool blockedTraversal = false;
            try { VtfEncoder.WriteTextureAndMaterial(dest, "../../outside", "bad", w, h, srcPixels); }
            catch (InvalidOperationException) { blockedTraversal = true; }
            Assert(blockedTraversal, "Blocked path traversal in VtfEncoder materialsSubFolder");
            Assert(VtfEncoder.ApplyMainMenuBackground(dest, hudRef), "Linked custom VTF to mainmenuoverride.res Background");

            // Verify Bloque 0 fixes: if_christmas_1/if_halloween_* overridden, ControlName=ImagePanel, o1.6 solver, foreground hidden, menu presets mutate G_MenuPanel & G_MainMenuShader
            var menuDoc = VdfParser.ParseFile(Path.Combine(dest, "resource", "ui", "mainmenuoverride.res"));
            var bgSec = menuDoc.PrimarySection?.FindSection("Background");
            var customBgSec = menuDoc.PrimarySection?.FindSection("CustomMenuBackground");
            var xmas1Img = bgSec?.FindSection("if_christmas_1")?.GetValue("image");
            var charSec = menuDoc.PrimarySection?.FindSection("TFCharacterImage");
            var friendsSec = menuDoc.PrimarySection?.FindSection("G_FriendsPanel");
            Assert(bgSec?.GetValue("ControlName") == "ImagePanel" &&
                   xmas1Img == hudRef &&
                   customBgSec?.GetValue("zpos") == "-198" &&
                   customBgSec?.GetValue("image") == hudRef &&
                   charSec?.GetValue("visible") == "0" && charSec?.GetValue("xpos") == "9999" &&
                   friendsSec?.GetValue("visible") == "0" && friendsSec?.GetValue("xpos") == "9999",
                "ApplyMainMenuBackground overrode seasonal if_christmas_1, created CustomMenuBackground, and pushed TFCharacterImage/G_FriendsPanel offscreen");

            var opaqueVmt = VtfEncoder.GenerateUnlitVmt("console/test_bg", translucent: false);
            Assert(opaqueVmt.Contains("\"$nolod\"", StringComparison.OrdinalIgnoreCase) &&
                   opaqueVmt.Contains("\"$ignorez\"", StringComparison.OrdinalIgnoreCase),
                "VtfEncoder generates Valve-compatible UnlitGeneric .vmt with $nolod and $ignorez");

            var simCustomDir = Path.Combine(Path.GetDirectoryName(dest)!, "sim_custom_dir");
            var simPhysicalHud = Path.Combine(simCustomDir, "SimHud");
            Directory.CreateDirectory(Path.Combine(simPhysicalHud, "resource", "ui"));
            File.WriteAllText(Path.Combine(simPhysicalHud, "resource", "ui", "mainmenuoverride.res"), "stale");
            int syncedCount = Tf2CustomDeployer.SyncIfPhysicalCopyExists(simCustomDir, "SimHud", dest);
            Assert(syncedCount > 0 &&
                   File.ReadAllText(Path.Combine(simPhysicalHud, "resource", "ui", "mainmenuoverride.res")).Contains("CustomMenuBackground"),
                "Tf2CustomDeployer.SyncIfPhysicalCopyExists mirrors IDE edits into existing tf/custom copy");

            var menuBoxes = VguiLayoutSolver.SolveDocument(dest, menuDoc);
            var bgSolved = menuBoxes.FirstOrDefault(b => b.SectionKey == "Background");
            Assert(bgSolved != null && bgSolved.Width >= 800 && bgSolved.Children.All(c => !c.SectionKey.StartsWith("if_", StringComparison.OrdinalIgnoreCase)),
                "VguiLayoutSolver resolved full-width Background and filtered out if_* sub-blocks");
            Assert(Math.Abs(VguiLayoutSolver.ResolveAxisSize("o1.6", 853, 60, 480) - 768) < 0.01,
                "Resolved o-prefixed aspect size expression (o1.6 -> 768)");

            var (sbOk, _) = HudZonePresetsService.ApplyScoreboardPreset(dest, ScoreboardPresetKind.Comp6v6);
            Assert(sbOk && HudZonePresetsService.SetScoreboardOpacity(dest, 180), "Applied Scoreboard 6v6 preset & opacity");

            var (modOk, _) = HudZonePresetsService.ApplyMainMenuPreset(dest, MainMenuPresetKind.ModernMinimal);
            var modScheme = SchemeIndexer.Build(dest);
            var (clsOk, _) = HudZonePresetsService.ApplyMainMenuPreset(dest, MainMenuPresetKind.ClassicFull);
            var clsDoc = VdfParser.ParseFile(Path.Combine(dest, "resource", "ui", "mainmenuoverride.res"));
            var (menuOk, _) = HudZonePresetsService.ApplyMainMenuPreset(dest, MainMenuPresetKind.CustomBackgroundActive);
            Assert(modOk && modScheme.Colors["G_MainMenuShader"].A == 185 &&
                   clsOk && clsDoc.PrimarySection?.FindSection("TFCharacterImage")?.GetValue("visible") == "1" &&
                   menuOk && HudZonePresetsService.SetMainMenuOverlayOpacity(dest, 85),
                "MainMenu presets visibly switch G_MainMenuShader, TFCharacterImage, G_FriendsPanel & ColorOverlay");

            // Verify Bloque 1, 3, 4, 5 Core services: HudEffectMetersService, VpkWriter round-trip, Duplicate/Align, HudSnapshotService
            var meterBase = Path.Combine(dest, "resource", "ui", "huditemeffectmeter.res");
            var meterSpy = Path.Combine(dest, "resource", "ui", "huditemeffectmeter_spy.res");
            var spyDoc = VdfParser.ParseFile(meterSpy);
            spyDoc.PrimarySection?.FindSection("HudItemEffectMeter")?.SetOrAddProperty("ypos", "r32");
            File.WriteAllText(meterSpy, spyDoc.ToText());
            var baseDoc = VdfParser.ParseFile(meterBase);
            baseDoc.PrimarySection?.FindSection("HudItemEffectMeter")?.SetOrAddProperty("ypos", "r99");
            File.WriteAllText(meterBase, baseDoc.ToText());
            int syncedMeters = HudEffectMetersService.SyncAllMetersFromBase(dest);
            Assert(syncedMeters >= 1 && VdfParser.ParseFile(meterSpy).PrimarySection?.FindSection("HudItemEffectMeter")?.GetValue("ypos") == "r99",
                "HudEffectMetersService synchronized ypos across class meters");

            var snapRoot = Path.Combine(tempDir, "snaps");
            var snapSvc = new HudSnapshotService(snapRoot);
            var (snapOk, snapInfo, _) = snapSvc.CreateSnapshot(dest, "BeforeTestEdit");
            File.WriteAllText(Path.Combine(dest, "resource", "ui", "hudplayerhealth.res"), "\"Temp\" {}");
            var (restOk, _) = snapSvc.RestoreSnapshot(dest, snapInfo!);
            Assert(snapOk && snapInfo != null && restOk && File.ReadAllText(Path.Combine(dest, "resource", "ui", "hudplayerhealth.res")).Contains("PlayerStatusHealthValue"),
                "HudSnapshotService created and restored full HUD snapshot");

            var outVpk = Path.Combine(tempDir, "fid_pack.vpk");
            var (vpkOk, vpkCount, _) = VpkWriter.ExportToVpk(dest, outVpk);
            var readInfo = VpkArchiveReader.ExtractEntryBytes(outVpk, "info.vdf");
            var readCustomVtf = VpkArchiveReader.ExtractEntryBytes(outVpk, "materials/console/my_custom_bg.vtf");
            Assert(vpkOk && vpkCount > 100 && readInfo != null && readCustomVtf != null && readCustomVtf.Length > 80,
                "VpkWriter -> VpkArchiveReader single-file .VPK round-trip verified");

            var animPath = Path.Combine(dest, "scripts", "toonhudanimations.txt");
            Assert(HudAnimationSimulator.UpdateEventColorAndSpeed(animPath, "HudHealthDyingPulse", "255 90 90 255", 1.5),
                "Saved edited animation color & speed losslessly");

            // 5. WAV validator & Hitsound/Killsound deployer
            Assert(!Tf2SoundDeployer.ValidateWavBytes([1, 2, 3, 4]).IsValidWav, "Rejected invalid non-WAV payload");

            var validWav = BuildMinimalPcmWavBytes(sampleRate: 44100, bitsPerSample: 16, channels: 1, samples: 4410);
            var wavVal = Tf2SoundDeployer.ValidateWavBytes(validWav);
            Assert(wavVal.IsValidWav && wavVal.IsTf2Safe && wavVal.SampleRate == 44100,
                "Validated 16-bit 44100Hz PCM WAV for TF2");

            var srcWav = Path.Combine(tempDir, "ding.wav");
            File.WriteAllBytes(srcWav, validWav);
            var (instOk, _, _) = Tf2SoundDeployer.InstallSound(dest, srcWav, Tf2SoundSlot.Hitsound);
            Assert(instOk && File.Exists(Tf2SoundDeployer.GetSlotAbsolutePath(dest, Tf2SoundSlot.Hitsound)),
                "Deployed hitsound.wav to sound/ui/hitsound.wav");
            Assert(Tf2SoundDeployer.RemoveSound(dest, Tf2SoundSlot.Hitsound), "Removed hitsound.wav cleanly");
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                foreach (var f in Directory.GetFiles(tempDir, "*", SearchOption.AllDirectories))
                    File.SetAttributes(f, FileAttributes.Normal);
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private static byte[] BuildMinimalPcmWavBytes(int sampleRate, short bitsPerSample, short channels, int samples)
    {
        int dataSize = samples * channels * (bitsPerSample / 8);
        var buf = new byte[44 + dataSize];
        System.Text.Encoding.ASCII.GetBytes("RIFF", buf.AsSpan(0, 4));
        BitConverter.TryWriteBytes(buf.AsSpan(4, 4), 36 + dataSize);
        System.Text.Encoding.ASCII.GetBytes("WAVE", buf.AsSpan(8, 4));
        System.Text.Encoding.ASCII.GetBytes("fmt ", buf.AsSpan(12, 4));
        BitConverter.TryWriteBytes(buf.AsSpan(16, 4), 16);
        BitConverter.TryWriteBytes(buf.AsSpan(20, 2), (short)1); // PCM
        BitConverter.TryWriteBytes(buf.AsSpan(22, 2), channels);
        BitConverter.TryWriteBytes(buf.AsSpan(24, 4), sampleRate);
        BitConverter.TryWriteBytes(buf.AsSpan(28, 4), sampleRate * channels * (bitsPerSample / 8));
        BitConverter.TryWriteBytes(buf.AsSpan(32, 2), (short)(channels * (bitsPerSample / 8)));
        BitConverter.TryWriteBytes(buf.AsSpan(34, 2), bitsPerSample);
        System.Text.Encoding.ASCII.GetBytes("data", buf.AsSpan(36, 4));
        BitConverter.TryWriteBytes(buf.AsSpan(40, 4), dataSize);
        return buf;
    }

    private static void TestWhatIfAdversarial(string root)
    {
        // 1. CLI malformed args
        var badCli = EditorLaunchOptions.Parse(["--project", "--mode", "InvalidMode", "--render-guide"]);
        Assert(badCli.ExplicitMode == null && !string.IsNullOrEmpty(badCli.RenderGuideOutDir),
            "Malformed CLI flags parsed safely without throwing");

        // 2. Empty/corrupt VDF & circular #base
        var emptyDoc = VdfParser.Parse(string.Empty, "empty.res");
        Assert(emptyDoc.PrimarySection == null, "Empty VDF handled cleanly");
        var brokenDoc = VdfParser.Parse("\"Root\" { \"Child\" { \"k\" \"v\"", "broken.res");
        Assert(brokenDoc.Diagnostics.Count > 0, "Unclosed VDF braces emit diagnostic without crash");

        var circDir = Path.Combine(Path.GetTempPath(), "tf2circ_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(circDir);
            var aPath = Path.Combine(circDir, "a.res");
            var bPath = Path.Combine(circDir, "b.res");
            File.WriteAllText(aPath, "#base \"b.res\"\n\"A\" { \"Box\" { \"xpos\" \"10\" \"wide\" \"40\" \"tall\" \"20\" \"visible\" \"1\" } }\n");
            File.WriteAllText(bPath, "#base \"a.res\"\n\"B\" {}\n");
            var circSolved = VguiLayoutSolver.SolveDocument(circDir, VdfParser.ParseFile(aPath));
            Assert(circSolved.Count >= 1, "Circular #base detected without infinite recursion");
        }
        finally
        {
            if (Directory.Exists(circDir)) Directory.Delete(circDir, recursive: true);
        }

        // 3. Invalid VGUI axis expressions
        Assert(Math.Abs(VguiLayoutSolver.ResolveAxisSize("not-a-num", 853, 60) - 60) < 0.01, "Invalid wide falls back cleanly");
        Assert(!double.IsNaN(VguiLayoutSolver.ResolveAxisPos("cs-0.5", 853, 40, 0)), "Anchored cs-0.5 returns finite value");

        // 4. Corrupt VPK & VTF binaries
        var corruptFile = Path.Combine(Path.GetTempPath(), "tf2bad_" + Guid.NewGuid().ToString("N")[..8] + ".bin");
        try
        {
            File.WriteAllBytes(corruptFile, [0x4E, 0x4F, 0x54, 0x56, 0x01]);
            Assert(VpkArchiveReader.ExtractEntryBytes(corruptFile, "materials/x.vtf") == null, "Rejected corrupt VPK cleanly");
            Assert(VtfDecoder.Decode([1, 2, 3]) == null, "Rejected truncated VTF cleanly");
            var badFormatVtf = VtfEncoder.EncodeBgra8888(4, 4, new byte[64]);
            BitConverter.TryWriteBytes(badFormatVtf.AsSpan(52, 4), 999);
            Assert(VtfDecoder.Decode(badFormatVtf) == null, "Rejected unknown VTF pixel format cleanly");

            bool threwEncode = false;
            try { VtfEncoder.EncodeBgra8888(0, 16, new byte[64]); } catch (ArgumentOutOfRangeException) { threwEncode = true; }
            Assert(threwEncode, "VtfEncoder validates zero/invalid dimensions");
        }
        finally
        {
            if (File.Exists(corruptFile)) File.Delete(corruptFile);
        }

        // 5. WAV extra chunks & 48kHz warning
        var wav48 = BuildMinimalPcmWavBytes(48000, 16, 1, 480);
        var val48 = Tf2SoundDeployer.ValidateWavBytes(wav48);
        Assert(val48.IsValidWav && !val48.IsTf2Safe, "Flagged 48kHz WAV with TF2 warning cleanly");

        // 6. Reserved HUD names & template overwrite guard
        Assert(HudProjectManager.SanitizeHudName("CON") == "CON_hud", "Renamed Windows reserved CON device name");
        Assert(HudProjectManager.SanitizeHudName("..") == string.Empty, "Stripped dot-dot HUD name");

        var mgrTpl = new HudProjectManager(Path.GetTempPath());
        var (tplBlocked, _, _) = mgrTpl.CreateNewHudProject(root, root, "HackTpl", HudEditorMode.BasicVisual);
        Assert(!tplBlocked, "Prevented overwriting read-only templateRoot when creating HUD");

        // 7. Empty workspace deploy guard (--empty)
        var emptyInspect = Tf2CustomDeployer.InspectLink(Path.GetTempPath(), "dev", string.Empty);
        var (emptyJuncOk, _) = Tf2CustomDeployer.CreateJunction(Path.GetTempPath(), "dev", string.Empty);
        Assert(!emptyInspect.IsLinked && !emptyJuncOk, "Deployer safely handles empty activeProjectPath (--empty)");

        // 8. Updater HTTP 500 & ReleaseZip failure safety (no crash)
        using var errHttp = new HttpClient(new FakeErrorHttpHandler());
        var chkErr = GitHubUpdaterService.CheckForUpdatesAsync(Path.GetTempPath(), errHttp).GetAwaiter().GetResult();
        Assert(!chkErr.CheckedSuccessfully, "CheckForUpdatesAsync returns graceful failure on HTTP 500");

        var zipErr = GitHubUpdaterService.ApplyUpdateAsync(
            Path.GetTempPath(),
            new GitHubUpdateStatus(true, true, UpdateSourceMode.ReleaseZip, "1.0", "2.0", "upd", "https://example.invalid/bad.zip"),
            null,
            errHttp).GetAwaiter().GetResult();
        Assert(!zipErr.Success, "ApplyUpdateAsync ReleaseZip catches HTTP/ZIP exceptions cleanly without crashing");

        // 9. Animation simulator extreme inputs + AI newline injection sanitization + missing preset target + ZIP excludes .git
        var animDoc = HudAnimationsParser.ParseFile(Path.Combine(root, "scripts", "toonhudanimations.txt"));
        var emptyAnim = HudAnimationSimulator.Evaluate(animDoc, null, "NoSuchEvent", 99999.0);
        Assert(emptyAnim.FgColorOverrides.Count == 0, "Missing animation event handled gracefully at large t");

        var (missingSbOk, _) = HudZonePresetsService.ApplyScoreboardPreset(Path.GetTempPath(), ScoreboardPresetKind.Comp6v6);
        Assert(!missingSbOk, "Scoreboard preset returns false cleanly when files are missing");

        var tempHud = Path.Combine(Path.GetTempPath(), "tf2whatif_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var dest = Path.Combine(tempHud, "AdvHud");
            var mgr = new HudProjectManager(tempHud);
            var (created, _, _) = mgr.CreateNewHudProject(root, dest, "AdvHud", HudEditorMode.AdvancedCode);
            Assert(created, "Created HUD for What-If AI & ZIP checks");

            if (HudProjectManager.FindGitExecutable() != null)
            {
                var (gitOk, _) = HudProjectManager.InitializeLocalGitRepo(dest);
                Assert(gitOk, "InitializeLocalGitRepo succeeds reliably (even without global git author config)");
            }

            // AI newline injection attempt must not inject new VDF lines
            var aiRes = AiHudActionExecutor.ExecuteActions(dest,
            [
                new AiProposedAction("set_control_property", TargetFile: "resource/ui/huddamageaccount.res",
                    ControlKey: "DamageAccountValue", PropertyKey: "fgcolor", PropertyValue: "G_Hit\"\n\"Injected\" \"1"),
                new AiProposedAction("scale_group", TargetFile: "resource/ui/hudplayerhealth.res",
                    ControlKey: "G_PlayerStatusHealthValue", ScaleRatio: double.NaN)
            ]);
            var dmgText = File.ReadAllText(Path.Combine(dest, "resource", "ui", "huddamageaccount.res"));
            Assert(aiRes.AppliedCount == 1 && !dmgText.Contains("\"Injected\"", StringComparison.Ordinal),
                "Sanitized AI newline injection and skipped NaN scaleRatio");

            // Export ZIP excludes .git directory
            var zipOut = Path.Combine(tempHud, "out.zip");
            var (zOk, _, _) = HudExporter.ExportToZip(dest, zipOut);
            using var za = System.IO.Compression.ZipFile.OpenRead(zipOut);
            Assert(zOk && !za.Entries.Any(e => e.FullName.Contains("/.git/", StringComparison.OrdinalIgnoreCase)),
                "ExportToZip omits internal .git/ folder from distributable HUD archive");

            // 10. Basic zone filter (no 60-panel clutter on Killfeed) + Custom visual elements CRUD
            var layoutPath = Path.Combine(dest, "scripts", "hudlayout.res");
            var rawLayoutBoxes = VguiLayoutSolver.SolveDocument(dest, VdfParser.ParseFile(layoutPath));
            var cleanKillfeed = VguiLayoutSolver.FilterForBasicZone(rawLayoutBoxes, "scripts/hudlayout.res");
            Assert(rawLayoutBoxes.Count > 20 && cleanKillfeed.Count == 1 && cleanKillfeed[0].SectionKey == "HudDeathNotice",
                "FilterForBasicZone isolated HudDeathNotice from 60+ hudlayout panels");

            var (boxOk, boxKey, _) = HudCustomElementsService.AddCustomBox(layoutPath);
            var (lblOk, lblKey, _) = HudCustomElementsService.AddCustomLabel(layoutPath, "Mi \"Tag\"\nLine2");
            var (barOk, barKey, _) = HudCustomElementsService.AddCustomAccentBar(layoutPath);
            Assert(boxOk && lblOk && barOk &&
                   HudCustomElementsService.IsCustomElementKey(boxKey) &&
                   HudControlGrouping.GetFriendlyName(boxKey, boxKey).Contains("Caja Decorativa", StringComparison.Ordinal),
                "Created CustomBox, CustomLabel (sanitized), and CustomBar cleanly");

            Assert(HudCustomElementsService.UpdateCustomLabelText(layoutPath, lblKey, "Nuevo Título"),
                "Updated CustomLabel text");
            var cleanWithCustom = VguiLayoutSolver.FilterForBasicZone(
                VguiLayoutSolver.SolveDocument(dest, VdfParser.ParseFile(layoutPath)),
                "scripts/hudlayout.res");
            Assert(cleanWithCustom.Count == 4 && cleanWithCustom.Any(b => b.SectionKey == lblKey && b.LabelText == "Nuevo Título"),
                "Custom elements preserved in Basic Killfeed zone and text updated");

            var compositeWithCustom = VguiLayoutSolver.SolveCompositeHud(dest);
            Assert(compositeWithCustom.Any(b => b.SectionKey == boxKey) && compositeWithCustom.Any(b => b.SectionKey == barKey),
                "Custom elements rendered in Todo el HUD composite view");

            Assert(HudCustomElementsService.RemoveElement(layoutPath, boxKey) &&
                   !HudCustomElementsService.RemoveElement(layoutPath, "HudDeathNotice"),
                "Removed custom element and protected native HudDeathNotice from deletion");
        }
        finally
        {
            if (Directory.Exists(tempHud))
            {
                foreach (var f in Directory.GetFiles(tempHud, "*", SearchOption.AllDirectories))
                    File.SetAttributes(f, FileAttributes.Normal);
                Directory.Delete(tempHud, recursive: true);
            }
        }
    }

    private static void TestNextLevelRendering(string root)
    {
        // 1. Extended Border indexing from clientscheme_borders.res
        var scheme = SchemeIndexer.Build(root);
        Assert(scheme.Borders.TryGetValue("G_HealthBorder", out var healthBorder) &&
               !string.IsNullOrWhiteSpace(healthBorder.LineColorRaw) && healthBorder.LineThickness >= 1,
            "SchemeIndexer extracts LineColorRaw and LineThickness for G_HealthBorder");
        Assert(scheme.Borders.TryGetValue("SharpMainMenuButton", out var sharpBtnBorder) &&
               sharpBtnBorder.BackgroundType == "2" &&
               !string.IsNullOrWhiteSpace(sharpBtnBorder.ColorRaw) &&
               !string.IsNullOrWhiteSpace(sharpBtnBorder.ImagePath) &&
               sharpBtnBorder.SrcCornerHeight > 0,
            "SchemeIndexer extracts BackgroundType=2, ColorRaw, ImagePath, and SrcCornerHeight for SharpMainMenuButton");

        // 2. VGUI solver extracts SubImage, DrawColorRaw, DefaultBgColorRaw, BorderName & PaintBorder
        var menuRes = Path.Combine(root, "resource", "ui", "mainmenuoverride.res");
        var menuBoxes = VguiLayoutSolver.SolveDocument(root, VdfParser.ParseFile(menuRes));
        var setupWrapper = FindBoxRecursive(menuBoxes, "CharacterSetupButton");
        var setupBtn = setupWrapper != null ? FindBoxRecursive(setupWrapper.Children, "SubButton") : null;
        setupBtn ??= FindBoxRecursiveByControlName(menuBoxes, "CExImageButton");
        Assert(setupBtn != null && setupBtn.ControlName.Equals("CExImageButton", StringComparison.OrdinalIgnoreCase),
            "VguiLayoutSolver locates CExImageButton (SubButton) in mainmenuoverride.res");
        Assert(!string.IsNullOrWhiteSpace(setupBtn!.BorderName) &&
               !string.IsNullOrWhiteSpace(setupBtn.DrawColorRaw) &&
               !string.IsNullOrWhiteSpace(setupBtn.DefaultFgColorRaw),
            "CExImageButton extracts border_default, image_drawcolor, and defaultFgColor_override metadata");

        // 3. TF2 localization tokens
        Assert(Tf2LocalizationTokens.Resolve("#GameMenu_Options") == "OPCIONES",
            "#GameMenu_Options localizes cleanly");
        Assert(Tf2LocalizationTokens.Resolve("#TF_Scout") == "SCOUT" &&
               Tf2LocalizationTokens.Resolve("#TF_Medic") == "MEDIC",
            "Class localization tokens resolve cleanly");
        Assert(!Tf2LocalizationTokens.Resolve("#GameMenu_SomeFutureToken")!.StartsWith('#'),
            "Unknown # tokens fall back cleanly without '#' prefix");

        // 4. Local VPK sprite extraction + caching (when local TF2 install is present)
        var tfDir = VpkArchiveReader.ResolveTf2Dir();
        if (VpkArchiveReader.IsValidTf2Dir(tfDir))
        {
            Tf2LocalizationTokens.SetTf2Directory(tfDir);
            var scoutSprite = VpkArchiveReader.TryLoadTf2VtfSprite(tfDir, "../hud/class_scoutred");
            var weaponSprite = VpkArchiveReader.TryLoadTf2KillfeedIcon(tfDir, "d_scattergun");
            Assert(scoutSprite != null && scoutSprite.Width > 0 && scoutSprite.Height > 0,
                "VpkArchiveReader extracts class_scoutred.vtf sprite from TF2 VPK/cache");
            Assert(weaponSprite != null && weaponSprite.Width > 0 && weaponSprite.Height > 0,
                "VpkArchiveReader crops d_scattergun killfeed sprite from TF2 VPK atlas/mod_textures.txt");
        }
    }

    private static SolvedControlBox? FindBoxRecursive(IReadOnlyList<SolvedControlBox> boxes, string key)
    {
        foreach (var b in boxes)
        {
            if (b.SectionKey.Equals(key, StringComparison.OrdinalIgnoreCase))
                return b;
            var child = FindBoxRecursive(b.Children, key);
            if (child != null) return child;
        }
        return null;
    }

    private static SolvedControlBox? FindBoxRecursiveByControlName(IReadOnlyList<SolvedControlBox> boxes, string controlName)
    {
        foreach (var b in boxes)
        {
            if (b.ControlName.Equals(controlName, StringComparison.OrdinalIgnoreCase))
                return b;
            var child = FindBoxRecursiveByControlName(b.Children, controlName);
            if (child != null) return child;
        }
        return null;
    }

    private sealed class FakeErrorHttpHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError)
            {
                Content = new StringContent("{\"message\":\"internal error\"}")
            });
    }

    private static void TestCreatorStudioV5(string templateRoot)
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "tf2ide_v5_test_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(tempRoot);
            var pm = new HudProjectManager(tempRoot);

            // 1. MinimalClean starter template vs StandardVisual
            var minHudDir = Path.Combine(tempRoot, "MinimalHud");
            var (okMin, _, _) = pm.CreateNewHudProject(templateRoot, minHudDir, "MinimalHud", HudEditorMode.BasicVisual, HudStarterTemplate.MinimalClean);
            Assert(okMin, "CreateNewHudProject(MinimalClean) succeeds");
            var minHealth = File.ReadAllText(Path.Combine(minHudDir, "resource", "ui", "hudplayerhealth.res"));
            var minHealthDoc = VdfParser.Parse(minHealth);
            var hitmarkerSec = minHealthDoc.PrimarySection?.FindSectionRecursive("Hitmarker");
            Assert(hitmarkerSec != null && hitmarkerSec.GetValue("visible") == "0", "MinimalClean hides secondary Hitmarker overlay cleanly");

            // 2. Unified Basic Blocks filter hides Shadow / BG / RecIndicator while keeping primary blocks
            var rawComposite = VguiLayoutSolver.SolveCompositeHud(minHudDir, 16.0 / 9.0, minmode: false);
            var unified = HudUnifiedBlocksService.FilterUnifiedBasicBlocks(rawComposite, 16.0 / 9.0);
            Assert(unified.Count < rawComposite.Count, $"Unified basic blocks reduced clutter ({unified.Count} < {rawComposite.Count})");
            Assert(!unified.Any(b => b.SectionKey.Equals("RecIndicator", StringComparison.OrdinalIgnoreCase)), "RecIndicator excluded from unified basic blocks");
            Assert(!unified.Any(b => b.SectionKey.Equals("PlayerStatusHealthImageBG", StringComparison.OrdinalIgnoreCase)), "HealthImageBG hidden when HealthImage exists");

            // 3. 4 Master Colors cascade across G_* tokens
            var nextPalette = new HudMasterPalette("255 120 0 255", "240 245 255 255", "255 40 40 255", "0 230 130 255");
            HudUnifiedBlocksService.ApplyMasterColors(minHudDir, nextPalette);
            var scheme = SchemeIndexer.Build(minHudDir);
            Assert(scheme.Colors.TryGetValue("G_Uber", out var uberC) && uberC.R == 255 && uberC.G == 120, "Master Accent cascaded to G_Uber");
            Assert(scheme.Colors.TryGetValue("G_Overheal", out var healC) && healC.G == 230, "Master Heal cascaded to G_Overheal");

            // 4. Visual Studio 2026 Property Intersection using real solved VGUI controls
            var layoutPath = Path.Combine(minHudDir, "scripts", "hudlayout.res");
            var (okBox, boxKey, _) = HudCustomElementsService.AddCustomBox(layoutPath, 100, 100, 100, 40);
            var (okL1, l1Key, _) = HudCustomElementsService.AddCustomLabel(layoutPath, "Hola", 200, 120, 120, 30);
            var (okL2, l2Key, _) = HudCustomElementsService.AddCustomLabel(layoutPath, "Adiós", 250, 160, 180, 30);
            Assert(okBox && okL1 && okL2, "Added custom box and labels into hudlayout.res");

            var solvedLayout = VguiLayoutSolver.SolveDocument(minHudDir, VdfParser.ParseFile(layoutPath), 16.0 / 9.0, false);
            var imgBox = solvedLayout.First(b => b.SectionKey.Equals(boxKey, StringComparison.OrdinalIgnoreCase));
            var lblA = solvedLayout.First(b => b.SectionKey.Equals(l1Key, StringComparison.OrdinalIgnoreCase));
            var lblB = solvedLayout.First(b => b.SectionKey.Equals(l2Key, StringComparison.OrdinalIgnoreCase));

            var mixedInter = PropertyIntersectionService.Compute([imgBox, lblA], scheme);
            Assert(!mixedInter.CanEditText && !mixedInter.CanEditFont, "Mixed ImagePanel + Label hides Text and Font");
            Assert(!mixedInter.CanEditFgColor && mixedInter.CanEditBgColor, "Mixed ImagePanel + Label hides fgcolor and keeps bgcolor");
            Assert(mixedInter.WidthDisplay == "(Varios valores)", "Different widths produce '(Varios valores)'");

            var labelPairInter = PropertyIntersectionService.Compute([lblA, lblB], scheme);
            Assert(labelPairInter.CanEditText && labelPairInter.CanEditFont && labelPairInter.CanEditFgColor, "Two CExLabels keep Text, Font, and FgColor");
            Assert(labelPairInter.FontDisplay == "G_FontMedium" && labelPairInter.HeightDisplay == "30", "Shared font & matching tall are preserved");

            // 5. Custom Image section insertion
            var (okImg, imgKey, _) = HudCustomElementsService.AddCustomImage(layoutPath, "../vgui/replay/thumbnails/test_emblem", 426, 240, 72, 72);
            Assert(okImg && imgKey.StartsWith("CustomImage_", StringComparison.OrdinalIgnoreCase), $"AddCustomImage created {imgKey}");

            // 6. 3D Character Mod project + binary .mdl/.vvd/.dx90.vtx reader + .obj reader + 9-class .VPK export
            var modDir = Path.Combine(tempRoot, "CustomPyroMod");
            var (okMod, _, _) = pm.CreateNewModelModProject(modDir, "CustomPyroMod", Tf2ClassTarget.Pyro);
            Assert(okMod && Tf2ClassModelPackager.IsModelModProject(modDir), "CreateNewModelModProject writes valid tf2ide-mod.json");

            // Write synthetic source binary .mdl + .vvd + .dx90.vtx triangle + .obj mesh
            var stageSrc = Path.Combine(tempRoot, "workshop_src");
            var matsSrc = Path.Combine(stageSrc, "materials", "models", "custom");
            Directory.CreateDirectory(Path.Combine(stageSrc, "models"));
            Directory.CreateDirectory(matsSrc);
            File.WriteAllBytes(Path.Combine(matsSrc, "hero.vtf"), BuildMinimalValidVtf());
            var mdlBase = Path.Combine(stageSrc, "models", "workshop_hero");
            WriteSyntheticBinaryModel(mdlBase + ".mdl", mdlBase + ".vvd", mdlBase + ".dx90.vtx");

            var objPath = Path.Combine(tempRoot, "cube.obj");
            File.WriteAllText(objPath, "v 0 0 0\nv 10 0 0\nv 0 20 0\nf 1 2 3\n");
            var loadedObj = SourceModelReader.LoadModel(objPath);
            Assert(loadedObj != null && loadedObj.Vertices.Count == 3 && loadedObj.TriangleIndices.Count == 3, "Wavefront OBJ loaded 3 vertices & 1 triangle");

            var (impOk, _, importedMdl) = Tf2ClassModelPackager.ImportCompiledModelPackage(modDir, mdlBase + ".mdl");
            Assert(impOk && importedMdl != null && File.Exists(importedMdl), "ImportCompiledModelPackage copied .mdl/.vvd/.dx90.vtx and materials/");

            var loadedMdl = SourceModelReader.LoadModel(importedMdl!, modDir);
            Assert(loadedMdl != null && loadedMdl.Vertices.Count == 3 && loadedMdl.TriangleIndices.Count == 3, "Binary Source .mdl+.vvd+.dx90.vtx decoded 3 vertices & 3 indices");
            Assert(loadedMdl!.ResolvedMaterialFiles.Count == 1 && loadedMdl.MissingMaterialWarnings.Count == 0, "Resolved imported hero.vtf without missing-texture warnings");

            var outVpk = Path.Combine(tempRoot, "pyro_mod.vpk");
            var (vpkOk, _, writtenVpk) = Tf2ClassModelPackager.BuildAndDeployClassReplacementVpk(modDir, Tf2ClassTarget.Pyro, outVpk, includeHwm: true);
            Assert(vpkOk && writtenVpk != null && File.Exists(writtenVpk), "BuildAndDeployClassReplacementVpk generated VPK");

            var mdlEntry = VpkArchiveReader.ExtractEntryBytes(writtenVpk!, "models/player/pyro.mdl");
            var hwmEntry = VpkArchiveReader.ExtractEntryBytes(writtenVpk!, "models/player/hwm/pyro.mdl");
            var matEntry = VpkArchiveReader.ExtractEntryBytes(writtenVpk!, "materials/models/custom/hero.vtf");
            Assert(mdlEntry != null && mdlEntry.Length > 100 &&
                   hwmEntry != null && hwmEntry.Length > 100 &&
                   matEntry != null && matEntry.Length > 80,
                "Exported VPK contains remapped models/player/pyro.mdl, hwm/pyro.mdl, and materials/");

            // 7. Regressions: $WIN32 section preference, pin_to_sibling drag, DamageAccountValue visibility, Killfeed repair
            var hudDir = Path.Combine(tempRoot, "RegressionHud");
            pm.CreateNewHudProject(templateRoot, hudDir, "RegressionHud", HudEditorMode.BasicVisual);

            var freezeDoc = VdfParser.ParseFile(Path.Combine(hudDir, "resource", "ui", "freezepanel_basic.res"));
            var freezeSec = freezeDoc.PrimarySection?.FindSectionRecursive("FreezePanelBase");
            Assert(freezeSec != null && !string.Equals(freezeSec.Condition, "[$X360]", StringComparison.OrdinalIgnoreCase),
                "FindSectionRecursive prefers [$WIN32] over [$X360] in freezepanel_basic.res");

            // [$WIN32] property update should modify in-place instead of being shadowed by unconditioned duplicate
            var condSec = VdfParser.Parse("\"R\" { \"C\" { \"visible\" \"1\" [$WIN32] } }").PrimarySection!.FindSection("C")!;
            condSec.SetOrAddProperty("visible", "0");
            Assert(condSec.GetValue("visible", false, "WINDOWS") == "0", "SetOrAddProperty updates [$WIN32] property so GetValue returns '0'");

            // DamageAccountValue ApplyUnifiedVisibility toggles Alpha & visible cleanly for Composite View
            var dmgPath = Path.Combine(hudDir, "resource", "ui", "huddamageaccount.res");
            Assert(HudUnifiedBlocksService.ApplyUnifiedVisibility(dmgPath, "DamageAccountValue", false), "ApplyUnifiedVisibility updates DamageAccountValue");
            var compAfterHide = VguiLayoutSolver.SolveCompositeHud(hudDir, 16.0 / 9.0, false, includeHidden: false);
            Assert(!compAfterHide.Any(b => b.SectionKey == "DamageAccountValue"), "Hidden DamageAccountValue stays hidden in SolveCompositeHud");
            var compShowHidden = VguiLayoutSolver.SolveCompositeHud(hudDir, 16.0 / 9.0, false, includeHidden: true);
            Assert(compShowHidden.Any(b => b.SectionKey == "DamageAccountValue"), "ShowHidden restores hidden DamageAccountValue cleanly");

            // pin_to_sibling visual drag moves element in exact screen direction
            var menuPath = Path.Combine(hudDir, "resource", "ui", "mainmenuoverride.res");
            var menuDocBefore = VdfParser.ParseFile(menuPath);
            var storeBefore = VguiLayoutSolver.SolveDocument(hudDir, menuDocBefore, 16.0 / 9.0, false)
                .First(b => b.SectionKey == "G_FriendsPanel");
            HudControlGrouping.MoveControlGroup(menuDocBefore.PrimarySection!, "G_FriendsPanel", 25, 14, 853, 480, false);
            var storeAfter = VguiLayoutSolver.SolveDocument(hudDir, menuDocBefore, 16.0 / 9.0, false)
                .First(b => b.SectionKey == "G_FriendsPanel");
            Assert(Math.Abs((storeAfter.X - storeBefore.X) - 25) < 1.5 && Math.Abs((storeAfter.Y - storeBefore.Y) - 14) < 1.5,
                $"pin_to_sibling control moved in exact requested direction ({storeBefore.X}->{storeAfter.X}, {storeBefore.Y}->{storeAfter.Y})");

            // Offscreen Killfeed detection + repair
            var hudLayoutDoc = VdfParser.ParseFile(Path.Combine(hudDir, "scripts", "hudlayout.res"));
            hudLayoutDoc.PrimarySection?.FindSectionRecursive("HudDeathNotice")?.SetOrAddProperty("xpos", "r2691");
            File.WriteAllText(Path.Combine(hudDir, "scripts", "hudlayout.res"), hudLayoutDoc.ToText());
            Assert(HudUnifiedBlocksService.RepairOffscreenKillfeedIfBroken(hudDir), "Repaired offscreen r2691 HudDeathNotice");
            var kfFixedDoc = VdfParser.ParseFile(Path.Combine(hudDir, "scripts", "hudlayout.res"));
            Assert(kfFixedDoc.PrimarySection?.FindSectionRecursive("HudDeathNotice")?.GetValue("xpos") == "r640", "Killfeed repaired to r640");
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, true);
        }
    }

    private static byte[] BuildMinimalValidVtf()
    {
        var rgba = new byte[4 * 4 * 4];
        for (int i = 0; i < rgba.Length; i += 4) { rgba[i] = 200; rgba[i + 1] = 80; rgba[i + 2] = 60; rgba[i + 3] = 255; }
        return VtfEncoder.EncodeBgra8888(4, 4, rgba);
    }

    private static void WriteSyntheticBinaryModel(string mdlPath, string vvdPath, string vtxPath)
    {
        // Minimal IDST MDL header with 1 texture ("hero") and 1 cdmaterial ("models/custom/")
        var mdl = new byte[512];
        System.Text.Encoding.ASCII.GetBytes("IDST").CopyTo(mdl, 0);
        BitConverter.TryWriteBytes(mdl.AsSpan(4, 4), 48);
        System.Text.Encoding.ASCII.GetBytes("workshop_hero").CopyTo(mdl, 12);
        BitConverter.TryWriteBytes(mdl.AsSpan(204, 4), 1);   // numtextures
        BitConverter.TryWriteBytes(mdl.AsSpan(208, 4), 256); // textureoffset
        BitConverter.TryWriteBytes(mdl.AsSpan(212, 4), 1);   // numcdtextures
        BitConverter.TryWriteBytes(mdl.AsSpan(216, 4), 320); // cdtextureoffset
        BitConverter.TryWriteBytes(mdl.AsSpan(256, 4), 96);  // rel offset from 256 -> 352
        BitConverter.TryWriteBytes(mdl.AsSpan(320, 4), 380); // abs string pos
        System.Text.Encoding.ASCII.GetBytes("hero\0").CopyTo(mdl, 352);
        System.Text.Encoding.ASCII.GetBytes("models/custom/\0").CopyTo(mdl, 380);
        File.WriteAllBytes(mdlPath, mdl);

        // Minimal IDSV v4 VVD (64 byte header + 3 x 48 byte vertices)
        var vvd = new byte[64 + 3 * 48];
        System.Text.Encoding.ASCII.GetBytes("IDSV").CopyTo(vvd, 0);
        BitConverter.TryWriteBytes(vvd.AsSpan(4, 4), 4);
        BitConverter.TryWriteBytes(vvd.AsSpan(12, 4), 1);   // numLODs
        BitConverter.TryWriteBytes(vvd.AsSpan(16, 4), 3);   // numLODVertexes[0]
        BitConverter.TryWriteBytes(vvd.AsSpan(48, 4), 0);   // numFixups
        BitConverter.TryWriteBytes(vvd.AsSpan(56, 4), 64);  // vertexDataStart
        static void PutVert(byte[] buf, int idx, float x, float y, float z)
        {
            int p = 64 + idx * 48;
            BitConverter.TryWriteBytes(buf.AsSpan(p + 16, 4), x);
            BitConverter.TryWriteBytes(buf.AsSpan(p + 20, 4), y);
            BitConverter.TryWriteBytes(buf.AsSpan(p + 24, 4), z);
            BitConverter.TryWriteBytes(buf.AsSpan(p + 36, 4), 1.0f);
        }
        PutVert(vvd, 0, 0, 0, 0);
        PutVert(vvd, 1, 10, 0, 0);
        PutVert(vvd, 2, 0, 0, 20);
        File.WriteAllBytes(vvdPath, vvd);

        // Minimal v7 dx90.vtx: FileHeader(36) + BodyPart(8) + Model(8) + LOD(12) + Mesh(9) + StripGroup(25) + 3 verts(27) + 3 idx(6) + Strip(27)
        var vtx = new byte[200];
        BitConverter.TryWriteBytes(vtx.AsSpan(0, 4), 7);
        BitConverter.TryWriteBytes(vtx.AsSpan(28, 4), 1);   // numBodyParts
        BitConverter.TryWriteBytes(vtx.AsSpan(32, 4), 36);  // bodyPartOffset
        // BodyPart @ 36
        BitConverter.TryWriteBytes(vtx.AsSpan(36, 4), 1);
        BitConverter.TryWriteBytes(vtx.AsSpan(40, 4), 8);   // modelOffset rel -> 44
        // Model @ 44
        BitConverter.TryWriteBytes(vtx.AsSpan(44, 4), 1);
        BitConverter.TryWriteBytes(vtx.AsSpan(48, 4), 8);   // lodOffset rel -> 52
        // LOD @ 52
        BitConverter.TryWriteBytes(vtx.AsSpan(52, 4), 1);
        BitConverter.TryWriteBytes(vtx.AsSpan(56, 4), 12);  // meshOffset rel -> 64
        // Mesh @ 64 (9 bytes)
        BitConverter.TryWriteBytes(vtx.AsSpan(64, 4), 1);
        BitConverter.TryWriteBytes(vtx.AsSpan(68, 4), 9);   // stripGroup rel -> 73
        // StripGroup @ 73 (25 bytes -> ends at 98)
        BitConverter.TryWriteBytes(vtx.AsSpan(73, 4), 3);   // numVerts
        BitConverter.TryWriteBytes(vtx.AsSpan(77, 4), 25);  // vertOff rel -> 98
        BitConverter.TryWriteBytes(vtx.AsSpan(81, 4), 3);   // numIndices
        BitConverter.TryWriteBytes(vtx.AsSpan(85, 4), 52);  // idxOff rel -> 125
        BitConverter.TryWriteBytes(vtx.AsSpan(89, 4), 1);   // numStrips
        BitConverter.TryWriteBytes(vtx.AsSpan(93, 4), 58);  // stripOff rel -> 131
        // Verts @ 98 (3 * 9 = 27 -> 125)
        for (ushort i = 0; i < 3; i++)
        {
            BitConverter.TryWriteBytes(vtx.AsSpan(98 + i * 9 + 4, 2), i);
            BitConverter.TryWriteBytes(vtx.AsSpan(125 + i * 2, 2), i);
        }
        // Strip @ 131 (27 bytes): numIdx=3, idxOff=0, flags=0x01 (trilist)
        BitConverter.TryWriteBytes(vtx.AsSpan(131, 4), 3);
        BitConverter.TryWriteBytes(vtx.AsSpan(135, 4), 0);
        vtx[131 + 18] = 0x01;
        File.WriteAllBytes(vtxPath, vtx);
    }

    private sealed class FakeGeminiFallbackHandler : HttpMessageHandler
    {
        public List<string> CalledUrls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            CalledUrls.Add(url);
            if (url.Contains("gemini-2.5-flash", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)
                {
                    Content = new StringContent("{\"error\":{\"code\":404,\"message\":\"models/gemini-2.5-flash deprecated; use models/gemini-3.8-flash\"}}")
                });
            }
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"ok-3.8\"}]}}]}")
            });
        }
    }

    private static void RunSuite(string name, Action body)
    {
        Console.WriteLine($"[RUN] {name}");
        try
        {
            body();
            Console.WriteLine($"[PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"[FAIL] {name}: {ex.Message}");
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (condition)
        {
            _passed++;
        }
        else
        {
            _failed++;
            throw new InvalidOperationException(message);
        }
    }

    private static int FirstDiffIndex(string a, string b)
    {
        int len = Math.Min(a.Length, b.Length);
        for (int i = 0; i < len; i++)
            if (a[i] != b[i]) return i;
        return len;
    }

    private static string Excerpt(string s, int idx)
    {
        int start = Math.Max(0, idx - 15);
        int len = Math.Min(35, s.Length - start);
        return s.Substring(start, len).Replace("\r", "\\r").Replace("\n", "\\n");
    }
}
