# TF2 HUD IDE — TF2 HUD Studio

Editor nativo de escritorio en **.NET 11 WPF** para crear, personalizar y probar HUDs de **Team Fortress 2** basados en ToonHUD, con arquitectura estilo **Visual Studio / VS Code** y controles 100% vectorizados en tema **Oscuro / Claro**.

![Modo Visual Básico](Documentacion/imagenes/07-modo-basico-visual.png)

## Arquitectura de 2 Programas (estilo Visual Studio 2026)

1. **`Tf2HudIde.Launcher.exe` (`src/Tf2HudIde.Launcher`):** Hub principal para crear HUDs/repositorios Git, abrir proyectos recientes y **buscar/instalar actualizaciones híbridas desde GitHub** (`luisisaac0913/TF2_IDE_HUD`: `git pull` + `dotnet build` o descarga de Release `.zip`).
2. **`Tf2HudIde.exe` (`src/Tf2HudIde.App`):** Editor directo del HUD (`--project "<ruta>" --mode ...`, `--empty` para abrir limpio sin proyecto previo, o `--guides`).

## Características principales

- **Centro de Inicio estilo VS 2026 (`StartHubView`):** gestión de proyectos recientes y asistente para crear nuevos HUDs en modo **Básico (Visual)** o **Avanzado (Código)**.
- **Modo Visual Básico ("Todo el HUD"):** vista combinada de Salud, Munición, Über, Daño, Killfeed y TargetID con valores simulados (**Mock In-Game**), agrupación automática de sombras/fondos (`*Shadow` / `*BG`), botones de posición rápida y escalado conjunto de caja + fuente.
- **Simulador, Paletas y Tipografía:** estados de partida (`Normal`, `Vida Crítica`, `Overheal`, `Über 100%`), 5 paletas 1-clic, importar/exportar temas `.json`, selector e importador de fuentes `.ttf`, vista previa de mira central y detección de solapes/límites.
- **Chat IA integrado estilo VS Code (`Ctrl+Alt+B`):** soporte multi-proveedor **BYOK** (*Bring Your Own Key*: Google Gemini, OpenAI/OpenRouter/Groq, Anthropic Claude y Ollama local) con clave cifrada localmente mediante Windows DPAPI y aplicación quirúrgica reversible con `Ctrl+Z`.
- **Motor VDF Lossless + TF2 NetCon:** parser CST sin pérdida de comentarios, `#base` ni condicionales (`[$WINDOWS]`), decodificador binario `.vtf`, comparador Diff, exportador `.ZIP` y recarga en vivo (`hud_reloadscheme` vía `-netconport 2121`).

![Chat IA integrado estilo VS Code](Documentacion/imagenes/09-chat-ia-vscode.png)

## Compilación y pruebas

```powershell
dotnet build Tf2HudIde.sln -c Release
dotnet tests\Tf2HudIde.Tests\bin\Release\net11.0\Tf2HudIde.Tests.dll
```

Consulta la documentación completa en [Documentacion/README.md](Documentacion/README.md).
