# ShiniPanDriver

![Logo](docs/logo.png)

Controlador liviano, en un solo proceso, para los dos paneles LCD internos conectados por USB (tira VMAX TX916 del gabinete + LCD ID-COOLING FX360 del water cooler), sin cargar los stacks pesados de los fabricantes (`Vmax.exe`, ID-COOLING SPACE). Un solo renderer, una sola codificación JPEG, FPS acotados y escrituras a dispositivo no bloqueantes.

> Prototipo local. Sin remoto. Verificado en el hardware del autor.

## Paneles

| Panel | VID:PID | Transporte | Resolución | Backend |
|---|---|---|---|---|
| VMAX TX916 (tira del gabinete) | `33C3:F101` | USB CDC ACM, COM8, 9600 baudios | 1920×462 (lógico 462×1920) | DLS (reflexión sobre `Vmax.exe`) |
| ID-COOLING FX360 LCD (water) | `2000:3000` | USB HID | 240×240 | HidSharp 2.6.4 |

Los dos paneles se manejan a la vez desde una misma configuración y editor.

## Arquitectura

- `Backends/IPanelBackend.cs` — interfaz común (`Open`/`PushFrame`/`SetBrightness`/`Close`) más `PreferredJpegQuality` (qué calidad aguanta cada panel).
- `Backends/DlsBackend.cs` — TX916 por reflexión sobre `Vmax.Helper.DLSDevice`; resuelve el puerto COM solo (valor explícito, o el que Windows le asignó al dispositivo `VID_33C3&PID_F101`, con COM8 como último recurso).
- `Backends/Fx360Backend.cs` — FX360 por HidSharp: reports HID de 1024 bytes con report id `0x00`, pausa real de 3 ms entre reports y un solo hilo de escritura.
- `Rendering/FrameRenderer.cs` — render SkiaSharp → JPEG (calidad configurable), fondo/ajuste/rotación, texto y widgets de barra y gauge, ventana circular.
- `Rendering/GifPlayer.cs` — GIF/WebP animados: avanza como máximo un frame por consulta y programa el siguiente según su propio delay (nunca saltea frames).
- `Rendering/Measurements.cs` — catálogo de mediciones con valores normalizados para los widgets.
- `Sensors/SensorReader.cs` — snapshot de LibreHardwareMonitor, leído fuera del loop de render.
- `PanelRunner.cs` + `TrayApp.cs` — app de bandeja y loop de envío doble. Cada backend tiene su hilo de envío con cola "gana el último frame", así el render nunca se bloquea en I/O; los dos paneles se encolan juntos para actualizarse a la vez. `TimerResolution` sube la resolución del timer a 1 ms mientras corre el loop.
- `Config/ConfigForm.cs` — editor visual (Media / SlideShow / Pantalla) con preview en vivo y zoom.

## Compilación

Requiere .NET SDK 10 (apunta a `net48`) y la instalación de Vmax en
`%LOCALAPPDATA%\Vmax\bin\Release` (para la reflexión DLS del TX916).

```sh
cd src/PanelKit
dotnet build
```

## Ejecución

ShiniPanDriver es una **app de bandeja** (sin ventana de consola). Doble clic para abrir; clic derecho en el ícono para Iniciar/Detener/Configuración/Salir.

```sh
# 8 s a 2 fps, ambos paneles (modo CLI)
PanelKit.exe --duration 8 --fps 2

# solo el FX360, con una imagen propia
PanelKit.exe --no-tx --image C:\ruta\a\imagen.png --duration 10

# solo TX916, brillo 60
PanelKit.exe --no-fx --brightness 60 --duration 5

# demonio (corre hasta Ctrl+C)
PanelKit.exe

# instalar como servicio de Windows (admin)
PanelKit.exe --install-service
# desinstalar
PanelKit.exe --uninstall-service
```

> El ejecutable sigue llamándose `PanelKit.exe` (nombre interno del ensamblado); la marca y el repo son ShiniPanDriver.

## Arranque automático

Al iniciar sesión, la tarea programada `PanelKit` (Task Scheduler, nivel más alto = administrador, sin UAC cada vez) abre la app. OpenCode Desktop tiene su propio acceso directo en la carpeta de Inicio.

## Personalización

Editor visual de configuración (bandeja → "Configuración"), cuatro secciones:

- **Media** — lista de archivos con miniaturas, ruta del fondo, ajuste, brillo, FPS, calidad JPEG, rotación (0/90/180/270) y layout.
- **SlideShow** — carpeta + intervalo.
- **Pantalla** — galería de mediciones (paginada) y toggles de texto de sensores a la izquierda; lista de elementos colocados, propiedades por elemento, posiciones del texto clásico, diseño y diagnóstico del dispositivo a la derecha. El panel de ajustes tiene scroll y grupos con encabezados.
- **Presets** — plantillas listas (propias y de los temas legibles de Vmax). Al seleccionar una se previsualiza sin tocar tu configuración; se aplica al panel actual o a ambos con un botón, y "Guardar lo actual como preset" guarda tu setup en `presets.json` para alternar cuando quieras.

