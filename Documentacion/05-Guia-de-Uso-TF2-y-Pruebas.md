# 05 · Guía de Uso con TF2 y Suite de Pruebas

---

## 1. Compilación y Ejecución

Requisitos del sistema: **.NET SDK 11** (`Microsoft.WindowsDesktop.App 11.0.0`). No requiere Node.js ni paquetes externos.

```powershell
# Compilar toda la solución en modo Release
dotnet build "c:\Users\luisi\Downloads\tf2-hud-ide\Tf2HudIde.sln" -c Release

# Ejecutar el Launcher (Hub de proyectos + Wizard + Actualizador GitHub)
c:\Users\luisi\Downloads\tf2-hud-ide\src\Tf2HudIde.Launcher\bin\Release\net11.0-windows\Tf2HudIde.Launcher.exe

# Ejecutar el Editor IDE directamente (vacío o abriendo un proyecto por CLI)
c:\Users\luisi\Downloads\tf2-hud-ide\src\Tf2HudIde.App\bin\Release\net11.0-windows\Tf2HudIde.exe --empty

# Generar automáticamente las capturas de la guía en PNG (RenderTargetBitmap)
c:\Users\luisi\Downloads\tf2-hud-ide\src\Tf2HudIde.App\bin\Release\net11.0-windows\Tf2HudIde.exe --render-guide "c:\Users\luisi\Downloads\tf2-hud-ide\Documentacion\imagenes"
c:\Users\luisi\Downloads\tf2-hud-ide\src\Tf2HudIde.Launcher\bin\Release\net11.0-windows\Tf2HudIde.Launcher.exe --render-guide-hub "c:\Users\luisi\Downloads\tf2-hud-ide\Documentacion\imagenes"
```

Al iniciar por primera vez:
- Si no existe `projects/my-toonhud/`, el IDE copia automáticamente `templates/toonhud-base/` hacia `projects/my-toonhud/` para que puedas editar sin tocar la plantilla base.
- Abre `resource/ui/hudplayerhealth.res` automáticamente como archivo inicial.

---

## 2. Despliegue en `tf/custom` y Hot-Reload en TF2

1. **Configura Steam para TF2:**
   - Steam → Clic derecho en **Team Fortress 2** → **Propiedades** → **Parámetros de lanzamiento**.
   - Añade: `-netconport 2121`
2. **Vincula tu proyecto en `tf/custom`:**
   - En la Activity Bar izquierda, abre **TF2 Deploy** (icono de rayo).
   - Verifica la ruta por defecto: `C:\Program Files (x86)\Steam\steamapps\common\Team Fortress 2\tf\custom`.
   - Elige un nombre (por defecto `toonhud_dev`) y pulsa **Vincular en tf/custom (Junction)**.
3. **Activa el Hot-Reload:**
   - Con TF2 abierto, pulsa **Conectar TF2** en la barra superior.
   - Cada vez que pulses **Guardar + Reload** (`Ctrl+S`) o edites un token rápido, el IDE enviará `hud_reloadscheme` al juego automáticamente (con *debounce* de `150 ms`).

