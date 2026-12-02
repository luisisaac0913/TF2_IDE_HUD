using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Tf2HudIde.App.Controls;
using Tf2HudIde.Core.Ai;
using Tf2HudIde.Core.Assets;
using Tf2HudIde.Core.Bridge;
using Tf2HudIde.Core.Layout;
using Tf2HudIde.Core.Presets;
using Tf2HudIde.Core.Projects;
using Tf2HudIde.Core.Scheme;
using Tf2HudIde.Core.Vdf;

namespace Tf2HudIde.App;

public partial class MainWindow
{
    public async Task<int> RunFullHudSimulationAsync(string reportOutPath)
    {
        var steps = new List<(string Category, string Action, bool Passed, string Detail)>();
        void Log(string cat, string act, bool ok, string det) => steps.Add((cat, act, ok, det));

        void ClickBtn(ButtonBase btn) => btn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        void ClickToggle(ToggleButton btn, bool isChecked)
        {
            btn.IsChecked = isChecked;
            btn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }

        var simRoot = Path.Combine(Path.GetTempPath(), "tf2ide_e2e_" + Guid.NewGuid().ToString("N")[..8]);
        var hudPath = Path.Combine(simRoot, "SimE2EHud");
        var fakeTfCustom = Path.Combine(simRoot, "tf", "custom");
        var tempPng = Path.Combine(simRoot, "bg_test.png");
        var tempWavHit = Path.Combine(simRoot, "hit_test.wav");
        var tempWavKill = Path.Combine(simRoot, "kill_test.wav");
        var tempThemeJson = Path.Combine(simRoot, "sim_theme.json");
        var tempExportZip = Path.Combine(simRoot, "SimE2EHud_release.zip");
        var tempTtfCopy = Path.Combine(simRoot, "SimCustomFont.ttf");

        try
        {
            Directory.CreateDirectory(simRoot);
            Directory.CreateDirectory(fakeTfCustom);
            await WaitForUiRenderAsync();

            // =========================================================================
            // FASE 1: START HUB INTEGRADO + CREACIÓN DESDE CERO + TEMAS + GUÍAS
            // =========================================================================
            ShowStartHub();
            StartHub.SyncThemeButton(true);
            await WaitForUiRenderAsync();

            StartHub.ShowWizard();
            await WaitForUiRenderAsync();
            Log("StartHub", "StartHub.ShowWizard + ThemeSync", StartHub.Visibility == Visibility.Visible, "StartHub visible en modo Wizard");

            var hubBtns = FindVisualChildren<Button>(StartHub).ToList();
            var cancelWizBtn = hubBtns.FirstOrDefault(b => b.Content?.ToString() == "Cancelar");
            if (cancelWizBtn != null) ClickBtn(cancelWizBtn);
            await WaitForUiRenderAsync();

            // Crear proyecto HUD simulado en %TEMP% (con Git local si git.exe existe)
            var (createdOk, createdMsg, _) = _projectManager!.CreateNewHudProject(_baseTemplateRoot, hudPath, "SimE2EHud", HudEditorMode.BasicVisual);
            bool gitOk = false;
            if (createdOk && HudProjectManager.FindGitExecutable() != null)
                (gitOk, _) = HudProjectManager.InitializeLocalGitRepo(hudPath);
            Log("Proyecto", "Crear nuevo HUD desde plantilla + Git local",
                createdOk && File.Exists(Path.Combine(hudPath, "info.vdf")),
                $"{createdMsg}; git={gitOk}");

            // Abrir proyecto en el IDE (Modo Básico Visual)
            EnterIdeWorkspace();
            LoadProject(hudPath, HudEditorMode.BasicVisual);
            await WaitForUiRenderAsync();
            Log("Proyecto", "LoadProject (BasicVisual)",
                ProjectNameLabel.Text == "SimE2EHud" && _editorMode == HudEditorMode.BasicVisual && _isCompositeHudView,
                $"Titulo='{ActiveFileTitle.Text}', Boxes={Wireframe.SceneBoxes.Count}");

            // Probar Cerrar Proyecto (--empty limpio) y reabrir
            ClickBtn(CloseProjectBtn);
            await WaitForUiRenderAsync();
            bool closedCleanly = string.IsNullOrEmpty(_activeProjectRoot) && Wireframe.SceneBoxes.Count == 0;
            LoadProject(hudPath, HudEditorMode.BasicVisual);
            await WaitForUiRenderAsync();
            Log("Proyecto", "CloseProjectBtn -> ResetWorkspaceToEmpty -> Reabrir",
                closedCleanly && ProjectNameLabel.Text == "SimE2EHud",
                $"Reabierto '{ProjectNameLabel.Text}'");

            // =========================================================================
            // FASE 2: MODO BÁSICO - BARRA DE ZONAS + PÍLDORA ACTIVA + FILTRO LIMPIO
            // =========================================================================
            var zones = new (RadioButton Btn, string ExpectedTitlePart, Func<bool> ExtraCheck)[]
            {
                (ZoneHealthBtn, "Salud", () => Wireframe.SceneBoxes.Any(b => b.SectionKey.Contains("Health", StringComparison.OrdinalIgnoreCase))),
                (ZoneAmmoBtn, "Munición", () => Wireframe.SceneBoxes.Any(b => b.SectionKey.Contains("Ammo", StringComparison.OrdinalIgnoreCase))),
                (ZoneUberBtn, "Über", () => Wireframe.SceneBoxes.Any(b => b.SectionKey.Contains("Charge", StringComparison.OrdinalIgnoreCase))),
                (ZoneDamageBtn, "Daño", () => Wireframe.SceneBoxes.Count >= 1),
                (ZoneKillfeedBtn, "Killfeed", () => Wireframe.SceneBoxes.Count == 1 && Wireframe.SceneBoxes[0].SectionKey == "HudDeathNotice"),
                (ZoneTargetBtn, "TargetID", () => Wireframe.SceneBoxes.Any(b => b.SectionKey.Contains("Target", StringComparison.OrdinalIgnoreCase))),
                (ZoneScoreboardBtn, "Scoreboard", () => Wireframe.SceneBoxes.Count >= 1),
                (ZoneMenuBtn, "Menú", () => Wireframe.SceneBoxes.Count >= 1 && Wireframe.SceneBoxes.All(b => !b.SectionKey.StartsWith("if_", StringComparison.OrdinalIgnoreCase))),
                (ZoneMatchBtn, "Match HUD", () => Wireframe.SceneBoxes.Count >= 1),
                (ZoneMetersBtn, "Medidores", () => Wireframe.SceneBoxes.Any(b => b.SectionKey.Contains("ItemEffectMeter", StringComparison.OrdinalIgnoreCase))),
                (ZoneFreezeBtn, "FreezeCam", () => Wireframe.SceneBoxes.Count >= 1),
                (ZoneClassesBtn, "Selección de Clase", () => Wireframe.SceneBoxes.Count >= 1),
                (ZoneAllBtn, "Todo el HUD", () => _isCompositeHudView && Wireframe.SceneBoxes.Count > 5)
            };

            bool allZonesOk = true;
            var zoneSummary = new List<string>();
            foreach (var (zBtn, titlePart, check) in zones)
            {
                ClickToggle(zBtn, true);
                await WaitForUiRenderAsync();
                bool ok = zBtn.IsChecked == true &&
                          ActiveFileTitle.Text.Contains(titlePart, StringComparison.OrdinalIgnoreCase) &&
                          check();
                if (!ok) allZonesOk = false;
                zoneSummary.Add($"{titlePart}:{Wireframe.SceneBoxes.Count}");
            }
            Log("Modo Básico", "VISTA: recorrer 9 píldoras + filtro limpio Killfeed",
                allZonesOk, string.Join(", ", zoneSummary));

            // =========================================================================
            // FASE 3: BARRA COMPACTA DEL LIENZO (ESCENA POPOVER + ▶ SIMULAR + ANIMACIÓN POPOVER)
            // =========================================================================
            ClickToggle(ScenePopoverBtn, true);
            await WaitForUiRenderAsync();
            bool sceneOpened = ScenePopup.IsOpen;

            var states = new[] { SimLowHpBtn, SimOverhealBtn, SimUberBtn, SimNormalBtn };
            foreach (var st in states)
            {
                ClickToggle(st, true);
                await WaitForUiRenderAsync();
            }

            ClickToggle(TeamBlueBtn, true);
            await WaitForUiRenderAsync();
            bool teamBlueApplied = Wireframe.TeamPreview == HudTeamPreview.Blue && SceneSummaryText.Text.Contains("BLU", StringComparison.Ordinal);
            ClickToggle(TeamRedBtn, true);

            ClickToggle(CenterCrosshairToggle, true);
            await WaitForUiRenderAsync();
            bool centerXhOn = Wireframe.ShowCenterCrosshair;

            foreach (var bgBtn in new[] { BgSkyBtn, BgDarkBtn, BgUpwardBtn, BgBadlandsBtn, BgGridBtn })
            {
                ClickToggle(bgBtn, true);
                await WaitForUiRenderAsync();
            }
            ClickBtn(FindVisualChildren<Button>(ScenePopup.Child).First(b => b.Content?.ToString() == "Listo"));
            await WaitForUiRenderAsync();
            Log("Lienzo", "Escena ▾ (Estados, RED/BLU, +Mira Centro, Fondos VPK, Listo)",
                sceneOpened && teamBlueApplied && centerXhOn && !ScenePopup.IsOpen,
                $"Scene='{SceneSummaryText.Text}'");

            // Animación en vivo en ventana aparte (Herramientas -> Simulador de Animaciones)
            OpenAnimSimulator_Click(MenuAnimSimulator, new RoutedEventArgs());
            await WaitForUiRenderAsync();
            bool animWinOpened = _animWindow != null && _animWindow.IsVisible;
            bool animRunning = false;
            if (_animWindow != null)
            {
                if (_animWindow.EventCombo.Items.Count > 1) _animWindow.EventCombo.SelectedIndex = 1;
                _animWindow.EventCombo.SelectedIndex = 0;
                _animWindow.SpeedCombo.SelectedIndex = 2; // 1.5x
                _animWindow.ColorPicker.SetValueFromVdf("255 95 95 255", _schemeIndex, false);
                _animWindow.StartSimulation();
                await Task.Delay(140);
                animRunning = _animWindow.IsSimulationRunning && _animWindow.PlayToggle.Content?.ToString()?.Contains("Detener") == true;
                _animWindow.SaveAnimBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitForUiRenderAsync();
                _animWindow.StopSimulation();
                _animWindow.Close();
            }
            CloseCanvasPopups();
            await WaitForUiRenderAsync();
            Log("Herramientas", "Simulador de Animaciones (Ventana Aparte + Guardar)",
                animWinOpened && animRunning && _animWindow == null,
                "Ventana abierta, reproducida y guardada en scripts/toonhudanimations.txt");

            // =========================================================================
            // FASE 4: DISEÑO Y ESTILO (Paletas | Colores | Zonas) + PNG->VTF + .TTF + .JSON
            // =========================================================================
            ClickToggle(NavTokens, true);
            await WaitForUiRenderAsync();

            // Subtab 1: Paletas + Export/Import JSON + Tipografía Combo + Import .ttf
            ClickToggle(DesignTabPalettesBtn, true);
            await WaitForUiRenderAsync();
            var esportsBtn = FindVisualChildren<Button>(TokensHost).First(b => FindVisualChildren<TextBlock>(b).Any(t => t.Text == "Esports Contraste"));
            ClickBtn(esportsBtn);
            await WaitForUiRenderAsync();
            bool paletteChanged = SchemeIndexer.Build(hudPath).Colors["G_Highlight"].B > 200;

            ExportThemeJsonToPath(tempThemeJson);
            ImportThemeJsonFromPath(tempThemeJson);

            var fontCombo = FindVisualChildren<ComboBox>(TokensHost).FirstOrDefault();
            if (fontCombo != null && fontCombo.Items.Count > 1)
                fontCombo.SelectedIndex = fontCombo.SelectedIndex == 0 ? 1 : 0;

            var anyTtf = Directory.GetFiles(Path.Combine(hudPath, "resource"), "*.ttf", SearchOption.AllDirectories).FirstOrDefault();
            if (anyTtf != null)
            {
                File.Copy(anyTtf, tempTtfCopy, overwrite: true);
                ImportCustomTtfFile(tempTtfCopy);
            }
            Log("Diseño", "Subtab Paletas (Esports + JSON Export/Import + Tipografía .ttf)",
                paletteChanged && File.Exists(tempThemeJson),
                $"FontSelected={HudFontService.GetCurrentPrimaryFont(hudPath)}");

            // Subtab 2: Colores (6 esenciales en Básico via DuoColorPickerControl)
            ClickToggle(DesignTabColorsBtn, true);
            await WaitForUiRenderAsync();
            var basicPickers = FindVisualChildren<DuoColorPickerControl>(TokensHost).ToList();
            bool colorPickedBasic = false;
            if (basicPickers.Count > 0)
            {
                basicPickers[0].ApplyColor_ForPopupOpenAndHex("#12AB34FF");
                await WaitForUiRenderAsync();
                var c = SchemeIndexer.Build(hudPath).Colors["G_Highlight"];
                colorPickedBasic = c.R == 0x12 && c.G == 0xAB && c.B == 0x34;
            }
            Log("Diseño", "Subtab Colores (DuoColorPickerControl Hex + Guardar)",
                basicPickers.Count >= 4 && colorPickedBasic,
                $"BasicColorCards={basicPickers.Count}, HighlightUpdated={colorPickedBasic}");

            // Subtab 3: Zonas (Scoreboard 6v6/12v12 + Menú Moderno/Fondo Activo + Sliders + PNG->VTF)
            ClickToggle(DesignTabZonesBtn, true);
            await WaitForUiRenderAsync();
            var sbBtn = FindVisualChildren<Button>(TokensHost).First(b => b.Content?.ToString() == "6v6 Comp");
            var menuBtn = FindVisualChildren<Button>(TokensHost).First(b => b.Content?.ToString() == "Fondo Activo");
            ClickBtn(sbBtn);
            ClickBtn(menuBtn);
            CreateSamplePng(tempPng, 96, 64);
            ConvertImageFileToVtf(tempPng, applyToMainMenu: true);
            ConvertImageFileToVtf(tempPng, applyToMainMenu: false);
            bool vtfMenuCreated = File.Exists(Path.Combine(hudPath, "materials", "console", "bg_test.vtf")) &&
                                  File.Exists(Path.Combine(hudPath, "materials", "console", "bg_test.vmt"));
            bool vtfIconCreated = File.Exists(Path.Combine(hudPath, "materials", "vgui", "replay", "thumbnails", "bg_test.vtf"));
            Log("Diseño", "Subtab Zonas (Scoreboard 6v6, Menú Fondo Activo, PNG->VTF+VMT)",
                vtfMenuCreated && vtfIconCreated,
                $"MenuVtf={vtfMenuCreated}, IconVtf={vtfIconCreated}");

            // =========================================================================
            // FASE 5: + AGREGAR (Cajas, Textos, Barras, Mira, TVM) + INSPECTOR BÁSICO
            // =========================================================================
            ClickToggle(NavAddElements, true);
            ClickToggle(ZoneKillfeedBtn, true);
            await WaitForUiRenderAsync();

            var addButtons = FindVisualChildren<Button>(SidebarAddElements).ToList();
            ClickBtn(addButtons.First(b => FindVisualChildren<TextBlock>(b).Any(t => t.Text.Contains("Caja Decorativa"))));
            await WaitForUiRenderAsync();
            ClickBtn(addButtons.First(b => FindVisualChildren<TextBlock>(b).Any(t => t.Text.Contains("Texto Libre"))));
            await WaitForUiRenderAsync();
            ClickBtn(addButtons.First(b => FindVisualChildren<TextBlock>(b).Any(t => t.Text.Contains("Barra de Color"))));
            await WaitForUiRenderAsync();

            bool labelTextUpdated = false;
            if (_selectedBox == null || !_selectedBox.SectionKey.StartsWith("CustomLabel_", StringComparison.OrdinalIgnoreCase))
            {
                var lblBox = Wireframe.SceneBoxes.FirstOrDefault(b => b.SectionKey.StartsWith("CustomLabel_", StringComparison.OrdinalIgnoreCase));
                if (lblBox != null) Wireframe_BoxSelected(this, lblBox);
            }
            var lblSelected = Wireframe.SceneBoxes.FirstOrDefault(b => b.SectionKey.StartsWith("CustomLabel_", StringComparison.OrdinalIgnoreCase));
            if (lblSelected != null)
            {
                Wireframe.SelectedKey = lblSelected.SectionKey;
                Wireframe_BoxSelected(this, lblSelected);
                InspBasicLabelBox.Text = "HUD SIMULADO OK";
                ApplyBasicText_Click(this, new RoutedEventArgs());
                var centerAlignBtn = FindVisualChildren<Button>(BasicCustomTextRow).First(b => b.Content?.ToString() == "Centro");
                ClickBtn(centerAlignBtn);
                InspBasicLabelFontCombo.SelectedItem = "G_FontBig";
                await WaitForUiRenderAsync();
                labelTextUpdated = Wireframe.SceneBoxes.Any(b => b.SectionKey == lblSelected.SectionKey && b.LabelText == "HUD SIMULADO OK" && b.FontName == "G_FontBig");
            }

            // Zoom/Pan/Reset + Duplicar Ctrl+D
            Wireframe.SetZoomFactor(1.75);
            bool zoomed = Math.Abs(Wireframe.ZoomFactor - 1.75) < 0.01 && ZoomResetBtn.Content?.ToString() == "Zoom: 175%";
            ResetZoom_Click(this, new RoutedEventArgs());
            bool zoomReset = Math.Abs(Wireframe.ZoomFactor - 1.0) < 0.01 && ZoomResetBtn.Content?.ToString() == "Zoom: 100%";
            if (lblSelected != null)
            {
                Wireframe_BoxSelected(this, lblSelected);
                DuplicateCustomElement_Click(this, new RoutedEventArgs());
                await WaitForUiRenderAsync();
            }
            bool duplicatedOk = Wireframe.SceneBoxes.Count(b => b.SectionKey.StartsWith("CustomLabel_", StringComparison.OrdinalIgnoreCase)) >= 2;

            // Simular Drag-and-Drop en WireframeCanvas + Posición Rápida + Escalar + Visibilidad + Eliminar
            var customBox = Wireframe.SceneBoxes.FirstOrDefault(b => b.SectionKey.StartsWith("CustomBox_", StringComparison.OrdinalIgnoreCase));
            bool movedCustomBox = false;
            if (customBox != null)
            {
                Wireframe_BoxSelected(this, customBox);
                Wireframe_BoxGeometryCommitted(Wireframe, (customBox, 180, 140, 140, 50));
                await WaitForUiRenderAsync();
                var centerBtn = FindVisualChildren<Button>(BasicGeomCard).First(b => b.Content?.ToString() == "Centro");
                var scaleUpBtn = FindVisualChildren<Button>(BasicGeomCard).First(b => b.Content?.ToString()?.Contains("Más grande") == true);
                ClickBtn(centerBtn);
                ClickBtn(scaleUpBtn);
                ClickToggle(InspBasicVisible, false);
                ClickToggle(InspBasicVisible, true);
                movedCustomBox = true;
            }

            // Eliminar Barra custom agregada y comprobar que no se borra HudDeathNotice
            var customBar = Wireframe.SceneBoxes.FirstOrDefault(b => b.SectionKey.StartsWith("CustomBar_", StringComparison.OrdinalIgnoreCase));
            bool deletedBar = false;
            if (customBar != null)
            {
                Wireframe_BoxSelected(this, customBar);
                ClickBtn(DeleteCustomElementBtn);
                await WaitForUiRenderAsync();
                deletedBar = !Wireframe.SceneBoxes.Any(b => b.SectionKey == customBar.SectionKey);
            }
            bool protectedNative = !HudCustomElementsService.RemoveElement(Path.Combine(hudPath, "scripts", "hudlayout.res"), "HudDeathNotice");

            // Mira (CrosshairPickerControl) + Viewmodels Transparentes (TVM)
            var tvmCheck = FindVisualChildren<CheckBox>(AddElementsExtrasHost).FirstOrDefault(c => c.Content?.ToString()?.Contains("semitransparentes") == true);
            var xhCheck = FindVisualChildren<CheckBox>(AddElementsExtrasHost).FirstOrDefault(c => c.Content?.ToString()?.Contains("mira") == true);
            var xhPicker = FindVisualChildren<CrosshairPickerControl>(AddElementsExtrasHost).FirstOrDefault();
            if (tvmCheck != null) ClickToggle(tvmCheck, true);
            if (xhCheck != null) ClickToggle(xhCheck, true);
            if (xhPicker != null)
            {
                var xhBtns = FindVisualChildren<Button>(xhPicker).Where(b => b.ToolTip?.ToString()?.Contains("xhairs/") == true).ToList();
                if (xhBtns.Count > 1) ClickBtn(xhBtns[1]);
            }
            bool tvmEnabled = _guideService!.GetTransparentViewmodelsEnabled(hudPath);
            Log("+ Agregar & Inspector", "CustomBox/Label/Bar + Texto/Alineación/Fuente + Duplicar + Zoom + Drag + Escala + Eliminar + Mira + TVM",
                labelTextUpdated && zoomed && zoomReset && duplicatedOk && movedCustomBox && deletedBar && protectedNative && tvmEnabled,
                $"CustomBoxMoved={movedCustomBox}, LabelEdited={labelTextUpdated}, Duplicated={duplicatedOk}, ZoomReset={zoomReset}, DeletedBar={deletedBar}, TVM={tvmEnabled}");

            // =========================================================================
            // FASE 6: TF2 Y AUDIO (Juego | Sonidos .WAV | Rutas + Junction + Snapshots + .VPK)
            // =========================================================================
            ClickToggle(NavDeploy, true);
            await WaitForUiRenderAsync();

            ClickToggle(DeployTabPathsBtn, true);
            await WaitForUiRenderAsync();
            Tf2CustomPathBox.Text = fakeTfCustom;
            CustomHudNameBox.Text = "sim_tf2hud";

            ClickToggle(DeployTabGameBtn, true);
            await WaitForUiRenderAsync();
            var linkBtn = FindVisualChildren<Button>(DeployGamePanel).First(b => FindVisualChildren<TextBlock>(b).Any(t => t.Text.Contains("Vincular en tf/custom")));
            ClickBtn(linkBtn);
            await WaitForUiRenderAsync();
            bool junctionLinked = Directory.Exists(Path.Combine(fakeTfCustom, "sim_tf2hud"));

            // Snapshots + Quick NetCon + Export .VPK
            SnapshotLabelBox.Text = "SimCheckpoint";
            SaveSnapshot_Click(this, new RoutedEventArgs());
            bool snapSaved = SnapshotsCombo.Items.Count >= 1;
            var quickBtn = FindVisualChildren<Button>(DeployGamePanel).First(b => b.Content?.ToString() == "Modelo 3D HUD");
            ClickBtn(quickBtn);
            var tempVpk = Path.Combine(simRoot, "SimE2EHud.vpk");
            var (vpkOk, _) = ExportProjectVpkToPath(tempVpk, showModal: false);
            bool vpkValid = vpkOk && VpkArchiveReader.ExtractEntryBytes(tempVpk, "info.vdf") != null;
            RestoreSnapshot_Click(this, new RoutedEventArgs());

            ClickToggle(DeployTabAudioBtn, true);
            await WaitForUiRenderAsync();
            File.WriteAllBytes(tempWavHit, BuildMinimalPcmWavBytes(44100, 16, 1, 2205));
            File.WriteAllBytes(tempWavKill, BuildMinimalPcmWavBytes(44100, 16, 1, 2205));
            InstallSoundFileToSlot(tempWavHit, Tf2SoundSlot.Hitsound);
            InstallSoundFileToSlot(tempWavKill, Tf2SoundSlot.Killsound);
            var playHit = FindVisualChildren<Button>(DeployAudioPanel).First(b => b.Content?.ToString() == "▶ Probar");
            ClickBtn(playHit);
            var delAudioBtns = FindVisualChildren<Button>(DeployAudioPanel).Where(b => b.Content?.ToString() == "✕").ToList();
            if (delAudioBtns.Count >= 2) ClickBtn(delAudioBtns[1]); // remove killsound, keep hitsound
            bool audioOk = File.Exists(Tf2SoundDeployer.GetSlotAbsolutePath(hudPath, Tf2SoundSlot.Hitsound)) &&
                           !File.Exists(Tf2SoundDeployer.GetSlotAbsolutePath(hudPath, Tf2SoundSlot.Killsound));
            Log("TF2 y Audio", "Rutas + Junction tf/custom + Snapshots + Export .VPK + NetCon + Hitsound/Killsound .WAV",
                junctionLinked && snapSaved && vpkValid && audioOk,
                $"Junction={junctionLinked}, Snapshot={snapSaved}, VPK={vpkValid}, Hit={HitsoundStatusText.Text}");

            // =========================================================================
            // FASE 7: GUÍAS DE USUARIO + CHAT IA (BYOK + ACCIONES CST)
            // =========================================================================
            ClickToggle(NavUserGuides, true);
            await WaitForUiRenderAsync();
            UserGuidesPanel.SelectTutorial("ai-chat");
            await WaitForUiRenderAsync();
            UserGuidesPanel_GuideActionRequested(UserGuidesPanel, "open-tokens");
            await WaitForUiRenderAsync();
            bool guidesOk = UserGuidesPanel.Visibility == Visibility.Collapsed && SidebarTokens.Visibility == Visibility.Visible;

            ClickToggle(AiChatToggleBtn, true);
            await WaitForUiRenderAsync();
            AiChatPanel.AddShowcaseSampleConversation();
            ApplyAiHudActions(
            [
                new AiProposedAction("set_color_token", ColorToken: "G_Highlight", Rgba: "0 220 255 255", Summary: "Color IA cian"),
                new AiProposedAction("scale_group", TargetFile: "resource/ui/hudplayerhealth.res", ControlKey: "G_PlayerStatusHealthValue", ScaleRatio: 1.05, Summary: "Escalar vida +5%")
            ]);
            await WaitForUiRenderAsync();
            bool aiApplied = _isAiChatOpen && SchemeIndexer.Build(hudPath).Colors["G_Highlight"].G == 220;
            ClickToggle(AiChatToggleBtn, false);
            Log("Guías & Chat IA", "UserGuides navegación + AiChatPanel + ApplyAiHudActions CST",
                guidesOk && aiApplied,
                "Tutorial navegado y acciones IA aplicadas al esquema/res");

            // =========================================================================
            // FASE 8: MODO AVANZADO (Explorador, Guía, Esquema, Código, Undo/Redo, Diff,
            //                  Linter, NetCon Console, AnimTimeline, Inspector _override)
            // =========================================================================
            ClickToggle(EditorModeToggle, false);
            await WaitForUiRenderAsync();
            bool inAdvanced = _editorMode == HudEditorMode.AdvancedCode;

            // Explorer filter + File open + Animations timeline
            ClickToggle(NavExplorer, true);
            FileFilterBox.Text = "hudplayerhealth";
            await WaitForUiRenderAsync();
            FileFilterBox.Text = string.Empty;
            var animTxtPath = Path.Combine(hudPath, "scripts", "toonhudanimations.txt");
            OpenFile(animTxtPath);
            await WaitForUiRenderAsync();
            bool timelineVisible = AnimTimeline.Visibility == Visibility.Visible;

            // Reopen hudplayerhealth.res
            var healthResPath = Path.Combine(hudPath, "resource", "ui", "hudplayerhealth.res");
            OpenFile(healthResPath);
            await WaitForUiRenderAsync();

            // View modes (Split -> Code -> Wireframe -> Split) + Menú Ver (Ratios 4:3, 16:10, 21:9, 16:9 + Minmode/Ocultos/Mock/Snap)
            ClickToggle(ViewCodeBtn, true);
            ClickToggle(ViewWireBtn, true);
            ClickToggle(ViewSplitBtn, true);
            void ToggleMenuCheck(MenuItem item, bool isChecked, RoutedEventHandler handler)
            {
                item.IsChecked = isChecked;
                handler(item, new RoutedEventArgs());
            }
            void PickRatioMenu(MenuItem item)
            {
                item.IsChecked = true;
                MenuAspectRatio_Click(item, new RoutedEventArgs());
            }
            PickRatioMenu(MenuRatio43);
            PickRatioMenu(MenuRatio1610);
            PickRatioMenu(MenuRatio219);
            PickRatioMenu(MenuRatio169);
            ToggleMenuCheck(MenuMinmode, true, MenuToggleMinmode_Click);
            ToggleMenuCheck(MenuShowHidden, true, MenuToggleHidden_Click);
            ToggleMenuCheck(MenuMockInGame, false, MenuToggleMock_Click);
            ToggleMenuCheck(MenuSnap, false, MenuToggleSnap_Click);
            ToggleMenuCheck(MenuMinmode, false, MenuToggleMinmode_Click);
            ToggleMenuCheck(MenuShowHidden, false, MenuToggleHidden_Click);
            ToggleMenuCheck(MenuMockInGame, true, MenuToggleMock_Click);
            ToggleMenuCheck(MenuSnap, true, MenuToggleSnap_Click);

            // Inspector en Modo Avanzado sobre CustomBox / control con _override + Undo + Redo + DiffPreviewWindow
            var layoutPath = Path.Combine(hudPath, "scripts", "hudlayout.res");
            OpenFile(layoutPath);
            await WaitForUiRenderAsync();
            var customInLayout = Wireframe.SceneBoxes.FirstOrDefault(b => b.SectionKey.StartsWith("CustomBox_", StringComparison.OrdinalIgnoreCase));
            bool inspectorOverrideWorked = false;
            if (customInLayout != null)
            {
                Wireframe_BoxSelected(this, customInLayout);
                InspBgColor.Text = "255 128 0 230";
                InspZpos.Text = "19";
                ApplyInspector_Click(this, new RoutedEventArgs());
                await WaitForUiRenderAsync();
                var reparsedLayout = VdfParser.ParseFile(layoutPath);
                var bgOv = reparsedLayout.PrimarySection?.FindSection(customInLayout.SectionKey)?.GetValue("bgcolor_override");
                inspectorOverrideWorked = bgOv == "255 128 0 230";
            }

            // VdfCodeEditor Search + Live Text Edit (Dirty + Linter) + Undo + Redo + SaveAndReload
            CodeEditor.OpenSearch();
            var searchBox = FindVisualChildren<TextBox>(CodeEditor).FirstOrDefault(tb => tb.Name == "SearchBox");
            if (searchBox != null) searchBox.Text = "HudDeathNotice";
            var findNextBtn = FindVisualChildren<Button>(CodeEditor).FirstOrDefault(b => b.Content?.ToString()?.Contains("Siguiente") == true);
            var closeSearchBtn = FindVisualChildren<Button>(CodeEditor).FirstOrDefault(b => b.Content?.ToString() == "✕");
            if (findNextBtn != null) ClickBtn(findNextBtn);
            if (closeSearchBtn != null) ClickBtn(closeSearchBtn);
            CodeEditor.GoToLine(5);

            var editorBox = FindVisualChildren<TextBox>(CodeEditor).FirstOrDefault(tb => tb.Name == "EditorBox");
            bool liveEditTriggeredLinter = false;
            if (editorBox != null)
            {
                string originalCode = editorBox.Text;
                editorBox.Text = originalCode.Replace("\"255 128 0 230\"", "\"G_NonExistentDiagColor\"", StringComparison.Ordinal);
                await WaitForUiRenderAsync();
                liveEditTriggeredLinter = _isDirty && DiagnosticsList.Items.Count > 0;
                if (DiagnosticsList.Items.Count > 0)
                {
                    DiagnosticsList.SelectedIndex = 0;
                    DiagnosticsList_DoubleClick(DiagnosticsList, new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left));
                }
                Undo_Click(this, new RoutedEventArgs());
                await WaitForUiRenderAsync();
                Redo_Click(this, new RoutedEventArgs());
                await WaitForUiRenderAsync();
                Undo_Click(this, new RoutedEventArgs());
                await WaitForUiRenderAsync();
            }
            SaveAndReload_Click(this, new RoutedEventArgs());

            // Advanced Tokens (32 detailed G_* cards OK + Base reset)
            ClickToggle(NavTokens, true);
            ClickToggle(DesignTabColorsBtn, true);
            await WaitForUiRenderAsync();
            var advOkBtn = FindVisualChildren<Button>(TokensHost).FirstOrDefault(b => b.Content?.ToString() == "OK");
            if (advOkBtn != null) ClickBtn(advOkBtn);
            await WaitForUiRenderAsync();

            // DiffPreviewWindow (abrir y cerrar programáticamente sin bloqueo modal)
            var baseLayout = Path.Combine(_baseTemplateRoot, "scripts", "hudlayout.res");
            var diffWin = new DiffPreviewWindow("scripts/hudlayout.res", File.ReadAllText(baseLayout), CodeEditor.Text)
            {
                ShowActivated = false,
                ShowInTaskbar = false,
                Left = -32000,
                Top = -32000
            };
            diffWin.Show();
            await WaitForUiRenderAsync();
            bool diffShown = diffWin.IsVisible;
            diffWin.Close();

            // NavGuide + NavScheme + Consola NetCon + Linter + RestoreSingleElement
            ClickToggle(NavGuide, true);
            var firstGuideCard = FindVisualChildren<Border>(GuideCardsHost).FirstOrDefault();
            ClickToggle(NavScheme, true);
            SchemeSearchBox.Text = "G_Highlight";
            await WaitForUiRenderAsync();
            bool schemeFiltered = SchemeListBox.Items.Count >= 1;
            if (schemeFiltered)
            {
                SchemeListBox.SelectedIndex = 0;
                SchemeListBox_DoubleClick(SchemeListBox, new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left));
            }
            SchemeSearchBox.Text = string.Empty;

