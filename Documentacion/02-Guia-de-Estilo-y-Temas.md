# 02 · Guía de Estilo (Duolingo Vector + VS Code) y Temas

El sistema visual combina la densidad y estructura productiva de **VS Code** (barra de actividad, sidebar, área central dividida, inspector derecho y panel inferior) con el lenguaje táctil, redondeado y de alto contraste de **Duolingo**.

---

## 1. Paleta de Temas (Claro y Oscuro)

Los diccionarios intercambiables viven en:
- [ThemeTokens.Dark.xaml](../src/Tf2HudIde.App/Themes/ThemeTokens.Dark.xaml) (tema inicial por defecto)
- [ThemeTokens.Light.xaml](../src/Tf2HudIde.App/Themes/ThemeTokens.Light.xaml)
- Conmutador en tiempo real: `App.SetTheme(bool dark)` en [App.xaml.cs](../src/Tf2HudIde.App/App.xaml.cs).

### Tokens de Superficie y Texto

| ResourceKey | Tema Claro (`Light`) | Tema Oscuro (`Dark`) | Uso en la UI |
| :--- | :--- | :--- | :--- |
| `BgAppBrush` | `#F7F7F7` | `#131F24` | Fondo general de ventana y timeline |
| `BgSurfaceBrush` | `#FFFFFF` | `#1B2A32` | Top bar, Activity Bar, tarjetas y headers |
| `BgSurfaceAltBrush` | `#F0F2F5` | `#202F36` | Sidebars, inspector, gutter de líneas |
| `BgEditorBrush` | `#FFFFFF` | `#142127` | Fondo de `VdfCodeEditor` y consola inferior |
| `BgCanvasBrush` | `#EEF3F8` | `#0E171B` | Fondo del lienzo `WireframeCanvas` |
| `BgHoverBrush` | `#EBF4FF` | `#263B45` | Estado hover de botones secundarios/rail |
| `BgSelectedBrush` | `#DDF4FF` | `#1A3A4A` | Botón activo en Activity Bar |
| `BorderBrushMain` | `#E5E5E5` | `#37464F` | Divisores, bordes de paneles y tarjetas |
| `BorderBrushStrong` | `#CECECE` | `#4B5E69` | Labio inferior de botones secundarios y marcos |
| `TextPrimaryBrush` | `#3C3C3C` | `#FFFFFF` | Títulos, código, etiquetas principales |
| `TextSecondaryBrush` | `#777777` | `#B0C4CE` | Descripciones, subtítulos, metadatos |
| `TextMutedBrush` | `#AFAFAF` | `#6F8692` | Números de línea, rutas relativas |
| `CanvasGridBrush` | `#D8E2EC` | `#1E3039` | Cuadrícula virtual `24u` del wireframe |

### Tokens de Acento Duolingo (Compartidos en ambos temas)

| ResourceKey | Color Principal | Labio Inferior (`*LipBrush`) | Significado Semántico |
| :--- | :--- | :--- | :--- |
| `DuoGreenBrush` | `#58CC02` | `#46A302` (Light) / `#3F9600` (Dark) | Acción principal (**Guardar + Reload TF2**, `ImagePanel`) |
| `DuoBlueBrush` | `#1CB0F6` | `#1899D6` (Light) / `#1486BD` (Dark) | Selección, Inspector, `Label`, conexión NetCon |
| `DuoYellowBrush` | `#FFC800` | `#E5A900` (Light) / `#C99700` (Dark) | Advertencias Linter, caja seleccionada, Guía ToonHUD |
| `DuoRedBrush` | `#FF4B4B` | `#EA2B2B` (Light) / `#C92424` (Dark) | Errores VDF, botón **Restaurar Base** |
| `DuoPurpleBrush` | `#CE82FF` | `#A568CC` (Light) / `#934FC2` (Dark) | Animaciones, `pin_to_sibling`, herencia `#base` |
| `DuoOrangeBrush` | `#FF9600` | `#CC7800` (Light) / `#BA6D00` (Dark) | Badge *"Sin guardar"* / *"Modificado vs ToonHUD"*, `Button` |

---

## 2. Estilos de Controles Táctiles (`Themes/DuoControls.xaml`)

