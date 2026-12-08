# panelkit — unified LCD controller (prototype)

A lightweight, single-process controller that drives both internal USB LCD
panels of this machine (VMAX TX916 strip + ID-COOLING FX360 LCD) without the
heavy vendor stacks (Vmax.exe, ID-COOLING SPACE). One renderer, one JPEG
encode, capped FPS, non-blocking device writes.

> Local-only prototype. No remote. Hardware-verified on the author's machine.

## Panels

| Panel | VID:PID | Transport | Resolution | Backend |
|---|---|---|---|---|
| VMAX TX916 (gabinete strip) | `33C3:F101` | USB CDC ACM, COM8, 9600 baud | 1920×462 (logical 462×1920) | DLS (reflection over `Vmax.exe`) |
| ID-COOLING FX360 LCD (water) | `2000:3000` | USB HID | 240×240 | HidSharp 2.6.4 |

## Architecture

- `Backends/IPanelBackend.cs` — common interface (Open/PushFrame/SetBrightness/Close).
- `Backends/DlsBackend.cs` — TX916 via reflection over `Vmax.Helper.DLSDevice`.
- `Backends/Fx360Backend.cs` — FX360 via HidSharp.
- `Rendering/FrameRenderer.cs` — SkiaSharp render → JPEG (quality 80), background/fit/rotation, text plus bar and gauge widgets, round-window layout.
- `Rendering/Measurements.cs` — measurement catalog with normalized values for bar/gauge widgets.
- `Sensors/SensorReader.cs` — LibreHardwareMonitor snapshot (polled once per second).
- `PanelRunner.cs` + `TrayApp.cs` — tray app and the dual push loop. Each backend owns a background send thread with a "latest frame wins" queue, so the render loop never blocks on device I/O; both panels are enqueued in one burst so they update together.
- `Config/ConfigForm.cs` — visual editor (Media / SlideShow / Pantalla) with a live, zoomable preview.

## Build

Requires .NET SDK 10 (targets `net48`) and the Vmax install at
`C:\Users\erosd\AppData\Local\Vmax\bin\Release` (for the DLS reflection).

```sh
cd src/PanelKit
dotnet build
```

## Run

PanelKit is a **tray application** (no console window). Double-click to start; right-click the tray icon for Start/Stop/Config/Exit.

```sh
# run 8 s at 2 fps, both panels (CLI mode)
PanelKit.exe --duration 8 --fps 2

# only the FX360, with a custom image
PanelKit.exe --no-tx --image C:\path\to\image.png --duration 10

# TX916 only, brightness 60
PanelKit.exe --no-fx --brightness 60 --duration 5

# daemon (runs until Ctrl+C)
PanelKit.exe

# install as Windows service (admin)
PanelKit.exe --install-service
# uninstall
PanelKit.exe --uninstall-service
```

## Personalization

PanelKit includes a **visual config editor** (tray → "Configuración"). Three sections:

- **Media** — file list with thumbnails, background path, fit, brightness, FPS, rotation (0/90/180/270) and the window layout.
- **SlideShow** — folder + interval.
- **Pantalla** — measurement gallery (paginated) and sensor text toggles on the left; the placed-element list, per-element properties, legacy text positions, design and device diagnostics on the right. The settings panel scrolls, and groups have headers.

The centre preview is live and interactive: drag elements to move them, drag a measurement from the gallery to place it, click a tile to add it, and Ctrl+wheel (or the status-bar controls) zooms. The status bar offers **Ajustar**, **1:1**, zoom −/+, **Miniaturas** −/+ (32–96 px for the file list and gallery tiles), and shows the current scale. Right-drag pans a zoomed preview. GIFs and videos animate in the preview.

Every edit is applied live to both running panels. Settings are saved to `panelkit.json`:

```json
{
  "tx": { "enabled": true, "port": "COM8", "brightness": 80, "fps": 2, "rotation": 0, "mode": "image", "image": "C:\\img.png", "imageFolder": "C:\\slideshow", "imageFit": "contain", "slideshowSeconds": 10, "layout": "free" },
  "fx": { "enabled": true, "brightness": 80, "fps": 2, "rotation": 180, "mode": "sensors", "layout": "round" },
  "duration": 0
}
```

Modes: `image` (static background + clock), `sensors` (CPU/GPU temp, load, RAM), `combined` (image + sensors overlay), `clock` (clock only).

Supported media: static images (PNG/JPG/BMP), animated GIFs, and video (MP4/AVI/MKV/MOV/WEBM via FFmpeg conversion to GIF).