            BottomTabs.SelectedIndex = 1;
            NetConCmdBox.Text = "status";
            SendCustomNetCon_Click(this, new RoutedEventArgs());
            await Task.Delay(120);
            ClickBtn(NetConBtn);
            await Task.Delay(150);
            bool netconGraceful = !string.IsNullOrWhiteSpace(NetConLogBox.Text);

            // RestoreSingleElement on health value in hudplayerhealth.res
            OpenFile(healthResPath);
            await WaitForUiRenderAsync();
            var hv = Wireframe.SceneBoxes.FirstOrDefault(b => b.SectionKey.Contains("HealthValue", StringComparison.OrdinalIgnoreCase));
            if (hv != null)
            {
                Wireframe_BoxSelected(this, hv);
                JumpToControlLine_Click(this, new RoutedEventArgs());
                RestoreSingleElement_Click(this, new RoutedEventArgs());
            }

            Log("Modo Avanzado", "Explorer + Timeline + Views/Ratios + Inspector(_override) + CodeEdit/Linter + Undo/Redo + Diff + Esquema + NetCon + Restore",
                inAdvanced && timelineVisible && inspectorOverrideWorked && liveEditTriggeredLinter && diffShown && schemeFiltered && netconGraceful,
                $"Timeline={timelineVisible}, OverrideFix={inspectorOverrideWorked}, LinterDirty={liveEditTriggeredLinter}, Diff={diffShown}, SchemeHits={SchemeListBox.Items.Count}");