> [!NOTE]
> Si Steam está instalado dentro de `C:\Program Files (x86)\` y Windows bloquea la creación del *Directory Junction* por UAC, ejecuta el IDE como administrador una vez para crear el enlace (o usa una carpeta con permisos de usuario).

---

## 2b. Chat IA Integrado estilo VS Code (BYOK)

El botón **Chat IA** en la barra superior (o el atajo **`Ctrl+Alt+B`**) abre la barra lateral derecha acoplada (Secondary Side Bar):
1. Pulsa el icono de **engranaje** para elegir tu proveedor (**Google Gemini**, **OpenAI / OpenRouter / Groq**, **Anthropic Claude** o **Ollama local**) y pegar tu **API Key personal**.
2. La clave se almacena **cifrada con Windows DPAPI** en `%LOCALAPPDATA%\Tf2HudIde\ai-config.json`, completamente fuera de las carpetas de HUD y de cualquier exportación `.ZIP`.
3. Puedes elegir si las acciones sugeridas por la IA muestran botón de confirmación **`Aplicar cambios al HUD`** o se aplican automáticamente con **`Auto-aplicar`** (siempre reversibles con `Ctrl+Z`).

---

## 3. Suite de Pruebas Automatizadas (`Tf2HudIde.Tests`)

El proyecto `tests/Tf2HudIde.Tests` valida el comportamiento real del motor contra todos los archivos de `templates/toonhud-base/`:

```powershell
dotnet "c:\Users\luisi\Downloads\tf2-hud-ide\tests\Tf2HudIde.Tests\bin\Release\net11.0\Tf2HudIde.Tests.dll"
```

### Suites incluidas (`162 aserciones` en `14` suites)
1. **`VdfRoundTripTests`**: parsea y re-serializa los **312 archivos** (`.res` y `.vdf`) + **37 eventos** de `toonhudanimations.txt`, exigiendo igualdad exacta byte a byte.
2. **`VdfSurgicalEditTests`**: verifica edición en sitio de `Crosshair1.wide` y `G_Slash` preservando comentarios (`// Crosshair1 size`) y condicionales `[$WINDOWS]` / `[!$WINDOWS]`.
3. **`SchemeAndGuideTests`**: valida indexación de `G_*`, fuentes, bordes, `11` archivos `.ttf`, crosshairs y ciclo completo de modificación/diff/restauración contra `templates/toonhud-base/`.
4. **`VguiSolverTests`**: comprueba matemática `480p` (`cs-0.5`, `c-4`, `f0`), herencia `#base` (`huditemeffectmeter_cleaver.res`) y anclaje `pin_to_sibling` (`charinfoloadoutsubpanel.res`).
5. **`ProjectManagerTests`**: valida Start Hub, creación de proyectos con `info.vdf` y persistencia `BasicVisual` / `AdvancedCode`.
6. **`UndoStackTests`**: comprueba pila Undo/Redo por archivo.
7. **`VtfDecoderTests`**: valida decodificación binaria DXT5 `64x64` y `128x128` sobre `.vtf` reales.
8. **`ExporterAndPresetsTests`**: valida exportación `.zip`, diff línea a línea y 3 presets de layout.
9. **`HudGroupingAndCompositeTests`**: valida movimiento en bloque de sombras/fondos, escalado caja+fuente y `SolveCompositeHud` (incluyendo Daño y Killfeed).
10. **`StudioV3AndAiActionsTests`**: valida Paletas 1-clic, Import/Export `.json`, `HudFontService` + `CustomFontFiles`, restauración unitaria (`RestoreSingleControlFromBase`), detección de solapes, almacenamiento seguro BYOK y ejecución CST segura con bloqueo de *path traversal*.
11. **`LauncherAndUpdaterTests`**: valida parsing y serialización de CLI (`EditorLaunchOptions`), parsing de commits/releases de GitHub (`GitHubUpdaterService`), inicialización local de Git (`InitializeLocalGitRepo`) y exclusión mutua / *handoff* entre Launcher e IDE (`SingleAppInstanceGuard`).
12. **`Tf2FidelityAndAssetsTests`**: valida lectura directa de archivos VPK de TF2 (`VpkArchiveReader`), codificador VTF v7.2 + VMT en ida y vuelta (`VtfEncoder` -> `VtfDecoder`), evaluación y guardado de animaciones (`HudAnimationSimulator`), presets de Scoreboard/Menú (`HudZonePresetsService`) y validación/despliegue de `.wav` (`Tf2SoundDeployer`).
13. **`NextLevelRenderingTests`**: valida bordes extendidos de `clientscheme_borders.res` (`LineColorRaw`/`BackgroundType`/`SrcCornerHeight`), extracción de propiedades VGUI (`CExImageButton`, `border_default`, `image_drawcolor`, `defaultFgColor_override`), localización `Tf2LocalizationTokens` (`#GameMenu_*`, `#TF_*`) y extracción/recorte de sprites y atlas killfeed desde `tf2_textures_dir.vpk` / `mod_textures.txt` (`class_scoutred.vtf`, `d_scattergun`).
14. **`CreatorStudioV5Tests`**: valida la plantilla inicial `MinimalClean`, el filtro de bloques unificados (`HudUnifiedBlocksService.FilterUnifiedBasicBlocks`), la cascada de **4 Colores Maestros**, la **Intersección de Propiedades estilo Visual Studio 2026** (`PropertyIntersectionService.Compute`), la inserción de imágenes PNG→VTF (`AddCustomImage`), el lector binario Source (`SourceModelReader` `.mdl`+`.vvd`+`.dx90.vtx`+`.obj`) y el empaquetador `.VPK` de reemplazo de clases (`Tf2ClassModelPackager`).
15. **`WhatIfAdversarialTests`**: valida escenarios límite *"¿Qué pasa si...?"* (CLI malformado, VDF vacío/roto, `#base` circular, VPK/VTF corruptos, WAV `48 kHz`, nombres reservados `CON`/`..`, protección de plantilla base, deploy en modo `--empty`, fallos HTTP 500/`ReleaseZip`, sanitización de inyección VDF desde IA, exclusión de `.git/` al exportar `.zip`, aislamiento limpio de zonas en Modo Básico `FilterForBasicZone` y CRUD seguro de elementos visuales `HudCustomElementsService`).
