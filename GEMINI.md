# Reglas del Proyecto — TF2 HUD IDE (TF2 HUD Studio)

Estas reglas aplican siempre al trabajar dentro de `tf2-hud-ide/`. La documentación técnica completa reside de forma modular en `Documentacion/README.md`.

## 1. Arquitectura y Alcance
- Mantener la aplicación **ultra ligera en .NET 11 WPF puro (`net11.0-windows`)**, sin Electron, WebView2 ni dependencias externas pesadas en `Tf2HudIde.Core` o `Tf2HudIde.Tests`.
- Mantener la arquitectura dual estilo **Visual Studio 2026**: **`Tf2HudIde.Launcher`** (Launcher, creación/gestión de HUDs recientes y actualizador híbrido desde GitHub `luisisaac0913/TF2_IDE_HUD`) y **`Tf2HudIde.App`** (`Tf2HudIde.exe`, Editor directo con `--project`, `--empty`, `--guides` y registro en `ide-projects.json` fuera de la carpeta del HUD).
- Mantener el acceso a **Guías de Usuario (`UserGuidesView`)** justo debajo del icono del rayo (`NavDeploy`) en la Activity Bar izquierda, con capturas actualizadas en `Documentacion/imagenes/`.
- Mantener la copia guía de ToonHUD intacta en `templates/toonhud-base/` como referencia de solo lectura para `HudGuideService` y restauración de archivos; nunca mezclar archivos del IDE dentro de un paquete HUD de `tf/custom/`.

## 2. Estilo Visual Obligatorio (Duolingo 100% Vectorizado + Claro/Oscuro)
- **Todos los botones e iconos deben ser vectoriales** usando `StreamGeometry` en `src/Tf2HudIde.App/Themes/VectorIcons.xaml` renderizados con `<Path Stretch="Uniform" />`. No introducir iconos raster (PNG/JPG/ICO).
- Usar los estilos táctiles 3D con bordes redondeados y labio inferior definidos en `src/Tf2HudIde.App/Themes/DuoControls.xaml` (`DuoGreenButton`, `DuoBlueButton`, `DuoPurpleButton`, `DuoSecondaryButton`, `DuoPillToggle`, `DuoActivityRailButton`, `DuoCardStyle`).
- **Nunca hardcodear colores de fondo, borde o texto** que rompan el cambio de tema. Todo elemento debe referenciar `{DynamicResource ...}` definido en ambos diccionarios: `Themes/ThemeTokens.Dark.xaml` y `Themes/ThemeTokens.Light.xaml`.

## 3. Reglas de Parsers VDF, Layout y TF2 Bridge
- Cualquier edición programática sobre `.res` o `hudanimations*.txt` debe realizarse mediante el CST lossless (`VdfDocument`, `VdfSectionNode.SetOrAddProperty`) preservando comentarios (`//`, `//#`), directivas `#base`, condicionales (`[$WIN32]`, `[$WINDOWS]`, `[!$POSIX]`) y prefijos de anclaje (`c`, `cs`, `r`, `rs`, `f`, `p`).
- Mantener actualizada la compatibilidad con el panel de **Tokens Rápidos ToonHUD** (`G_*`, `Crosshair1..3`, `Transparent`/`TVM`) y la ruta por defecto de TF2 (`C:\Program Files (x86)\Steam\steamapps\common\Team Fortress 2\tf\custom`) con hot-reload vía `-netconport`.

## 4. Verificación y Documentación Continua
- Después de cualquier cambio en `Tf2HudIde.Core` o `Tf2HudIde.App`, ejecutar:
  - `dotnet build Tf2HudIde.sln -c Release` (0 errores, 0 advertencias)
  - `Tf2HudIde.Tests` (debe pasar 100% del round-trip sobre los 312 archivos `.res`/`.vdf` y animaciones de `templates/toonhud-base/`).
- Si se añaden nuevos módulos, tokens, estilos o iconos, actualizar inmediatamente el archivo correspondiente en `Documentacion/`.