Todos los controles siguen geometría redondeada con labio inferior 3D:
- **`DuoTactileButtonBase`**: `CornerRadius="12"`, `BorderThickness="0,0,0,4"`, `FontWeight="Bold"`. Al hacer clic (`IsPressed="True"`), el borde inferior pasa a `1px` y `Margin` superior a `3px` simulando pulsación física.
- **Variantes de botón:** `DuoGreenButton`, `DuoBlueButton`, `DuoPurpleButton`, `DuoSecondaryButton`.
- **`DuoPillToggle`**: `CornerRadius="11"` para toggles de barra superior (`16:9`, `4:3`, `Minmode`, `Ver Ocultos`, `Split`/`Código`/`Wireframe`). Al activarse (`IsChecked="True"`) cambia a `DuoBlueBrush`.
- **`DuoActivityRailButton`**: Botones cuadrados `46x46` (`CornerRadius="13"`) para la Activity Bar izquierda.
- **`DuoCardStyle`**: Tarjetas contenedoras con `CornerRadius="14"` y `BorderThickness="1.5,1.5,1.5,3.5"`.
- **`DuoInputBox`**: Inputs redondeados (`CornerRadius="9"`) para propiedades, búsqueda y comandos.

---

## 3. Catálogo de Iconos 100% Vectoriales (`Themes/VectorIcons.xaml`)

Cada icono está definido como `StreamGeometry` en coordenadas `24x24`:

| Key | Uso |
| :--- | :--- |
| `IconFolder` | Activity Bar Explorer / Abrir proyecto |
| `IconGuide` | Activity Bar Guía ToonHUD |
| `IconTokens` | Activity Bar Tokens Rápidos |
| `IconScheme` | Activity Bar Esquema Global (`#base`) |
| `IconDeploy` | Activity Bar TF2 Deploy / Botón NetCon |
| `IconSave` | Botón **Guardar + Reload** |
| `IconReload` | Enviar `hud_reloadscheme` |
| `IconSun` / `IconMoon` | Conmutador Tema Oscuro / Claro |
| `IconCode` / `IconWireframe` / `IconSplit` | Modos de vista del workspace central |
| `IconReset` | **Restaurar Base** / Nueva copia desde ToonHUD |
| `IconCheck` | Aplicar inspector / Vincular en `tf/custom` |
| `IconPlay` | Timeline de animaciones / Enviar comando NetCon |
| `IconSearch` | Barra de búsqueda `Ctrl+F` |
| `IconWarning` | Filas del panel de Problemas (Linter) |
| `IconHome` | Botón **Inicio** (regresar al Centro de Inicio VS 2026) |
| `IconPlus` | Tarjeta **Crear un nuevo HUD** |
| `IconBook` | Activity Bar **Guías de Usuario** (debajo del rayo) |
| `IconSliders` | Toggle **Modo Básico (Visual)** vs **Avanzado** |
| `IconArrowLeft` / `IconChevronRight` / `IconChevronDown` | Navegación en Start Hub, Wizard y árbol de carpetas (`TreeView`) |
| `IconFile` | Archivos en el Explorador jerárquico (`HudTreeViewItemStyle`) |
| `IconUndo` / `IconRedo` | Historial `Ctrl+Z` / `Ctrl+Y` (`DocumentUndoStack`) |
| `IconMagnet` | Toggle de guías magnéticas (**Snap**) en `WireframeCanvas` |
| `IconExport` | Botón exportar paquete `.ZIP` para `tf/custom` |
| `IconDiff` | Comparador visual **Diff** contra plantilla base |

> [!NOTE]
> Tanto los `TreeViewItem` del Explorador como todas las `ScrollBar` de la aplicación están estilizados en `Themes/DuoControls.xaml` con `{DynamicResource ...}` para adaptarse automáticamente a los temas Claro y Oscuro. El ejecutable y la ventana usan [TF2_IDE.ico](../../TF2_IDE.ico) como icono de aplicación (`Assets/TF2_IDE.ico`).

### Regla para agregar nuevos iconos
1. Definir `<StreamGeometry x:Key="IconNombre">...</StreamGeometry>` en `Themes/VectorIcons.xaml` (viewbox `0..24`).
2. Renderizarlo siempre con `<Path Data="{StaticResource IconNombre}" Stretch="Uniform" Fill="{DynamicResource ...}" />`.
