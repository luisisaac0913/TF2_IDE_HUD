# Auditoría Completa del Proyecto — TF2 HUD Studio IDE

**Rama auditada:** `feat/tf2-faithful-render`  
**Solución:** [Tf2HudIde.sln](file:///c:/Users/luisi/Downloads/tf2-hud-ide/Tf2HudIde.sln) (`.NET 11` + `WPF`, cero paquetes externos NuGet)  
**Estado general:** Compilación limpia (`0 Advertencia(s), 0 Errores`), **141/141 aserciones en 13 suites** pasando, renderizado UI verificado (`LAUNCHER_RENDER_EXIT=0`, `APP_RENDER_EXIT=0`).

---

## 1. Arquitectura Actual Verificada

| Proyecto | Responsabilidad | Archivo principal |
| :--- | :--- | :--- |
| **Core** | Parser/CST VDF lossless, Layout 480p, Scheme, Presets, Lector VPK, Decoder/Encoder VTF, Sonidos WAV, Simulador de animaciones, Chat IA BYOK, Updater GitHub, Single-Instance Guard | [Tf2HudIde.Core.csproj](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.Core/Tf2HudIde.Core.csproj) |
| **Launcher** | Hub independiente de proyectos recientes, Wizard de nuevo HUD (+ Git local opcional), Actualizador híbrido GitHub | [LauncherWindow.xaml.cs](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.Launcher/LauncherWindow.xaml.cs) |
| **App (IDE)** | Editor visual (`Modo Básico`) y de código (`Modo Avanzado`), Wireframe 2D fiel a TF2, NetCon, Hitsounds, Chat IA BYOK | [MainWindow.xaml.cs](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.App/MainWindow.xaml.cs) |
| **Tests** | Suite automatizada de regresión, round-trip real sobre 312 archivos de plantilla y pruebas adversarias | [Program.cs](file:///c:/Users/luisi/Downloads/tf2-hud-ide/tests/Tf2HudIde.Tests/Program.cs) |

---

## 2. Errores Detectados y Corregidos Durante las Auditorías

1. **Auto-actualización del Launcher bloqueaba sus propios DLL (`MSB3027`) y consultaba solo `main`** ([GitHubUpdaterService.cs](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.Core/Updates/GitHubUpdaterService.cs), [LauncherWindow.xaml.cs](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.Launcher/LauncherWindow.xaml.cs)):
   - `dotnet build Tf2HudIde.sln` dentro del propio `Tf2HudIde.Launcher.exe` fallaba intentando sobrescribir `Tf2HudIde.Core.dll` bloqueado por el proceso activo.
   - En modo `SourceGitBuild`, ahora compila primero el Editor (`Tf2HudIde.App.csproj`), libera el bloqueo de instancia única y lanza un proceso separado (`ScheduleLauncherRebuildAndRestart`) que espera el cierre del Launcher, compila `Tf2HudIde.Launcher.csproj` y lo reabre actualizado.
   - En modo `ReleaseZip`, los binarios bloqueados se preparan en `%LOCALAPPDATA%\Tf2HudIde\pending-update\` y se reemplazan tras cerrar el proceso.
   - Además, `GetCurrentBranch` detecta dinámicamente la rama activa en `.git` antes de consultar commits o hacer `git pull --ff-only`.
2. **Excepción no capturada en `ApplyUpdateAsync` (`ReleaseZip`) ante red caída o ZIP corrupto** ([GitHubUpdaterService.cs](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.Core/Updates/GitHubUpdaterService.cs)):
   - La descarga y extracción `.zip` tenía `try/finally` sin `catch`, lo que podía cerrar el Launcher dentro de `async void InstallUpdate_Click`. Añadido `catch` con retorno seguro `(false, mensaje)` y soporte para desempacar carpeta raíz única de GitHub Releases.
3. **`TargetID` posicionado en `(0,0)` y con desborde falso de ancho en `Todo el HUD`** ([VguiLayoutSolver.cs](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.Core/Layout/VguiLayoutSolver.cs), [MainWindow.xaml.cs](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.App/MainWindow.xaml.cs)):
   - `SolveCompositeHud` ahora lee la posición y ancho reales de `CMainTargetID` desde `scripts/hudlayout.res` (`ParentOffsetX/Y`), sitúa `TargetID` debajo de la mira y recorta el ancho de vista previa de `TargetNameLabel` (`wide="640"` dinámico en Source) al contenedor `252px`, eliminando las alertas falsas de solape/borde.
4. **Animación `Hitmarker` invisible (`Alpha = 0`) y color equivocado en `Über 100%`** ([WireframeCanvas.cs](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.App/Controls/WireframeCanvas.cs), [HudAnimationSimulator.cs](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.Core/Vdf/HudAnimationSimulator.cs)):
   - `DrawBoxList` descartaba controles con `Alpha == 0` antes de aplicar `_activeAnimFrame.AlphaOverrides`. Corregido para que `Hitmarker` aparezca al simular.
   - Añadido `HudMedicChargedBlink` (`Über 100% (Brillo)`), excluido `G_White` en `IsHighlightKeyframe` para leer/editar `G_Heal`, y corregido el escalado de `Delay` cuando `Duration == 0`.
5. **Seguridad y validación en `AiHudActionExecutor` y `VtfEncoder`** ([AiHudActionExecutor.cs](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.Core/Ai/AiHudActionExecutor.cs), [VtfEncoder.cs](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.Core/Assets/VtfEncoder.cs)):
   - Bloqueado incremento falso de `AppliedCount` cuando `ScaleRatio` es `NaN`/`Infinity`/`<= 0.1` o `DeltaX`/`DeltaY` no son finitos.
   - Sanitizados `\r`, `\n`, `"`, `{` y `}` en `set_control_property` para impedir inyección VDF desde respuestas de IA.
   - Validación estricta de ruta en `VtfEncoder.WriteTextureAndMaterial` impidiendo escape fuera de `materials/`.
6. **Fallo silencioso de `git commit` sin autor global y riesgo de sobrescribir plantilla** ([HudProjectManager.cs](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.Core/Projects/HudProjectManager.cs)):
   - `InitializeLocalGitRepo` verificaba códigos de salida `void`; ahora comprueba `init`, `add` y `commit` con respaldo local `-c user.name=... -c user.email=...` si el equipo no tiene identidad Git global configurada.
   - `SanitizeHudName` bloquea nombres reservados de Windows (`CON`, `NUL`, `PRN`, `AUX`, `COM1..9`, `LPT1..9`, `..`) y `CreateNewHudProject` prohíbe usar una carpeta destino que sobrescriba o contenga `templates/toonhud-base`.
7. **Crash potencial en modo vacío (`--empty`) al inspeccionar/vincular `tf/custom`** ([Tf2CustomDeployer.cs](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.Core/Bridge/Tf2CustomDeployer.cs), [MainWindow.xaml.cs](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.App/MainWindow.xaml.cs)):
   - `Path.GetFullPath("")` podía fallar cuando `_activeProjectRoot` estaba vacío; protegidos `InspectLink`, `CreateJunction`, `ResetWorkspaceToEmpty` y `ApplyPreset_Click` en vista compuesta.
8. **Scoreboard Opacity, limpieza al cerrar y capturas de guías** ([HudZonePresetsService.cs](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.Core/Presets/HudZonePresetsService.cs), [UserGuidesView.xaml.cs](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.App/Controls/UserGuidesView.xaml.cs), [LauncherWindow.xaml](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.Launcher/LauncherWindow.xaml)):
   - Conectada la opacidad real de Scoreboard (`PlayersBg`, `G_BlueScoreBG`, `G_RedScoreBG`) y sincronizados los *sliders* al aplicar presets.
   - Detención limpia de `_animSimTimer`, `_toastTimer`, `_wavPlayer` y `_netCon` en `MainWindow.OnClosed`.
   - Placeholder visible en `RecentFilterBox` y eliminación de captura obsoleta `05`/`06` dentro de `Tf2HudIde.App` para que la guía integrada `08-guias-de-usuario.png` muestre el Launcher actual.

---

## 3. Matriz de Pruebas "¿Qué pasa si...?" (`WhatIfAdversarialTests`)

| Categoría | Escenario "¿Qué pasa si...?" probado | Comportamiento verificado |
| :--- | :--- | :--- |
| **CLI / Instancia única** | Se pasa `--project` sin ruta, `--mode InvalidMode`, `--render-guide` sin ruta, o se intenta abrir un segundo Launcher / IDE al mismo tiempo | Parsing seguro sin excepciones; `SingleAppInstanceGuard` bloquea duplicados, enfoca la ventana activa y permite relevo con `--handoff`. |
| **Parser VDF / `#base`** | Archivo vacío `""`, llaves sin cerrar `"Root" { "Child" {`, o inclusión `#base` circular (`a.res ↔ b.res`) | Emite diagnósticos sin bucle infinito ni `StackOverflowException`. |
| **VGUI Layout Solver** | Expresión no numérica (`wide="not-a-num"`) o coordenadas relativas (`cs-0.5`, `c-126`) | Resuelve dimensiones finitas con respaldo limpio; `TargetNameLabel` queda acotado a `252px`. |
| **VPK / VTF binarios** | Archivo `.vpk` corrupto/truncado, `.vtf` truncado de 3 bytes, formato de píxel desconocido `999`, o `EncodeBgra8888(0, 16)` | `VpkArchiveReader` y `VtfDecoder` devuelven `null` (y rechazan entradas `> 64 MB`); `VtfEncoder` valida dimensiones y *path traversal*. |
| **Audio `.WAV`** | Archivo no-WAV, WAV a `48000 Hz` o `16-bit PCM 44100 Hz` | Rechaza payloads sin RIFF/WAVE, advierte en `48000 Hz` (`!IsTf2Safe`), despliega y elimina `sound/ui/hitsound.wav`. |
| **Proyectos y Git** | Nombre `CON` o `..`, carpeta destino igual a `templates/toonhud-base`, o `git init/commit` sin `user.name` global | Renombra `CON_hud`, rechaza `..` y protege la plantilla base; inicializa `.git` y hace commit inicial en rama `main`. |
| **Updater GitHub** | Error HTTP `500` al buscar updates o fallo de red / ZIP inválido en `ReleaseZip` | Retorna `(false, mensaje)` sin cerrar la aplicación. |
| **Animaciones y Presets** | Evento inexistente a `t=99999`, `HudMedicChargedBlink` (`G_Heal`), `Hitmarker`, o presets en carpeta sin `.res` | Evaluador acotado sin excepciones y retorno `(false, ...)` si faltan archivos. |
| **Chat IA y Export ZIP** | IA envía `ScaleRatio = double.NaN` o `PropertyValue` con `\n"Injected" "1"`, o proyecto con `.git/` se exporta a `.zip` | Omite `NaN`, elimina saltos/comillas/llaves evitando inyección VDF y excluye `.git/` del `.zip` exportado. |

---

## 4. Riesgos Residuales y Alcance Conocido

- **Funciones ligadas a entorno externo:** NetCon requiere que TF2 esté abierto con `-netconport 2121`; las texturas VPK de `pl_upward`/`cp_badlands` requieren una carpeta `tf/` válida (con gradientes de respaldo si no existe); el Chat IA requiere API Key válida del proveedor o Ollama local activo.
- **Expresiones VGUI avanzadas:** `VguiLayoutSolver` soporta coordenadas estándar (`c`, `cs`, `r`, `rs`, `f`, `p`) y offsets de `CMainTargetID`; propiedades dinámicas exclusivas de Source en runtime como `o0.628` (*other-axis aspect lock* en `Background` del menú) usan el tamaño de respaldo en la vista previa 2D.

---

## 5. Resultados de Verificación Final

- **Compilación Release:** `dotnet build Tf2HudIde.sln -c Release --disable-build-servers` → **`0 Advertencia(s), 0 Errores`** ([Tf2HudIde.Launcher.exe](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.Launcher/bin/Release/net11.0-windows/Tf2HudIde.Launcher.exe) y [Tf2HudIde.exe](file:///c:/Users/luisi/Downloads/tf2-hud-ide/src/Tf2HudIde.App/bin/Release/net11.0-windows/Tf2HudIde.exe)).
- **Suite de pruebas (`Tf2HudIde.Tests.dll`):** **`141 passed, 0 failed`** en **13 suites** (`VdfRoundTripTests` 312/312 archivos + 37 eventos, hasta `WhatIfAdversarialTests`).
- **Capturas UI regeneradas:** `LAUNCHER_RENDER_EXIT=0`, `APP_RENDER_EXIT=0`; inspeccionadas [05-start-hub-proyectos.png](file:///c:/Users/luisi/Downloads/tf2-hud-ide/Documentacion/imagenes/05-start-hub-proyectos.png) y [08-guias-de-usuario.png](file:///c:/Users/luisi/Downloads/tf2-hud-ide/Documentacion/imagenes/08-guias-de-usuario.png).
