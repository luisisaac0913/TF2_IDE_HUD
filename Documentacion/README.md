# Documentación Técnica — TF2 HUD IDE (TF2 HUD Studio)

Documentación modular oficial del proyecto **TF2 HUD IDE**, una aplicación de escritorio nativa en **C# / .NET 11 WPF** inspirada en el flujo de **Visual Studio 2026 / VS Code** y la estética táctil 100% vectorizada de **Duolingo**, construida con una plantilla base de TF2 (`templates/toonhud-base/`).

---

## Índice Modular

| Módulo | Contenido | Archivo |
| :--- | :--- | :--- |
| **01 · Reglas del Proyecto** | Restricciones obligatorias de arquitectura, parsers lossless, vectorización, temas y pruebas. | [01-Reglas-del-Proyecto.md](./01-Reglas-del-Proyecto.md) |
| **02 · Guía de Estilo y Temas** | Sistema visual Duolingo, paleta Claro/Oscuro, controles XAML y catálogo de iconos vectoriales. | [02-Guia-de-Estilo-y-Temas.md](./02-Guia-de-Estilo-y-Temas.md) |
| **03 · Arquitectura Core y Parsers** | Diseño de `Tf2HudIde.Core`: CST VDF lossless, animaciones, indexador `#base`, solver 480p y NetCon. | [03-Arquitectura-Core-y-Parsers.md](./03-Arquitectura-Core-y-Parsers.md) |
| **04 · Variables y Tokens ToonHUD** | Variables críticas del IDE y catálogo de tokens de ToonHUD (`G_*`, Crosshairs, `TVM`, `TI`). | [04-Variables-y-Tokens-ToonHUD.md](./04-Variables-y-Tokens-ToonHUD.md) |
| **05 · Uso en TF2 y Pruebas** | Conexión `-netconport 2121`, Junction en `tf/custom`, compilación y suite automatizada. | [05-Guia-de-Uso-TF2-y-Pruebas.md](./05-Guia-de-Uso-TF2-y-Pruebas.md) |
| **06 · Guía Visual del IDE** | Capturas reales generadas automáticamente (`--render-guide`) explicando cada módulo. | [06-Guia-Visual-del-IDE.md](./06-Guia-Visual-del-IDE.md) |
| **07 · Hoja de Ruta (v2–v3)** | Roadmap por hitos (**Hito 0** a **Hito 6 / Studio v3** y Chat IA estilo VS Code). | [07-Hoja-de-Ruta.md](./07-Hoja-de-Ruta.md) |

---

## Mapa del Repositorio

```text
tf2-hud-ide/
├── GEMINI.md                              # Regla activa de Antigravity para este proyecto
├── Tf2HudIde.sln                          # Solución .NET 11
├── Documentacion/                         # Documentación modular del IDE
├── templates/
│   └── toonhud-base/                      # Copia íntegra de ToonHUD (494 archivos, solo lectura guía)
├── projects/
│   └── my-toonhud/                        # Copia de trabajo editable creada automáticamente
├── src/
│   ├── Tf2HudIde.Core/                    # Motor sin dependencias externas (net11.0)
│   │   ├── Ai/                            # AiConfigStore, AiAssistantService, AiHudActionExecutor
│   │   ├── Presets/                       # HudControlGrouping, HudLayoutPresets, HudThemePresets
│   │   ├── Vdf/                           # VdfCst, VdfParser, HudAnimationsParser
│   │   ├── Scheme/                        # SchemeIndexer, HudGuideService, HudFontService
│   │   ├── Layout/                        # VguiLayoutSolver (480p + pin_to_sibling + minmode + solapes)
│   │   └── Bridge/                        # Tf2NetConClient, Tf2CustomDeployer
│   └── Tf2HudIde.App/                     # Interfaz WPF nativa (net11.0-windows)
│       ├── Themes/                        # Light, Dark, VectorIcons, DuoControls
│       ├── Controls/                      # VdfCodeEditor, WireframeCanvas, AnimTimelineControl, AiChatControl
│       ├── App.xaml(.cs)                  # Cambio dinámico de temas
│       └── MainWindow.xaml(.cs)           # Shell principal estilo VS Code (+ Secondary Side Bar IA)
└── tests/
    └── Tf2HudIde.Tests/                   # Runner sin dependencias (28 aserciones, 312 archivos)
```
