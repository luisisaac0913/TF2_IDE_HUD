# Simulación E2E — Launcher (`Tf2HudIde.Launcher.exe`)

- Total: **6** · Aprobadas: **6** · Fallidas: **0**

| Acción | Estado | Detalle |
| :--- | :---: | :--- |
| Launcher: ThemeBtn_Click (Dark/Light) | OK | Theme cycled Dark -> Light -> Dark |
| Launcher: Wizard Navigation + Name Auto-Path + Cancel | OK | WizDestBox=C:\Users\luisi\Downloads\tf2-hud-ide\projects\MiHudPrueba123 |
| Launcher: Create HUD Project + Git Init | OK | HUD 'LauncherSimHUD' creado en 'C:\Users\luisi\AppData\Local\Temp\tf2launcher_sim_0828330b\LauncherSimHUD'.; gitOk=True |
| Launcher: RecentFilterBox + Card Render + RemoveFromRecent | OK | removeButtons=1, removed=True |
| Launcher: CheckUpdates_Click (GitHub API) | OK | Error consultando GitHub (422) en rama feat/menu-vtf-fix-and-studio-v4. |
| Launcher: CLI Handoff Args & EditorExe Resolution | OK | Editor=Tf2HudIde.exe; args=(--empty, --guides) |

---

# Simulación E2E Completa — IDE (`Tf2HudIde.exe`)

- Total de bloques/acciones verificadas: **15** · Aprobadas: **15** · Fallidas: **0**

| Categoría | Acción simulada | Estado | Resultado observado |
| :--- | :--- | :---: | :--- |
| StartHub | StartHub.ShowWizard + ThemeSync | OK | StartHub visible en modo Wizard |
| Proyecto | Crear nuevo HUD desde plantilla + Git local | OK | HUD 'SimE2EHud' creado en 'C:\Users\luisi\AppData\Local\Temp\tf2ide_e2e_0191c8db\SimE2EHud'.; git=True |
| Proyecto | LoadProject (BasicVisual) | OK | Titulo='Todo el HUD (Vista Completa)', Boxes=61 |
| Proyecto | CloseProjectBtn -> ResetWorkspaceToEmpty -> Reabrir | OK | Reabierto 'SimE2EHud' |
| Modo Básico | VISTA: recorrer 9 píldoras + filtro limpio Killfeed | OK | Salud:36, Munición:2, Über:16, Daño:1, Killfeed:1, TargetID:5, Scoreboard:24, Menú:42, Match HUD:5, Medidores:12, FreezeCam:2, Selección de Clase:35, Todo el HUD:61 |
| Lienzo | Escena ▾ (Estados, RED/BLU, +Mira Centro, Fondos VPK, Listo) | OK | Scene='Escena: Normal · RED · Cuadrícula' |
| Lienzo | ▶ Simular + ⚙ Animación ▾ (Evento, Velocidad, Color, Guardar) | OK | Animación reproducida y guardada en scripts/toonhudanimations.txt |
| Diseño | Subtab Paletas (Esports + JSON Export/Import + Tipografía .ttf) | OK | FontSelected=Gobold |
| Diseño | Subtab Colores (DuoColorPickerControl Hex + Guardar) | OK | BasicColorCards=6, HighlightUpdated=True |
| Diseño | Subtab Zonas (Scoreboard 6v6, Menú Fondo Activo, PNG->VTF+VMT) | OK | MenuVtf=True, IconVtf=True |
| + Agregar & Inspector | CustomBox/Label/Bar + Texto/Alineación/Fuente + Duplicar + Zoom + Drag + Escala + Eliminar + Mira + TVM | OK | CustomBoxMoved=True, LabelEdited=True, Duplicated=True, ZoomReset=True, DeletedBar=True, TVM=True |
| TF2 y Audio | Rutas + Junction tf/custom + Snapshots + Export .VPK + NetCon + Hitsound/Killsound .WAV | OK | Junction=True, Snapshot=True, VPK=True, Hit=WAV listo para TF2 · PCM 16-bit · 44100 Hz · Mono (0.05s) |
| Guías & Chat IA | UserGuides navegación + AiChatPanel + ApplyAiHudActions CST | OK | Tutorial navegado y acciones IA aplicadas al esquema/res |
| Modo Avanzado | Explorer + Timeline + Views/Ratios + Inspector(_override) + CodeEdit/Linter + Undo/Redo + Diff + Esquema + NetCon + Restore | OK | Timeline=True, OverrideFix=True, LinterDirty=True, Diff=True, SchemeHits=740 |
| Empaquetado Final | Tema Claro/Oscuro + Exportar .ZIP + Validación VDF de todo el HUD | OK | ZipEntries=500, ExcludesGit=True, VdfFilesChecked=312, Errors=0 |

