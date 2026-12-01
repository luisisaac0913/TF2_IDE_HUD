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

Pensado para diseñar sin ver código ni botones técnicos:
- Arranca en **Todo el HUD** (Salud, Munición, Über y TargetID juntos) con valores simulados (**Mock**) por defecto.
- Al mover un elemento, **sus sombras y fondos vinculados se mueven en grupo** conservando su desfase, se auto-guardan en disco y aparece el banner verde de confirmación arriba.
- Panel izquierdo simplificado con **1 Mira (`.vtf` + slider)**, **Viewmodels Transparentes** y **6 colores esenciales** con selector visual directo; Inspector derecho con **Posición Rápida** (6 botones) y **Tamaño (Caja + Fuente)**.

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
