# 04 · Variables Importantes y Tokens ToonHUD

Esta referencia documenta tanto las **variables clave del código del IDE** como los **tokens y controles principales del ToonHUD base** (`templates/toonhud-base/`).

---

## 1. Variables de Estado y Configuración del IDE

### En `Tf2HudIde.App.MainWindow` ([MainWindow.xaml.cs](../src/Tf2HudIde.App/MainWindow.xaml.cs))

| Variable | Tipo / Valor por defecto | Función |
| :--- | :--- | :--- |
| `_ideRoot` | `string` (`LocateIdeRoot()`) | Raíz del IDE (`c:\Users\luisi\Downloads\tf2-hud-ide`) detectada buscando `templates/toonhud-base`. |
| `_baseTemplateRoot` | `string` | Ruta canónica de la copia guía ToonHUD (`<_ideRoot>/templates/toonhud-base`). |
| `_activeProjectRoot` | `string` | Carpeta HUD abierta actualmente (por defecto `<_ideRoot>/projects/my-toonhud`). |
| `_aspectRatio` | `double` (`16.0 / 9.0`) | Relación de aspecto del preview (`16:9`, `16:10`, `4:3`, `21:9`). |
| `_minmode` | `bool` (`false`) | Activa la resolución de propiedades `*_minmode` en `VguiLayoutSolver`. |
| `_activeFilePath` | `string?` | Ruta absoluta del archivo `.res` / `.txt` / `.cfg` / `.vdf` en edición. |
| `_activeVdfDoc` | `VdfDocument?` | CST actual del archivo VDF abierto (mantiene comentarios y formato). |
| `_activeAnimDoc` | `HudAnimationsDocument?` | Documento parseado cuando se abre `toonhudanimations.txt`. |
| `_selectedBox` | `SolvedControlBox?` | Control VGUI seleccionado en el `WireframeCanvas` e Inspector. |
| `_schemeIndex` | `SchemeIndex?` | Índice global de `Colors`, `Fonts`, `Borders` y `materials/`. |
| `_guideService` | `HudGuideService?` | Servicio de guía, tokens rápidos y diff/restauración contra base. |
| `_projectManager` | `HudProjectManager?` | Gestor de proyectos recientes y creación de nuevos HUDs (`ide-projects.json`). |
| `_editorMode` | `HudEditorMode` | `BasicVisual` (solo zonas/wireframe/tokens) o `AdvancedCode` (IDE completo). |
| `_rootTreeNode` | `FileTreeNode?` | Raíz del árbol del Explorador; sincronizado al abrir archivos vía `SyncExplorerSelection`. |
| `_undoStack` | `DocumentUndoStack` | Pila de deshacer/rehacer por archivo (`Ctrl+Z` / `Ctrl+Y`). |
| `Wireframe.MockInGame` | `bool` (`false`) | Activa valores simulados (`125`, `4`, `24`, `100%`) con fuentes `.ttf` reales de `resource/fonts/`. |
| `Wireframe.SnapEnabled` | `bool` (`true`) | Activa guías magnéticas al centro, bordes y hermanos al arrastrar en 2D. |
| `_netCon` | `Tf2NetConClient` | Cliente TCP persistente hacia TF2. |

### En `Tf2HudIde.Core`
- `VguiLayoutSolver.VirtualHeight`: `480.0` (altura virtual fija de VGUI2 en TF2).
- `Tf2CustomDeployer.DefaultTf2CustomPath`: `C:\Program Files (x86)\Steam\steamapps\common\Team Fortress 2\tf\custom`.
- `Tf2NetConClient.Host` / `Port`: `"127.0.0.1"` / `2121`.
- `App.IsDarkTheme` ([App.xaml.cs](../src/Tf2HudIde.App/App.xaml.cs)): `true` al iniciar (alternable en caliente a `false` para Tema Claro).

---

## 2. Variables y Tokens del ToonHUD Base (`templates/toonhud-base/`)

### Metadatos y Configuración Base
- **[info.vdf](../templates/toonhud-base/info.vdf)**: define `"toonhud" { "ui_version" "3" }`.
- **[clientscheme.res](../templates/toonhud-base/resource/clientscheme.res)**: importa por `#base`:
  - `clientscheme_colors.res`
  - `clientscheme_borders.res`
  - `clientscheme_fonts.res`