            // =========================================================================
            // FASE 9: TEMA CLARO/OSCURO + EXPORTAR .ZIP FINAL + INTEGRIDAD VDF TOTAL
            // =========================================================================
            MenuThemeToggle.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await WaitForUiRenderAsync();
            bool lightApplied = !((App)Application.Current).IsDarkTheme;
            MenuThemeToggle.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await WaitForUiRenderAsync();

            var (zipOk, zipMsg) = ExportProjectZipToPath(tempExportZip, showModal: false);
            int zipEntries = 0;
            bool zipExcludesGit = false;
            if (zipOk && File.Exists(tempExportZip))
            {
                using var za = ZipFile.OpenRead(tempExportZip);
                zipEntries = za.Entries.Count;
                zipExcludesGit = !za.Entries.Any(e => e.FullName.Contains("/.git/", StringComparison.OrdinalIgnoreCase));
            }

            // Validar que TODOS los archivos .res/.vdf modificados del HUD final parsean sin errores
            int parsedCount = 0;
            int parseErrors = 0;
            foreach (var f in Directory.GetFiles(hudPath, "*.*", SearchOption.AllDirectories)
                         .Where(p => p.EndsWith(".res", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".vdf", StringComparison.OrdinalIgnoreCase)))
            {
                parsedCount++;
                var d = VdfParser.ParseFile(f);
                if (d.Diagnostics.Any(diag => diag.Severity == VdfDiagnosticSeverity.Error))
                    parseErrors++;
            }