Slideshow: set `imageFolder` + `slideshowSeconds` to cycle images.

`imageFit`: `cover` (fill and crop), `contain` (letterbox, default) or `stretch`. Media is decoded once and scaled to the panel at load time.

Placed elements (`elements`) are customised one by one: `x`, `y`, `title`, `showTitle`, `widget` (`text`/`bar`/`gauge`), `color` (`#RRGGBB`) and `fontSize` (0 = auto). `layout` selects the absolute layout (`free`) or the ID-COOLING-style circular window (`round`). Weather elements use `weatherCity` / `weatherApiKey` (OpenWeatherMap; without a key a demo value is shown). Each panel renders at its own `fps`; hardware sensors are polled once per second.

CLI args override config file values.

Options: `--tx-port`, `--no-tx`, `--no-fx`, `--fps`, `--brightness`, `--duration` (0 = run until Ctrl+C), `--image`.

## Hardware notes

### TX916 (DLS)

- The panel is **not** the Hongtai 55AA family: `VID 33C3` but `PID F101` does not answer the Hongtai `0x55 0xAA` handshake at 2 Mbaud.
- Real write path is `Vmax.Helper.DLSDevice`: `InitializeSerialPort` → `InitializeBuffers(width,height)` → `SaveLogoAsync(JPEG)` (~540 ms) → `SwitchLogoAsync(true)` to display.
- Buffer dimensions must be `(462, 1920)` (width, height), not `(1920, 462)`.
- `SwitchLogoAsync(true)` shows the custom frame; `false` shows the built-in animation.
- The pushed frame **persists** in the panel's slot after PanelKit exits (the panel keeps showing it).
- TX916 needs `Vmax.exe` stopped (it holds COM8) before PanelKit runs. PanelKit's elevated runner handles this.

### FX360 (HID)

- Protocol reverse-engineered via `fx_lcd_software` (w1n-ror): 32-byte header `CRT\0\0 DRA\0\0 LL LL(BE) B1 00×19` + baseline JPEG (4:2:0).
- Sent in 1024-byte chunks, each prefixed with report id `0x00`, paced ~3 ms.
- `DIS` at session start clears; `LIG` + byte sets brightness (0x64 = 100%).
- The image must be rotated 180° to display upright.
- **Live-streamed only**: the FX360 does not store images. When PanelKit stops (or the stream stalls > ~1.5 s), the panel reverts to its standby animation. To keep your content on screen, keep PanelKit running (it is meant to replace the vendor app as a daemon). `Close()` sends `DIS`, clearing the buffer.

### Keep-alive

- TX916: re-pushing every frame already satisfies the 1.5 s window.
- FX360: the streaming loop itself is the keep-alive; if it stalls, the panel reverts to standby.

## Known limitations

- Default 2 fps: `SaveLogoAsync` takes ~540 ms, so higher FPS just queues/drops frames and loads the CPU.
- DLS backend depends on the Vmax install (obfuscated .NET Framework assembly). Reverse-engineering the DLS wire protocol was attempted via multiple capture methods, all blocked:
  - ETW (Serial-ClassExtension, USBPORT, UCX): no I/O events captured for this CDC ACM device.
  - USBPcap: driver installed and running, but device objects (`\\.\USBPcap1/2`) return access denied even elevated; PsExec as SYSTEM cannot install its service (blocked by Windows security).
  - com0com: requires test mode + kernel driver install (high risk, deferred).
  - Static analysis (ILSpy, REA/Ghidra): managed PE not supported or IL obfuscated (invalid method headers).
  - The prototype keeps the DLS reflection path (a small helper, not the full vendor stack). Removing the dependency is a future milestone requiring a hardware serial tap or a different capture environment.
- No automated hardware tests: the backends need the physical panels. Rendering, configuration, measurements and widget logic are covered by xUnit (37 tests, `dotnet test`).
- Brightness for TX916 is a no-op (DLS exposes no brightness command in the reflected surface).

## Protocol references

- `odd/tasks/panelkit.md` — ODD feature doc (specs, tasks, log).
- InfoPanel `JL-PROTOCOL.md` — Hongtai/Jungle Leopard protocol (not used by this PID, documented for completeness).
- `fx_lcd_software` (w1n-ror) — FX360 HID protocol reference.
- `serial-lcd-panel-client` (dinoyoshi) — Hongtai serial protocol reference.

## License

Prototype, no license yet.