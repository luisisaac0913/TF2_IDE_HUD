# 06 · Guía Visual del IDE (Capturas Generadas)

Esta guía muestra cada pantalla del IDE usando capturas renderizadas directamente desde `Tf2HudIde.exe --render-guide`.

---

## 1. Launcher Independiente, Proyectos y Actualizador GitHub (`Tf2HudIde.Launcher.exe`)

![Launcher estilo VS 2026](imagenes/05-start-hub-proyectos.png)

Ejecutable independiente (`Tf2HudIde.Launcher.exe`) que actúa como **Centro de Proyectos y Actualizador GitHub**: lista tus **Proyectos recientes** (abriendo ventanas dedicadas de `Tf2HudIde.exe --project ...`), permite abrir un **Editor vacío** (`--empty`), lanzar **Guías**, o buscar e instalar actualizaciones desde `luisisaac0913/TF2_IDE_HUD` sin bloquear los archivos del editor.

---

## 2. Asistente para Crear un Nuevo HUD (con Git opcional)

![Wizard de Nuevo HUD](imagenes/06-wizard-nuevo-hud.png)

Permite definir el **Nombre del HUD** (actualizando `info.vdf`), elegir carpeta destino, vincular en `tf/custom`, **inicializar opcionalmente un repositorio Git (`main`)**, y escoger entre **Configuración Básica** o **Configuración Avanzada** antes de abrir directo el Editor.

---

## 3. Modo Visual Básico (Todo el HUD + Nombres Humanos + Sombras Agrupadas)

![Modo Visual Básico](imagenes/07-modo-basico-visual.png)

Pensado para diseñar sin ver código ni ruido técnico:
- Arranca en **Todo el HUD** (Salud, Munición, Über, Daño, Killfeed y TargetID juntos) con valores simulados (**Mock**) por defecto, resaltando siempre la píldora azul en la zona activa (`Todo el HUD`, `Salud`, `Munición`, `Über`, `Daño`, `Killfeed`, `TargetID`, `Scoreboard`, `Menú`). Al cambiar a una zona como `Killfeed`, el motor filtra automáticamente paneles ajenos del motor para mostrar únicamente la zona real editable.
- Al mover un elemento, **sus sombras y fondos vinculados se mueven en grupo** conservando su desfase, se auto-guardan en disco y aparece el banner verde de confirmación arriba.
- **Barra del lienzo compacta (`Escena ▾` + `▶ Simular` + `⚙ Animación ▾`):** un solo renglón limpio con menús desplegables para estado del jugador, equipo (`RED`/`BLU`), fondos reales VPK (`pl_upward`, `cp_badlands`), `+ Mira Centro` y animaciones en vivo.
- **Paneles izquierdos modularizados:**
  - **Diseño y Estilo (`Paletas` | `Colores` | `Zonas`):** paletas 1-clic, importación `.ttf`/`.json`, 6 colores esenciales en Modo Básico, presets de Scoreboard/Menú y conversor `PNG/JPG → VTF`.
  - **`+ Agregar`:** botón dedicado en la Activity Bar para crear cajas decorativas, etiquetas de texto libre y barras de color con 1 clic (editables en texto/color/posición y eliminables desde el Inspector), junto con Mira (`Crosshair`) y Viewmodels Transparentes.
  - **TF2 y Audio (`Juego` | `Sonidos` | `Rutas`):** vincular en `tf/custom`, recargar HUD, gestor de Hitsounds/Killsounds `.WAV` y rutas locales sin ruido técnico en Modo Básico.

---

## 4. Centro de Guías de Usuario (Debajo del icono del rayo)

![Guías de Usuario en el IDE](imagenes/08-guias-de-usuario.png)

Accesible desde el icono de libro en la Activity Bar (justo debajo del rayo **TF2 Deploy**) o desde el Centro de Inicio. Incluye tutoriales paso a paso con capturas reales y botones de acceso directo.

---

## 5. Modo Avanzado (Tema Oscuro · Vista Split)

![TF2 HUD IDE en Tema Oscuro](imagenes/01-ide-tema-oscuro-split.png)

Vista completa con código VDF lossless a la izquierda, Wireframe 2D interactivo al centro, Inspector VGUI a la derecha y Linter/Consola abajo.

---

## 6. Tema Claro y Tokens Rápidos ToonHUD

![TF2 HUD IDE en Tema Claro y Tokens Rápidos](imagenes/02-ide-tema-claro-tokens.png)

Cambio instantáneo a **Tema Claro** manteniendo todos los controles vectoriales y edición directa de `TVM`, `Crosshair1..3` y colores `G_*`.

---

## 7. Guía ToonHUD Base y Timeline de Animaciones

![Guía ToonHUD y Timeline de Animaciones](imagenes/03-ide-guia-toonhud-timeline.png)

Mapa de archivos del HUD base y visualización temporal de `scripts/toonhudanimations.txt`.

---

## 8. Despliegue en `tf/custom` y Consola TF2 NetCon

![Despliegue TF2 y Consola NetCon](imagenes/04-ide-deploy-tf2-netcon.png)

Vinculación directa hacia `C:\Program Files (x86)\Steam\steamapps\common\Team Fortress 2\tf\custom` y consola TCP para `hud_reloadscheme`.

---

## 9. Chat IA Integrado estilo VS Code (`Ctrl+Alt+B`) + Simulador y Mira Central

![Chat IA estilo VS Code](imagenes/09-chat-ia-vscode.png)

Barra lateral derecha acoplada al estilo VS Code (`AiChatControl`) con proveedor **BYOK** multi-modelo (Gemini, OpenAI/OpenRouter, Claude, Ollama local), tarjetas de acciones editables por CST (`Aplicar cambios al HUD` o `Auto-aplicar`), simulador de estados en vivo (`Normal`, `Vida Crítica`, `Overheal`, `Über 100%`), selector de fondo de contraste y vista previa de la **Mira Central**.