El preview central es en vivo e interactivo: arrastrá elementos para moverlos, arrastrá una medición desde la galería para colocarla, clic en una miniatura para agregarla, y Ctrl+rueda (o los controles de la barra de estado) para zoom. GIFs y videos se animan en el preview. Todo cambio se aplica en vivo a los paneles.

La configuración se guarda en `panelkit.json`:

```json
{
  "tx": { "enabled": true, "port": null, "brightness": 80, "fps": 30, "rotation": 0, "mode": "image", "image": "C:\\img.gif", "imageFolder": "C:\\imagenes", "imageFit": "contain", "slideshowSeconds": 10, "layout": "free", "jpegQuality": 80 },
  "fx": { "enabled": true, "brightness": 80, "fps": 30, "rotation": 180, "mode": "image", "layout": "round", "jpegQuality": 45 },
  "duration": 0
}
```

- `port`: `null` = autodetectar (lee del registro el COM del TX916). Un valor explícito manda.
- `jpegQuality`: `0` = automático (lo que el backend declare); un valor explícito manda por pantalla. El FX360 va fluido a 25 fps con ~5 bloques (calidad 45) y se cae con más.
- Modos: `image` (fondo + reloj), `sensors` (temp CPU/GPU, carga, RAM), `combined` (imagen + sensores), `clock` (solo reloj).
- Media soportada: imágenes (PNG/JPG/BMP), GIF animados y video (MP4/AVI/MKV/MOV/WEBM convertido a GIF con FFmpeg).
- Slideshow: `imageFolder` + `slideshowSeconds`.
- Elementos colocados (`elements`): `x`, `y`, `title`, `showTitle`, `widget` (`text`/`bar`/`gauge`), `color` (`#RRGGBB`), `fontSize` (0 = auto).

Los argumentos CLI pisan los valores del archivo. Opciones: `--tx-port`, `--no-tx`, `--no-fx`, `--fps`, `--brightness`, `--duration` (0 = hasta Ctrl+C), `--image`.

## Notas de hardware

### TX916 (DLS)

- El panel **no** es de la familia Hongtai 55AA: `VID 33C3` con `PID F101` no responde al handshake `0x55 0xAA` a 2 Mbaudios.
- El camino de escritura real es `Vmax.Helper.DLSDevice`: `InitializeSerialPort` → `InitializeBuffers(width,height)` → `SaveLogoAsync(JPEG)` (~540 ms) → `SwitchLogoAsync(true)` para mostrar. `Project(bitmap, calidad)` es el camino rápido en vivo (16–25 ms por frame).
- Las dimensiones del buffer deben ser `(462, 1920)` (ancho, alto), no `(1920, 462)`.
- El frame queda guardado en el slot del panel después de cerrar ShiniPanDriver.
- `Vmax.exe` no debe estar corriendo (usa COM8).

### FX360 (HID)

- Protocolo reverseado desde `fx_lcd_software` (w1n-ror): cabecera de 32 bytes `CRT\0\0 DRA\0\0 LL LL(BE) B1 00×19` + JPEG baseline (4:2:0).
- Se envía en trozos de 1024 bytes, cada uno con report id `0x00`, espaciados ~3 ms (pausa real medida; `Thread.Sleep` tiene granularidad de ~15,6 ms y bajaba el panel a ~8 fps).
- `DIS` limpia al iniciar la sesión; `LIG` + byte fija el brillo (0x64 = 100%).
- La imagen se rota 180° para verse derecha.
- **Solo streaming**: el FX360 no guarda imágenes. Al detenerse, el panel vuelve a su standby. Para apagarlo del todo (sin el splash atenuado del firmware) se le manda un frame negro + brillo 0 antes de cerrar la sesión.
- El panel sostiene fluidamente unos 5 bloques por frame a 25 fps; frames más pesados lo hacen bajar de velocidad.

### Keep-alive

- TX916: reenviar cada frame ya cubre la ventana de 1,5 s.
- FX360: el propio loop de streaming es el keep-alive; si se traba, el panel vuelve a standby.

## Limitaciones conocidas

- El DLS backend depende de la instalación de Vmax (ensamblado .NET ofuscado): el protocolo de cable del TX916 no se pudo capturar (ETW no ve I/O de este CDC ACM; USBPcap da acceso denegado incluso elevado; com0com requiere modo test + driver kernel). La reflexión es un helper chico, no el stack completo del fabricante.
- Sin tests automáticos de hardware: los backends necesitan los paneles físicos. Render, configuración, mediciones y widgets están cubiertos por xUnit (`dotnet test`, 56 tests).
- Brillo del TX916: no-op (DLS no expone comando de brillo en la superficie reflejada).

## Referencias de protocolo

- `odd/tasks/panelkit.md` — documento ODD de la feature (specs, tareas, log).
- `fx_lcd_software` (w1n-ror) — referencia del protocolo HID del FX360.
- `serial-lcd-panel-client` (dinoyoshi) / InfoPanel `JL-PROTOCOL.md` — protocolo serial Hongtai (documentado para completitud; no lo usa este PID).

## Licencia

[LICENSE.md](LICENSE.md): uso libre para todos, **sin fines comerciales**. Las obras derivadas mantienen la misma licencia. Para el uso comercial hay que pedir autorización al autor.