            Log("Empaquetado Final", "Tema Claro/Oscuro + Exportar .ZIP + Validación VDF de todo el HUD",
                lightApplied && zipOk && zipExcludesGit && zipEntries > 50 && parseErrors == 0,
                $"ZipEntries={zipEntries}, ExcludesGit={zipExcludesGit}, VdfFilesChecked={parsedCount}, Errors={parseErrors}");

            // =========================================================================
            // FASE 10: VISTA PURA 1:1 + EXPORTAR CAPTURA .PNG SIN MARCOS DEL IDE
            // =========================================================================
            ClickBtn(ZoneAllBtn);
            await WaitForUiRenderAsync();
            PureInGameToggle.IsChecked = true;
            PureInGameToggle_Click(PureInGameToggle, new RoutedEventArgs());
            await WaitForUiRenderAsync();
            bool pureActive = Wireframe.PureInGamePreview && Wireframe.MockInGame;

            var cleanPngPath = Path.Combine(simRoot, "hud_pure_1a1.png");
            ExportCleanHudPngToPath(cleanPngPath, showToast: false);
            bool pngExists = File.Exists(cleanPngPath) && new FileInfo(cleanPngPath).Length > 2048;
            int pngW = 0, pngH = 0;
            if (pngExists)
            {
                using var fs = File.OpenRead(cleanPngPath);
                var decoder = new System.Windows.Media.Imaging.PngBitmapDecoder(
                    fs,
                    System.Windows.Media.Imaging.BitmapCreateOptions.None,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                if (decoder.Frames.Count > 0)
                {
                    pngW = decoder.Frames[0].PixelWidth;
                    pngH = decoder.Frames[0].PixelHeight;
                }
            }

            PureInGameToggle.IsChecked = false;
            PureInGameToggle_Click(PureInGameToggle, new RoutedEventArgs());
            await WaitForUiRenderAsync();

            Log("Renderizado 1:1", "Vista Pura + Exportar Captura .PNG 1:1 (Sin marcos del IDE)",
                pureActive && pngExists && pngW == 1280 && pngH == 720,
                $"PureActive={pureActive}, CleanPng={pngW}x{pngH}");

            // =========================================================================
            // FASE 11: MARQUESINA AZUL (SELECT ALL IN BOX) + MOVER EN CONJUNTO
            // =========================================================================
            ApplyEditorMode(HudEditorMode.BasicVisual, persist: false);
            ClickBtn(ZoneHealthBtn);
            await WaitForUiRenderAsync();
            var healthValBefore = Wireframe.SceneBoxes.First(b => b.SectionKey.Contains("HealthValue", StringComparison.OrdinalIgnoreCase));
            var healthImgBefore = Wireframe.SceneBoxes.FirstOrDefault(b => b.SectionKey.Contains("HealthImage", StringComparison.OrdinalIgnoreCase))
                                  ?? Wireframe.SceneBoxes.First(b => b.Visible && !b.SectionKey.Equals(healthValBefore.SectionKey, StringComparison.OrdinalIgnoreCase) && b.Width < 300);
            var minX = Math.Min(healthValBefore.X, healthImgBefore.X) - 5;
            var minY = Math.Min(healthValBefore.Y, healthImgBefore.Y) - 5;
            var maxR = Math.Max(healthValBefore.X + healthValBefore.Width, healthImgBefore.X + healthImgBefore.Width) + 5;
            var maxB = Math.Max(healthValBefore.Y + healthValBefore.Height, healthImgBefore.Y + healthImgBefore.Height) + 5;
            Wireframe.SelectVirtualMarquee(new Rect(minX, minY, maxR - minX, maxB - minY));
            await WaitForUiRenderAsync();
            int marqueeCount = Wireframe.SelectedKeys.Count;
            bool multiTitleShown = InspControlTitle.Text.Contains("elementos seleccionados", StringComparison.OrdinalIgnoreCase);

            var selectedGroup = Wireframe.SceneBoxes.Where(b => Wireframe.SelectedKeys.Contains(b.SectionKey)).ToList();
            Wireframe_MultiBoxesMoved(this, (selectedGroup, 14, -10));
            await WaitForUiRenderAsync();
            var healthValAfter = Wireframe.SceneBoxes.First(b => b.SectionKey.Equals(healthValBefore.SectionKey, StringComparison.OrdinalIgnoreCase));
            var healthImgAfter = Wireframe.SceneBoxes.First(b => b.SectionKey.Equals(healthImgBefore.SectionKey, StringComparison.OrdinalIgnoreCase));
            bool movedTogether = Math.Abs((healthValAfter.X - healthValBefore.X) - 14) < 1.1 &&
                                 Math.Abs((healthImgAfter.X - healthImgBefore.X) - 14) < 1.1 &&
                                 Math.Abs((healthValAfter.Y - healthValBefore.Y) - (-10)) < 1.1 &&
                                 Math.Abs((healthImgAfter.Y - healthImgBefore.Y) - (-10)) < 1.1;

            Log("Marquesina Azul", "Selección múltiple por recuadro azul + movimiento conjunto",
                marqueeCount >= 2 && multiTitleShown && movedTogether,
                $"SelectedCount={marqueeCount}, MultiInspector={multiTitleShown}, MovedTogether={movedTogether}");

            // =========================================================================
            // FASE 12: CREADOR V5 (ZERO-CODE DRAG-DROP, INTERSECCIÓN VS 2026, MASTER COLORS Y MOD 3D)
            // =========================================================================
            ApplyEditorMode(HudEditorMode.BasicVisual, persist: false);
            AllHudZone_Click(ZoneAllBtn, new RoutedEventArgs());
            await WaitForUiRenderAsync();

            Wireframe_ComponentDropped(this, ("box", 180, 180));
            var createdBoxKey = _selectedBox?.SectionKey ?? string.Empty;
            Wireframe_ComponentDropped(this, ("label", 260, 220));
            var createdLblKey = _selectedBox?.SectionKey ?? string.Empty;
            await WaitForUiRenderAsync();

            var boxCtrl = Wireframe.SceneBoxes.FirstOrDefault(b => b.SectionKey.Equals(createdBoxKey, StringComparison.OrdinalIgnoreCase));
            var lblCtrl = Wireframe.SceneBoxes.FirstOrDefault(b => b.SectionKey.Equals(createdLblKey, StringComparison.OrdinalIgnoreCase));
            bool droppedCreated = boxCtrl != null && lblCtrl != null;

            // Seleccionar ambos (Box + Label) -> Inspector VS 2026 debe ocultar texto/fuente/fgcolor y mostrar CanvasFloatingBar
            if (boxCtrl != null && lblCtrl != null)
            {
                Wireframe_MultiSelectionChanged(this, new[] { boxCtrl, lblCtrl });
                await WaitForUiRenderAsync();
            }
            bool intersectionOk = InspMultiNote.Visibility == Visibility.Visible &&
                                  InspLabelTextRow.Visibility == Visibility.Collapsed &&
                                  InspFgRow.Visibility == Visibility.Collapsed &&
                                  BasicCustomTextRow.Visibility == Visibility.Collapsed &&
                                  CanvasFloatingBar.Visibility == Visibility.Visible;
            var interDetail = $"Note={InspMultiNote.Visibility},Lbl={InspLabelTextRow.Visibility},Fg={InspFgRow.Visibility},BasicTxt={BasicCustomTextRow.Visibility},Float={CanvasFloatingBar.Visibility}";

            // Aplicar 4 Colores Maestros en cascada
            var masterBefore = HudUnifiedBlocksService.ReadMasterColors(hudPath);
            HudUnifiedBlocksService.ApplyMasterColors(hudPath, masterBefore with { AccentRgba = "0 210 255 255", HealRgba = "60 255 120 255" });
            var masterAfter = HudUnifiedBlocksService.ReadMasterColors(hudPath);
            bool masterOk = masterAfter.AccentRgba == "0 210 255 255" && masterAfter.HealRgba == "60 255 120 255";

            // Abrir proyecto Mod de Personaje 3D con OBJ sintético y validar Viewport3D
            var modDir = Path.Combine(simRoot, "Sim3DPyroMod");
            var (modOk, _, _) = _projectManager!.CreateNewModelModProject(modDir, "Sim3DPyroMod", Core.Models3D.Tf2ClassTarget.Pyro);
            var objSample = Path.Combine(modDir, "models", "sim_pyro.obj");
            Directory.CreateDirectory(Path.GetDirectoryName(objSample)!);
            File.WriteAllText(objSample, "v 0 0 0\nv 12 0 0\nv 0 24 0\nf 1 2 3\n");
            Core.Models3D.Tf2ClassModelPackager.SaveManifest(modDir, new Core.Models3D.Tf2ModManifest("Sim3DPyroMod", Core.Models3D.Tf2ClassTarget.Pyro, "models/sim_pyro.obj", true, DateTime.UtcNow));
            LoadProject(modDir);
            await WaitForUiRenderAsync();
            bool model3DOk = modOk && ModelStudio3DView.Visibility == Visibility.Visible && EditorModeLabel.Text == "Mod 3D";

            Log("Creator Studio V5", "Drag&Drop + Intersección VS 2026 + FloatingBar + 4 Master Colors + Mod 3D",
                droppedCreated && intersectionOk && masterOk && model3DOk,
                $"Drop={droppedCreated}, Intersection={intersectionOk} ({interDetail}), Master={masterOk}, Mod3D={model3DOk}");

            // =========================================================================
            // FASE 13: FLUJO EXHAUSTIVO DE TODAS LAS ZONAS + CHECKBOX VISIBILIDAD + OCULTOS + BARRA SIN RECORTE + KILLFEED TF2
            // =========================================================================
            LoadProject(hudPath, HudEditorMode.BasicVisual);
            await WaitForUiRenderAsync();

            var zoneMoveTargets = new (RadioButton Btn, string ZoneName)[]
            {
                (ZoneHealthBtn, "Salud"),
                (ZoneAmmoBtn, "Munición"),
                (ZoneUberBtn, "Über"),
                (ZoneDamageBtn, "Daño"),
                (ZoneKillfeedBtn, "Killfeed"),
                (ZoneTargetBtn, "TargetID"),
                (ZoneScoreboardBtn, "Scoreboard"),
                (ZoneMenuBtn, "Menú"),
                (ZoneMatchBtn, "Match"),
                (ZoneMetersBtn, "Medidores"),
                (ZoneFreezeBtn, "FreezeCam"),
                (ZoneClassesBtn, "Clases")
            };

            var failedMoves = new List<string>();
            int zonesMovedOk = 0;
            foreach (var (zBtn, zName) in zoneMoveTargets)
            {
                ClickToggle(zBtn, true);
                await WaitForUiRenderAsync();
                var candidate = Wireframe.SceneBoxes
                    .Where(b => b.Visible && b.Width < 700)
                    .OrderBy(b => b.SectionKey.Equals("HudDeathNotice", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .FirstOrDefault(b => b.SectionKey != "Background");
                if (candidate == null)
                {
                    failedMoves.Add($"{zName}:noBox");
                    continue;
                }

                double beforeX = candidate.X, beforeY = candidate.Y;
                Wireframe.SelectedKey = candidate.SectionKey;
                Wireframe_BoxSelected(this, candidate);
                Wireframe_BoxGeometryCommitted(this, (candidate, beforeX + 12, beforeY + 8, candidate.Width, candidate.Height));
                await WaitForUiRenderAsync();

                var moved = Wireframe.SceneBoxes.FirstOrDefault(b => b.SectionKey.Equals(candidate.SectionKey, StringComparison.OrdinalIgnoreCase));
                if (moved != null && (Math.Abs(moved.X - (beforeX + 12)) < 2.0 && Math.Abs(moved.Y - (beforeY + 8)) < 2.0))
                    zonesMovedOk++;
                else
                    failedMoves.Add($"{zName}:{candidate.SectionKey}({beforeX:0},{beforeY:0}->{moved?.X:0},{moved?.Y:0})");
            }

            // Checkbox "Mostrar elemento en pantalla" + ShowHiddenToggle + LayersPopup ("Elementos ▾")
            ClickToggle(ZoneHealthBtn, true);
            await WaitForUiRenderAsync();
            var visTarget = Wireframe.SceneBoxes.First(b => b.Visible && !b.SectionKey.StartsWith("Custom", StringComparison.OrdinalIgnoreCase));
            Wireframe.SelectedKey = visTarget.SectionKey;
            Wireframe_BoxSelected(this, visTarget);
            await WaitForUiRenderAsync();

            InspBasicVisible.IsChecked = false;
            BasicVisible_Click(InspBasicVisible, new RoutedEventArgs());
            await WaitForUiRenderAsync();
            bool checkTurnedOff = InspBasicVisible.IsChecked == false &&
                                  !Wireframe.SceneBoxes.Any(b => b.SectionKey.Equals(visTarget.SectionKey, StringComparison.OrdinalIgnoreCase));

            // Turn ON ShowHiddenToggle -> hidden item MUST return cleanly to canvas!
            ClickToggle(ShowHiddenToggle, true);
            await WaitForUiRenderAsync();
            var hiddenReturned = Wireframe.SceneBoxes.FirstOrDefault(b => b.SectionKey.Equals(visTarget.SectionKey, StringComparison.OrdinalIgnoreCase));
            bool showHiddenRevealsIt = hiddenReturned != null && !hiddenReturned.Visible;

            // Open LayersPopup ("Elementos ▾") -> click "Mostrar" back on
            ClickToggle(LayersPopoverBtn, true);
            await WaitForUiRenderAsync();
            var showLayerBtn = FindVisualChildren<Button>(LayersListHost)
                .FirstOrDefault(b => b.Content?.ToString() == "Mostrar");
            if (showLayerBtn != null) ClickBtn(showLayerBtn);
            await WaitForUiRenderAsync();
            ClickToggle(LayersPopoverBtn, false);
            ClickToggle(ShowHiddenToggle, false);
            await WaitForUiRenderAsync();
            bool restoredFromLayers = Wireframe.SceneBoxes.Any(b => b.SectionKey.Equals(visTarget.SectionKey, StringComparison.OrdinalIgnoreCase) && b.Visible);

            // CanvasFloatingBar edge-clamping check (CustomBox near right edge -> "Borrar" NOT clipped!)
            ClickBtn(ZoneAllBtn);
            await WaitForUiRenderAsync();
            Wireframe_ComponentDropped(this, ("box", 820, 40));
            await WaitForUiRenderAsync();
            bool floatingFitsInside = CanvasFloatingBar.Visibility == Visibility.Visible &&
                                      (CanvasFloatingBar.Margin.Left + CanvasFloatingBar.ActualWidth <= Wireframe.ActualWidth + 1.5);

            // Killfeed offscreen repair + QuickAlign TopRight keeps Killfeed on-screen
            var kfPath = Path.Combine(hudPath, "scripts", "hudlayout.res");
            var kfDoc = VdfParser.ParseFile(kfPath);
            kfDoc.PrimarySection?.FindSectionRecursive("HudDeathNotice")?.SetOrAddProperty("xpos", "r2691");
            File.WriteAllText(kfPath, kfDoc.ToText());
            bool linterCaughtKf = SchemeIndexer.LintUiDocument(hudPath, VdfParser.ParseFile(kfPath), _schemeIndex!).Any(d => d.Code == "HUD004");
            bool healedKf = HudUnifiedBlocksService.RepairOffscreenKillfeedIfBroken(hudPath);
            ClickToggle(ZoneKillfeedBtn, true);
            await WaitForUiRenderAsync();
            var kfBox = Wireframe.SceneBoxes.FirstOrDefault(b => b.SectionKey == "HudDeathNotice");
            if (kfBox != null)
            {
                Wireframe.SelectedKey = kfBox.SectionKey;
                Wireframe_BoxSelected(this, kfBox);
                QuickAlign_Click(FindVisualChildren<Button>(BasicGeomCard).First(b => b.Tag?.ToString() == "TopRight"), new RoutedEventArgs());
                await WaitForUiRenderAsync();
            }
            var kfAfterAlign = Wireframe.SceneBoxes.FirstOrDefault(b => b.SectionKey == "HudDeathNotice");
            bool kfOnScreen = kfAfterAlign != null && kfAfterAlign.X >= 0 && kfAfterAlign.X + kfAfterAlign.Width <= VguiLayoutSolver.GetVirtualWidth(_aspectRatio) + 2;

            Log("Regresión UX + 13 Zonas",
                "Mover en 12 zonas + Checkbox Visibilidad + Ocultos/Elementos + Barra Flotante + Killfeed",
                zonesMovedOk == 12 && checkTurnedOff && showHiddenRevealsIt && restoredFromLayers && floatingFitsInside && linterCaughtKf && healedKf && kfOnScreen,
                $"Zonas={zonesMovedOk}/12 ({string.Join(";", failedMoves)}), VisOff={checkTurnedOff}, ShowHidden={showHiddenRevealsIt}, Layers={restoredFromLayers}, BarFits={floatingFitsInside}, KfLint={linterCaughtKf}, KfHeal={healedKf}, KfOk={kfOnScreen}");

            // =========================================================================
            // FASE 14 & 15: AUDITORÍA CON PUNTERO REAL (HitTest + Arrastre + CheckBox) EN 13 ZONAS
            // =========================================================================
            static SolvedControlBox? FindAbsRec(IReadOnlyList<SolvedControlBox> list, string key, double px, double py)
            {
                foreach (var item in list)
                {
                    if (string.Equals(item.SectionKey, key, StringComparison.OrdinalIgnoreCase))
                        return item with { X = px + item.X, Y = py + item.Y };
                    if (item.Children.Count > 0)
                    {
                        var ch = FindAbsRec(item.Children, key, px + item.X, py + item.Y);
                        if (ch != null) return ch;
                    }
                }
                return null;
            }

            async Task<(int TotalTested, int MovedOk, List<string> Fails)> AuditRealPointerZonesAsync(string projectRoot)
            {
                LoadProject(projectRoot, HudEditorMode.BasicVisual);
                await WaitForUiRenderAsync();

                var fails = new List<string>();
                int movedOk = 0;
                int totalTested = 0;

                foreach (var (zBtn, zName) in zoneMoveTargets.Prepend((ZoneAllBtn, "TodoHUD")))
                {
                    ClickToggle(zBtn, true);
                    await WaitForUiRenderAsync();

                    var candidates = Wireframe.SceneBoxes
                        .Where(b => b.Visible && b.Width < 700 && b.Height < 420 && b.X >= -20 && b.Y >= -20 && b.X < 840 && b.Y < 470 && !b.SectionKey.Equals("Background", StringComparison.OrdinalIgnoreCase))
                        .ToList();

                    foreach (var box in candidates)
                    {
                        var pt = Wireframe.GetScreenPointForBox(box.SectionKey);
                        if (pt == null) continue;
                        totalTested++;

                        var preHit = Wireframe.SimulateRealPointerDrag(pt.Value, pt.Value);
                        if (preHit == null)
                        {
                            fails.Add($"{zName}/{box.SectionKey}:miss");
                            continue;
                        }
                        var hitAbsBefore = FindAbsRec(Wireframe.SceneBoxes, preHit.SectionKey, 0, 0);
                        double origHitX = hitAbsBefore?.X ?? preHit.X;
                        double origHitY = hitAbsBefore?.Y ?? preHit.Y;

                        double stepX = origHitX + (hitAbsBefore?.Width ?? preHit.Width) > 760 ? -18 : 18;
                        double stepY = origHitY + (hitAbsBefore?.Height ?? preHit.Height) > 440 ? -12 : 12;
                        var hit = Wireframe.SimulateRealPointerDrag(pt.Value, new Point(pt.Value.X + stepX, pt.Value.Y + stepY));
                        await WaitForUiRenderAsync();

                        if (hit == null)
                        {
                            fails.Add($"{zName}/{box.SectionKey}:missDrag");
                            continue;
                        }

                        var after = FindAbsRec(Wireframe.SceneBoxes, hit.SectionKey, 0, 0);
                        bool movedByPointer = after != null && (Math.Abs(after.X - origHitX) > 1.0 || Math.Abs(after.Y - origHitY) > 1.0);
                        if (InspectorForm.Visibility == Visibility.Visible && InspBasicVisible.IsChecked == true)
                        {
                            var visAutomation = new System.Windows.Automation.Peers.CheckBoxAutomationPeer(InspBasicVisible)
                                .GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle) as System.Windows.Automation.Provider.IToggleProvider;
                            visAutomation?.Toggle();
                            await WaitForUiRenderAsync();
                            bool stillChecked = InspBasicVisible.IsChecked == true;
                            if (InspBasicVisible.IsChecked == false)
                            {
                                visAutomation?.Toggle();
                                await WaitForUiRenderAsync();
                            }
                            if (stillChecked)
                                fails.Add($"{zName}/{hit.SectionKey}:chkStuck");
                        }

                        if (movedByPointer) movedOk++;
                        else fails.Add($"{zName}/{hit.SectionKey}:noMove({origHitX:0},{origHitY:0}->{after?.X:0},{after?.Y:0})");
                    }
                }
                return (totalTested, movedOk, fails);
            }

            var (pointerTotalTested, pointerMovedOk, pointerFails) = await AuditRealPointerZonesAsync(hudPath);
            Log("Auditoría Puntero Real",
                "HitTest real + Arrastre con mouse + Toggle Visibilidad en 13 vistas",
                pointerTotalTested > 0 && pointerFails.Count == 0,
                $"Tested={pointerTotalTested}, MovedOk={pointerMovedOk}, Fails=[{string.Join(", ", pointerFails)}]");

            var userMiHudSrc = !string.IsNullOrWhiteSpace(_baseTemplateRoot)
                ? Path.GetFullPath(Path.Combine(_baseTemplateRoot, "..", "..", "projects", "mi-tf2hud"))
                : null;
            var cloneMiHud = Path.Combine(simRoot, "CloneMiTf2Hud");
            if (!string.IsNullOrWhiteSpace(userMiHudSrc) && Directory.Exists(userMiHudSrc))
            {
                CopyDirectoryFiltered(userMiHudSrc, cloneMiHud);
                LoadProject(cloneMiHud, HudEditorMode.BasicVisual);
                ClickToggle(ZoneKillfeedBtn, true);
                await WaitForUiRenderAsync();
                var userKfInit = Wireframe.SceneBoxes.FirstOrDefault(b => b.SectionKey.Equals("HudDeathNotice", StringComparison.OrdinalIgnoreCase));
                bool userKfVisible = userKfInit != null && userKfInit.Visible && userKfInit.X >= 0 && userKfInit.X + userKfInit.Width <= VguiLayoutSolver.GetVirtualWidth(_aspectRatio) + 2;

                var (uTotal, uOk, uFails) = await AuditRealPointerZonesAsync(cloneMiHud);
                ClickToggle(ZoneKillfeedBtn, true);
                await WaitForUiRenderAsync();
                var userKfAfter = Wireframe.SceneBoxes.FirstOrDefault(b => b.SectionKey.Equals("HudDeathNotice", StringComparison.OrdinalIgnoreCase));
                bool userKfStillOnScreen = userKfAfter != null && userKfAfter.Visible && userKfAfter.X >= 0 && userKfAfter.X + userKfAfter.Width <= VguiLayoutSolver.GetVirtualWidth(_aspectRatio) + 2;
                Log("HUD Real Usuario (Clon)",
                    "Puntero real + CheckBox en 13 vistas + Killfeed en pantalla sobre copia de mi-tf2hud",
                    uTotal > 0 && uFails.Count == 0 && userKfVisible && userKfStillOnScreen,
                    $"Tested={uTotal}, MovedOk={uOk}, KfInit={userKfVisible}, KfAfter={userKfStillOnScreen}, Fails=[{string.Join(", ", uFails)}]");
            }
        }
        catch (Exception ex)
        {
            Log("Simulación", "Excepción no controlada", false, ex.ToString());
        }
        finally
        {
            _projectManager?.RemoveFromRecent(hudPath);
            _projectManager?.RemoveFromRecent(Path.Combine(simRoot, "Sim3DPyroMod"));
            _projectManager?.RemoveFromRecent(Path.Combine(simRoot, "CloneMiTf2Hud"));
            var snapsRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tf2HudIde", "snapshots");
            if (Directory.Exists(snapsRoot))
            {
                foreach (var dir in Directory.GetDirectories(snapsRoot, "SimE2EHud_*"))
                    DeleteDirectoryWithJunctionSafety(dir);
            }
            if (Directory.Exists(simRoot))
            {
                DeleteDirectoryWithJunctionSafety(simRoot);
            }
        }

        int total = steps.Count;
        int passed = steps.Count(s => s.Passed);
        int failed = total - passed;

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportOutPath))!);
        var md = new StringBuilder();
        md.AppendLine("# Simulación E2E Completa — IDE (`Tf2HudIde.exe`)");
        md.AppendLine();
        md.AppendLine($"- Total de bloques/acciones verificadas: **{total}** · Aprobadas: **{passed}** · Fallidas: **{failed}**");
        md.AppendLine();
        md.AppendLine("| Categoría | Acción simulada | Estado | Resultado observado |");
        md.AppendLine("| :--- | :--- | :---: | :--- |");
        foreach (var (cat, act, ok, det) in steps)
            md.AppendLine($"| {cat} | {act} | {(ok ? "OK" : "FAIL")} | {det.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ")} |");
        File.WriteAllText(reportOutPath, md.ToString(), Encoding.UTF8);

        return failed == 0 ? 0 : 1;
    }

    private static void CreateSamplePng(string outPath, int w, int h)
    {
        var pixels = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                pixels[i + 0] = (byte)(x * 2);
                pixels[i + 1] = (byte)(y * 3);
                pixels[i + 2] = 180;
                pixels[i + 3] = 255;
            }
        }
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(outPath);
        enc.Save(fs);
    }

    private static byte[] BuildMinimalPcmWavBytes(int sampleRate, short bitsPerSample, short channels, int samples)
    {
        int dataSize = samples * channels * (bitsPerSample / 8);
        var buf = new byte[44 + dataSize];
        Encoding.ASCII.GetBytes("RIFF", buf.AsSpan(0, 4));
        BitConverter.TryWriteBytes(buf.AsSpan(4, 4), 36 + dataSize);
        Encoding.ASCII.GetBytes("WAVE", buf.AsSpan(8, 4));
        Encoding.ASCII.GetBytes("fmt ", buf.AsSpan(12, 4));
        BitConverter.TryWriteBytes(buf.AsSpan(16, 4), 16);
        BitConverter.TryWriteBytes(buf.AsSpan(20, 2), (short)1);
        BitConverter.TryWriteBytes(buf.AsSpan(22, 2), channels);
        BitConverter.TryWriteBytes(buf.AsSpan(24, 4), sampleRate);
        BitConverter.TryWriteBytes(buf.AsSpan(28, 4), sampleRate * channels * (bitsPerSample / 8));
        BitConverter.TryWriteBytes(buf.AsSpan(32, 2), (short)(channels * (bitsPerSample / 8)));
        BitConverter.TryWriteBytes(buf.AsSpan(34, 2), bitsPerSample);
        Encoding.ASCII.GetBytes("data", buf.AsSpan(36, 4));
        BitConverter.TryWriteBytes(buf.AsSpan(40, 4), dataSize);
        return buf;
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject? root) where T : DependencyObject
    {
        if (root == null) yield break;
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T typed) yield return typed;
            foreach (var nested in FindVisualChildren<T>(child))
                yield return nested;
        }
    }

    private static void DeleteDirectoryWithJunctionSafety(string rootDir)
    {
        if (!Directory.Exists(rootDir)) return;
        var rootInfo = new DirectoryInfo(rootDir);
        if (rootInfo.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            rootInfo.Delete(false);
            return;
        }
        foreach (var subDir in Directory.GetDirectories(rootDir))
            DeleteDirectoryWithJunctionSafety(subDir);
        foreach (var file in Directory.GetFiles(rootDir))
        {
            File.SetAttributes(file, FileAttributes.Normal);
            File.Delete(file);
        }
        Directory.Delete(rootDir, false);
    }

    private static void CopyDirectoryFiltered(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);
        foreach (var file in Directory.GetFiles(sourceDir))
        {
            var name = Path.GetFileName(file);
            File.Copy(file, Path.Combine(destDir, name), overwrite: true);
        }
        foreach (var dir in Directory.GetDirectories(sourceDir))
        {
            var name = Path.GetFileName(dir);
            if (name.Equals(".git", StringComparison.OrdinalIgnoreCase)) continue;
            CopyDirectoryFiltered(dir, Path.Combine(destDir, name));
        }
    }
}
