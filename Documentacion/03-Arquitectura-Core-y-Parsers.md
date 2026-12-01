# 03 · Arquitectura Core, Parsers y Solver VGUI

El núcleo `Tf2HudIde.Core` (`net11.0`) no tiene dependencias externas ni referencias a WPF, permitiendo probar toda la lógica de forma aislada.

---

## 1. Parser VDF/KeyValues Lossless (`Core/Vdf/`)

### `VdfCst.cs` y `VdfParser.cs`
Representa cada archivo `.res` o `.vdf` mediante un **Concrete Syntax Tree (CST)**:
- `VdfDocument`: lista raíz de nodos, `TrailingTrivia`, `HasUtf8Bom` y `Diagnostics`.
- `VdfDirectiveNode`: directivas `#base` o `#include` (preserva espacios y comillas).
- `VdfPropertyNode`: clave, valor, trivia intermedia, `Condition` opcional (`[$WIN32]`, `[$WINDOWS]`, `[!$WINDOWS]`, `[$POSIX]`, `[$X360]`) e `InlineTrivia` (`// comentario`).
- `VdfSectionNode`: bloque `{ ... }` con soporte para claves repetidas y método `SetOrAddProperty(key, value, condition)` para edición quirúrgica sin alterar el resto del archivo.
- `VdfSectionNode.GetValue(key, preferMinmode, activePlatform)`: prioriza `<key>_minmode` cuando `preferMinmode == true` y evalúa condicionales mediante `MatchesCondition`.

### `HudAnimationsParser.cs`
- `ParseManifest(manifestPath)`: lee `scripts/hudanimations_manifest.txt`.
- `ParseFile(path)` / `Parse(text)`: modela `HudAnimationsDocument` -> `HudAnimEvent` (`Name`, `HeaderLine`, `Commands`) -> `HudAnimCommand` (`Animate`, `RunEvent`, `StopEvent`, `Delay`, `Duration`, `Interpolator`, y flag `IsCommentedTemplate` para líneas `//#` de ToonHUD).

---

## 2. Indexador de Esquema y Linter (`Core/Scheme/SchemeIndexer.cs`)

`SchemeIndexer.Build(hudRoot, activePlatform)` recorre recursivamente `#base` desde `resource/clientscheme.res`, `sourcescheme.res` y `chatscheme.res`, construyendo:
- `Colors` (`HudColorDef`), `Fonts` (`HudFontDef`), `Borders` (`HudBorderDef`).
- `CustomFontFiles`: archivos en `resource/fonts/`.
- `MaterialVmtPaths`: rutas relativas de `.vmt` en `materials/`.

### Códigos de Diagnóstico del Linter

| Código | Severidad | Significado |
| :--- | :--- | :--- |
| `VDF001` | Error | Llave de cierre `}` inesperada en la raíz |
| `VDF002` | Error | Falta llave de cierre `}` para un bloque |
| `VDF003` | Error | Se esperaba un valor pero se encontró `{` o `}` |
| `VDF004` | Warning | Cadena con comillas sin cerrar antes de fin de línea |
| `SCH001` | Warning | Archivo `#base` del scheme no encontrado localmente |
| `HUD001` | Info | `#base` apunta a un archivo estándar de TF2 fuera del HUD custom |
| `HUD002` | Warning | Token de color en `fgcolor`/`bgcolor`/`fillcolor`/`drawcolor` no definido |
| `HUD003` | Warning | Fuente en `font`/`textFont` no encontrada en scheme |
| `HUD004` | Warning | `pin_to_sibling` apunta a un `fieldName` inexistente en el panel o su `#base` |

---

## 3. Solver de Layout VGUI 480p (`Core/Layout/VguiLayoutSolver.cs`)

Resuelve el espacio virtual de TF2 (`VirtualHeight = 480.0`, `VirtualWidth = 480.0 * aspectRatio`):

| Expresión | Significado resuelto |
| :--- | :--- |
| `120`, `-10` | Valor numérico literal relativo al padre |
| `c-4`, `c+20` | Relativo al centro del padre: `(parentSize / 2) + offset` |
| `cs-0.5`, `cs-1` | Relativo al centro del padre ajustado por tamaño propio: `(parentSize / 2) + (mult * selfSize)` |
| `r10`, `r-10` | Distancia desde el borde derecho/inferior del padre: `parentSize - offset` |
| `rs1`, `rs0.5` | Borde derecho/inferior menos fracción de tamaño propio: `parentSize - (mult * selfSize)` |
| `f0`, `f10` | Llenado (`fill`) del ancho/alto del padre menos offset: `parentSize - offset` |
| `p0.5` | Porcentaje del tamaño del padre: `parentSize * pct` |
| `*_minmode` | Sobrescribe la propiedad cuando `minmode == true` |

