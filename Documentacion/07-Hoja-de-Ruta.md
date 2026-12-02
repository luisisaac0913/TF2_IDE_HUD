# 07 · Hoja de Ruta (Roadmap v2)

Seguimiento oficial de los hitos de evolución del IDE:

| Hito | Alcance | Estado |
| :--- | :--- | :--- |
| **Hito 0** | Sincronización automática de ramas del `TreeView` (`SyncExplorerSelection`), `TF2_IDE.ico` y actualización de documentación. | Completado |
| **Hito 1** | Historial `Undo/Redo` (`Ctrl+Z` / `Ctrl+Y`) unificado (`DocumentUndoStack`) + `DuoColorPickerControl` (RGBA/Hex + tokens `G_*`). | Completado |
| **Hito 2** | Decodificador binario `.VTF` (`DXT1`/`DXT3`/`DXT5`/`RGBA`) + `CrosshairPickerControl` en Tokens Rápidos y miniaturas en Wireframe. | Completado |
| **Hito 3** | Carga de fuentes `.TTF` reales (`resource/fonts/*.ttf`) + modo `Mock In-Game` en el Wireframe 2D. | Completado |
| **Hito 4** | Guías magnéticas (`Snap`), ajuste fino con teclado (`Flechas` / `Shift+Flechas`) y selector visual `pin_to_sibling`. | Completado |
| **Hito 5** | Comparador Diff lado a lado (`DiffPreviewWindow`), exportador `.ZIP` listo para `tf/custom` (`HudExporter`) y presets de layout 1-clic (`HudLayoutPresets`). | Completado |
| **Hito 6 (Studio v3)** | Simulador de estados (`Normal`, `Vida Crítica`, `Overheal`, `Über 100%`), Paletas 1-clic + Import/Export `.json`, Selector tipográfico `.ttf`, Zonas **Daño** (`huddamageaccount.res`) y **Killfeed** (`HudDeathNotice`), Mira central, Fondo de contraste, Detección de solapes, Restaurar 1 control y **Chat IA BYOK estilo VS Code** (`AiChatControl`). | Completado |
| **Hito 7 (Arquitectura Dual)** | Separación en **2 ejecutables** estilo Visual Studio 2026: **`Tf2HudIde.Launcher.exe`** (Proyectos + Wizard con Git + Actualizador híbrido GitHub `luisisaac0913/TF2_IDE_HUD`) y **`Tf2HudIde.exe`** (Editor directo por CLI con limpieza total `ResetWorkspaceToEmpty`). | Completado |
| **Hito 8 (Fidelidad TF2 + Herramientas Básicas)** | Tipografía `.TTF` real del HUD y del juego (`tf/resource/*.ttf`) con `Dropshadow`/`Outline`/`TextAlignment`, lector local de VPK (`pl_upward` y `cp_badlands` + ruta `tf/` configurable), selector de equipo **`RED` / `BLU`**, reproductor y editor en vivo de `toonhudanimations.txt` (`▶ Simular`), conversor **`PNG/JPG → VTF + VMT`**, presets de **Scoreboard (6v6 / 12v12)** y **Menú Principal**, y gestor/reproductor de **Hitsounds / Killsounds (`.WAV`)** en `TF2 Deploy`. | Completado |
| **Hito 9 (Estudio Visual Intuitivo y Modular)** | Barra de zona con píldora activa dinámica y títulos amigables, filtro limpio de zonas en Modo Básico (`FilterForBasicZone`), eliminación de presets confusos (`ESTILOS`), barra de lienzo compacta en 1 fila (`Escena ▾`, `▶ Simular`, `⚙ Animación ▾`), paneles izquierdos modularizados (**Diseño** `Paletas|Colores|Zonas`, **`+ Agregar`** para cajas/textos/barras/mira/TVM y **TF2 y Audio** `Juego|Sonidos|Rutas`), e Inspector derecho con edición de texto y eliminación de elementos agregados (`MinWidth 260`). | Completado |
