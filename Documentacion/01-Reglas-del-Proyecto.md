# 01 · Reglas Obligatorias del Proyecto

Estas reglas rigen cualquier cambio futuro en **TF2 HUD IDE** y están vinculadas a [GEMINI.md](../GEMINI.md) para cumplirse automáticamente en el entorno de desarrollo.

---

## 1. Separación estricta entre el IDE y el HUD base
- El código fuente del IDE vive **exclusivamente** en `tf2-hud-ide/src/` y `tf2-hud-ide/tests/`.
- La carpeta `templates/toonhud-base/` (494 archivos) es la **referencia canónica de solo lectura** usada para la Guía ToonHUD, extracción de tokens y detección de cambios (*diff vs base*). **Nunca** debe modificarse durante la edición normal del usuario ni mezclarse con binarios del IDE.
- Todo proyecto editable se trabaja en `projects/<nombre>/` o en una carpeta externa seleccionada por el usuario, y se enlaza a TF2 mediante *Directory Junction* (`Tf2CustomDeployer`).

## 2. Cero dependencias pesadas (Ultra Ligero)
- La app debe permanecer en **.NET 11 WPF puro (`net11.0-windows`)** sin Electron, Chromium/WebView2 ni paquetes NuGet pesados en `Tf2HudIde.Core` o `Tf2HudIde.Tests`.
- Todo código nuevo en `Tf2HudIde.Core` debe compilar offline con las bibliotecas estándar de .NET 11.

## 3. Preservación Lossless de archivos VDF y Animaciones
- **Prohibido** reescribir `.res` o `.txt` perdiendo comentarios (`//`, `//#`), tabulaciones, comillas, directivas `#base` o condicionales (`[$WIN32]`, `[$WINDOWS]`, `[!$WINDOWS]`, `[$POSIX]`, etc.).
- Toda modificación desde el Inspector, el Wireframe Canvas o el panel de Tokens Rápidos debe hacerse sobre el **CST** (`VdfDocument` / `VdfSectionNode.SetOrAddProperty`) para conservar intactas las líneas y comentarios existentes (como `// Crosshair1 size` o `// Highlight color`).

## 4. UI 100% Vectorizada y Estilo Duolingo
- **Cualquier botón o icono debe ser vectorial** (`StreamGeometry` en `Themes/VectorIcons.xaml` dentro de `<Path Stretch="Uniform" />`). No usar imágenes PNG/JPG/ICO para controles de UI.
- Los botones interactivos deben usar los estilos táctiles 3D (`DuoGreenButton`, `DuoBlueButton`, `DuoPurpleButton`, `DuoSecondaryButton`, `DuoPillToggle`, `DuoActivityRailButton`) definidos en `Themes/DuoControls.xaml`.

## 5. Soporte obligatorio para Tema Claro y Tema Oscuro
- **Prohibido hardcodear colores de fondo o texto** en XAML o C# (salvo blanco `#FFFFFF` sobre acentos sólidos saturados como `DuoGreenBrush` / `DuoBlueBrush`).
- Toda vista o control nuevo debe usar `{DynamicResource ...}` apuntando a los tokens definidos tanto en `ThemeTokens.Light.xaml` como en `ThemeTokens.Dark.xaml`.

## 6. Verificación obligatoria y Documentación viva
- Tras cualquier cambio en `Vdf/`, `Scheme/`, `Layout/` o `Bridge/`, ejecutar la compilación Release y la suite completa `Tf2HudIde.Tests` (confirmando **312/312** archivos en round-trip exacto y **0 fallos**).
- Al agregar nuevos módulos, tokens o estilos, actualizar el archivo correspondiente dentro de `Documentacion/`.