Además:
- Fusiona cadenas `#base` en orden base-primero (`ResolveMergedRoot`) marcando `IsInheritedFromBase` en `SolvedControlBox`.
- Resuelve `pin_to_sibling` con `pin_corner_to_sibling` y `pin_to_sibling_corner` (`0..7` o constantes `PIN_*`) hasta en 4 pasadas encadenadas.
- Al arrastrar un elemento en el canvas, `FormatCoordinatePreservingAnchor` conserva el prefijo original (`c`, `r` o numérico).

---

## 4. Puente TF2, Proyectos, Assets, Presets y Empaquetado (`Core/`)

- **`Tf2NetConClient.cs`**: conexión TCP asíncrona hacia `127.0.0.1:<port>` (defecto `2121`), lectura continua de consola de TF2 y `RequestReloadSchemeDebounced(delayMs = 150)` enviando `hud_reloadscheme`.
- **`Tf2CustomDeployer.cs`**: inspecciona y crea *Directory Junction* (`cmd /c mklink /J`) hacia `C:\Program Files (x86)\Steam\steamapps\common\Team Fortress 2\tf\custom`, y copia plantillas desde `templates/toonhud-base/`.
- **`HudProjectManager.cs` + `EditorLaunchOptions.cs`**: gestiona `ide-projects.json` (sin escribir archivos temporales dentro del HUD), crea proyectos HUD (con inicialización opcional de repo Git local `InitializeLocalGitRepo`), comparte `LocateIdeRoot`/`FindGitExecutable` y parsea argumentos CLI entre `Tf2HudIde.Launcher` y `Tf2HudIde.App` (`--project`, `--mode`, `--empty`, `--guides`).
- **`GitHubUpdaterService.cs` (`Core/Updates/`)**: consulta commits/releases de `luisisaac0913/TF2_IDE_HUD` y aplica actualizaciones en modo híbrido (`git pull --ff-only` + `dotnet build -c Release` en copia de código fuente, o descarga de Release `.zip` en instalación compilada), comprobando que no haya ventanas abiertas de `Tf2HudIde.exe`.
- **`DocumentUndoStack.cs`**: historial por archivo (`Undo`/`Redo` hasta 100 estados) compartido entre editor de código, arrastre en wireframe, inspector y presets.
- **`VtfDecoder.cs`**: decodificador binario puro en C# para texturas `.vtf` (`RGBA8888`, `BGRA8888`, `RGB888`, `BGR888`, `DXT1`, `DXT3` y `DXT5` v7.0–v7.5) usado en `CrosshairPickerControl` y miniaturas del wireframe.
- **`HudExporter.cs` y `HudLayoutPresets.cs`**: exportación `.ZIP` lista para `tf/custom/`, cálculo de diff línea a línea (`ComputeLineDiff`) y 3 presets lossless de layout (`ClassicCorners`, `CompetitiveCentered`, `MinimalCompact`).
- **`HudControlGrouping.cs` + `VguiLayoutSolver.SolveCompositeHud`**: agrupación automática de controles con sus `*Shadow`/`*BG`, nombres amigables, escala conjunta de caja + fuente (`clientscheme_fonts.res`), restauración de un solo control (`RestoreSingleControlFromBase`), escena unificada de Todo el HUD (incluyendo `DamageAccountValue` y `HudDeathNotice`) y detección de solapes/límites (`DetectOverlapsAndOutOfBounds`).
- **`HudThemePresets.cs` + `HudFontService.cs`**: 5 paletas de color 1-clic (`TF2 Clásico`, `Esports Contraste`, `Cyber Neón`, `Oscuro Minimal`, `Pastel Limpio`), exportación/importación de tema ligero `.json`, cambio masivo de `// Primary font` y registro automático de `.ttf` propios en `CustomFontFiles`.
- **Módulo IA BYOK (`Core/Ai/`)**: `AiConfigStore` (configuración fuera del HUD, cifrada con Windows DPAPI vía `DpapiSecretProtector`), `AiAssistantService` (cliente HTTP puro multi-proveedor para Google Gemini, OpenAI/OpenRouter/Groq, Anthropic Claude y Ollama local) y `AiHudActionExecutor` (aplica bloques ```hud-actions``` por CST lossless con bloqueo de *path traversal* y soporte de `Undo`/`Redo`).
