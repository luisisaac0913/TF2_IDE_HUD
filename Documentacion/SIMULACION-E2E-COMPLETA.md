# Simulación E2E Completa — IDE (`Tf2HudIde.exe`)

- Total de bloques/acciones verificadas: **21** · Aprobadas: **21** · Fallidas: **0**

| Categoría | Acción simulada | Estado | Resultado observado |
| :--- | :--- | :---: | :--- |
| StartHub | StartHub.ShowWizard + ThemeSync | OK | StartHub visible en modo Wizard |
| Proyecto | Crear nuevo HUD desde plantilla + Git local | OK | HUD 'SimE2EHud' creado en 'C:\Users\luisi\AppData\Local\Temp\tf2ide_e2e_b64b4d40\SimE2EHud'.; git=True |
| Proyecto | LoadProject (BasicVisual) | OK | Titulo='Todo el HUD (Vista Completa)', Boxes=27 |
| Proyecto | CloseProjectBtn -> ResetWorkspaceToEmpty -> Reabrir | OK | Reabierto 'SimE2EHud' |
| Modo Básico | VISTA: recorrer 9 píldoras + filtro limpio Killfeed | OK | Salud:34, Munición:1, Über:16, Daño:1, Killfeed:1, TargetID:5, Scoreboard:53, Menú:41, Match HUD:3, Medidores:12, FreezeCam:6, Selección de Clase:34, Todo el HUD:27 |
| Lienzo | Escena ▾ (Estados, RED/BLU, +Mira Centro, Fondos VPK, Listo) | OK | Scene='Escena: Normal · RED · Cuadrícula' |
| Herramientas | Simulador de Animaciones (Ventana Aparte + Guardar) | OK | Ventana abierta, reproducida y guardada en scripts/toonhudanimations.txt |
| Diseño | Subtab Paletas (Esports + JSON Export/Import + Tipografía .ttf) | OK | FontSelected=Gobold |
| Diseño | Subtab Colores (DuoColorPickerControl Hex + Guardar) | OK | BasicColorCards=10, HighlightUpdated=True |
| Diseño | Subtab Zonas (Scoreboard 6v6, Menú Fondo Activo, PNG->VTF+VMT) | OK | MenuVtf=True, IconVtf=True |
| + Agregar & Inspector | CustomBox/Label/Bar + Texto/Alineación/Fuente + Duplicar + Zoom + Drag + Escala + Eliminar + Mira + TVM | OK | CustomBoxMoved=True, LabelEdited=True, Duplicated=True, ZoomReset=True, DeletedBar=True, TVM=True |
| TF2 y Audio | Rutas + Junction tf/custom + Snapshots + Export .VPK + NetCon + Hitsound/Killsound .WAV | OK | Junction=True, Snapshot=True, VPK=True, Hit=WAV listo para TF2 · PCM 16-bit · 44100 Hz · Mono (0.05s) |
| Guías & Chat IA | UserGuides navegación + AiChatPanel + ApplyAiHudActions CST | OK | Tutorial navegado y acciones IA aplicadas al esquema/res |
| Modo Avanzado | Explorer + Timeline + Views/Ratios + Inspector(_override) + CodeEdit/Linter + Undo/Redo + Diff + Esquema + NetCon + Restore | OK | Timeline=True, OverrideFix=True, LinterDirty=True, Diff=True, SchemeHits=744 |
| Empaquetado Final | Tema Claro/Oscuro + Exportar .ZIP + Validación VDF de todo el HUD | OK | ZipEntries=500, ExcludesGit=True, VdfFilesChecked=312, Errors=0 |
| Renderizado 1:1 | Vista Pura + Exportar Captura .PNG 1:1 (Sin marcos del IDE) | OK | PureActive=True, CleanPng=1280x720 |
| Marquesina Azul | Selección múltiple por recuadro azul + movimiento conjunto | OK | SelectedCount=3, MultiInspector=True, MovedTogether=True |
| Creator Studio V5 | Drag&Drop + Intersección VS 2026 + FloatingBar + 4 Master Colors + Mod 3D | OK | Drop=True, Intersection=True (Note=Visible,Lbl=Collapsed,Fg=Collapsed,BasicTxt=Collapsed,Float=Visible), Master=True, Mod3D=True |
| Regresión UX + 13 Zonas | Mover en 12 zonas + Checkbox Visibilidad + Ocultos/Elementos + Barra Flotante + Killfeed | OK | Zonas=12/12 (), VisOff=True, ShowHidden=True, Layers=True, BarFits=True, KfLint=True, KfHeal=True, KfOk=True |
| Auditoría Puntero Real | HitTest real + Arrastre con mouse + Toggle Visibilidad en 13 vistas | OK | Tested=237, MovedOk=237, Fails=[] |
| HUD Real Usuario (Clon) | Puntero real + CheckBox en 13 vistas + Killfeed en pantalla sobre copia de mi-tf2hud | OK | Tested=224, MovedOk=224, KfInit=True, KfAfter=True, Fails=[] |