- **[hudanimations_manifest.txt](../templates/toonhud-base/scripts/hudanimations_manifest.txt)**: registra `scripts/hudanimations.txt`, `scripts/toonhudanimations.txt` y `scripts/hudanimations_tf.txt`.
- **Transparencia (`cfg/`)**: `enable_transparency.cfg` y `disable_transparency.cfg`.

### Tokens Semánticos de Color `G_*` (`resource/clientscheme_colors.res`)
Extraídos automáticamente por `HudGuideService.ExtractToonColorTokens`:

| Token | Categoría | Significado en ToonHUD |
| :--- | :--- | :--- |
| `G_Highlight` | Tema y Acentos | Color principal de acento / resaltado (`156 53 51 255` en base) |
| `G_Shadow` / `G_LightShadow` | Tema y Acentos | Sombras de texto y paneles |
| `G_PanelBg` / `G_OpaquePanelBg` | Paneles y Fondos | Fondo translúcido y sólido de paneles |
| `G_TransparentMenuBG` | Paneles y Fondos | Fondo de menú transparente |
| `G_HealthValue` | Salud y Curación | Color normal del número de vida |
| `G_Overheal` | Salud y Curación | Color durante sobrecuración (animado por `HudHealthBonusPulse`) |
| `G_LowHealthValue` | Salud y Curación | Color en vida crítica (animado por `HudHealthDyingPulse`) |
| `G_Heal` | Salud y Curación | Indicador de curación recibida |
| `G_AmmoClipValue` / `G_AmmoReserveValue` | Munición y Clases | Colores de cargador y reserva |
| `G_LowAmmo` | Munición y Clases | Pulso de munición baja (`HudLowAmmoPulse`) |
| `G_MetalValue` / `G_MetalIcon` | Munición y Clases | Metal de Engineer |
| `G_HeadsValue` / `G_HeadsLabel` | Munición y Clases | Contador de cabezas de Demoman |
| `G_KillstreakValue` / `G_KillstreakIcon` | Munición y Clases | Contador de racha |
| `G_StickyColor` / `G_StickyIconColor` | Munición y Clases | Bombas lapa activas |
| `G_CustomTargetID` / `G_HealthBarBg` | Paneles y Fondos | Fondo del TargetID y barra de salud de objetivo |
| `G_CurrencyBad` | MvM | Dinero perdido/rojo en Mann vs Machine |
| `G_Hit` / `G_Warning` | Crosshairs & Hitmarker | Color de hit y alertas |

### Controles Especiales en `hudplayerhealth.res` y `hudlayout.res`
- **`Crosshair1`, `Crosshair2`, `Crosshair3`** (`hudplayerhealth.res`): crosshairs vectoriales/VTF centrados con `xpos "cs-0.5"`, `ypos "cs-0.5"`, `drawcolor "G_Crosshair1Color"`..`3`, `wide`/`tall` (`// Crosshair1 size`) y `Alpha` (`// Crosshair1 opacity`).
- **`Hitmarker`** (`hudplayerhealth.res`): usa `c-4`, `teambg_2` / `teambg_3` y es animado por `event Hitmarker` en `toonhudanimations.txt`.
- **`teamindicator`** (`hudplayerhealth.res`): marcado con `// 1 TI` / `// 2 TI` (`-9999` cuando está oculto).
- **`Transparent`** (`scripts/hudlayout.res`): overlay `TVM` (`visible`/`enabled` `0` o `1`) para viewmodels transparentes.
- **`DamageAccountValue`** (`resource/ui/huddamageaccount.res`): números de daño y curación (`PositiveColor` -> `G_Heal`, `NegativeColor` -> `G_Hit`, fuentes `G_FontDamage` / `G_FontCritDamage`).
- **`HudDeathNotice`** (`scripts/hudlayout.res`): Killfeed en la esquina superior derecha (`MaxDeathNotices`, `LineHeight`, `LineSpacing`, `G_Killfeed_Base`, `G_Killfeed_Local`, `G_KillfeedBlue`, `G_KillfeedRed`).
- **`// Primary font` y `CustomFontFiles`** (`resource/clientscheme_fonts.res`): etiquetas editadas por `HudFontService` para cambiar tipografías `.ttf` globalmente sin romper tamaños ni condicionales `[$WINDOWS]`.
