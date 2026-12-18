# panelkit — unified LCD controller (prototype)

Objective: replace the heavy vendor stacks (Vmax.exe + ID-COOLING SPACE) with one lightweight process that drives both internal USB LCD panels (VMAX TX916 1920×462 + ID-COOLING FX360 LCD 240×240) with a single renderer, one JPEG encode, capped FPS, non-blocking device writes.
Branch: master (no remote; local-only prototype)
Delivery strategy: ask-on-risk
Test runner: dotnet test (xUnit) + manual hardware verification via elevated probes

## Specs

- S1: Single process hosts both panel backends; no vendor GUI/service required to keep either panel alive.
- S2: TX916 backend reuses the proven DLS write path (Vmax.Helper.DLSDevice via reflection): InitializeSerialPort → SaveLogoAsync(JPEG) → SwitchLogoAsync(slot) per frame; panel shows the pushed frame while the process runs.
- S3: FX360 backend speaks the verified HID protocol: 32-byte header `43 52 54 00 00 44 52 41 00 00 LL LL(BE) B1 00×19` + baseline JPEG (4:2:0), sent in 1024-byte chunks prefixed with report id 0x00, paced ~2.5–3 ms; `DIS` at session start; `LIG`+byte for brightness.
- S4: One renderer produces a frame; one JPEG encode; the same bytes are pushed to both backends (FX360 resized to 240×240).
- S5: Capped frame rate (configurable, default 15 fps TX916 / 10 fps FX360) and non-blocking device writes (background send queues; never block the render loop).
- S6: Keep-alive: TX916 re-pushes within 1.5 s (DLS per-frame already satisfies this); FX360 `DIS`/stream loop keeps the last frame.
- S7: Brightness control for both panels (DLS: cmd 0x03 if available; FX360: `LIG`).
- S8: Clean shutdown sends close (TX916: CloseSerialPort; FX360: `DIS`) and restores nothing (panel reverts to vendor animation on its own).
- S9: No contamination of Rea-Projects; all work under `panelkit/`.

## Tasks

- T1 | S1,S9 | inline | DONE — scaffold repo: .gitignore, src/, tools/, dotnet project; commit 5b5036e
- T2 | S2 | inline | DONE — DLS backend wrapper (reflection): open, SaveLogoAsync, SwitchLogoAsync, close
- T3 | S3 | inline | DONE — FX360 HID backend: enumerate VID 0x2000/PID 0x3000, frame builder, chunked send, pacing
- T4 | S4,S5 | inline | DONE — single renderer + JPEG encode + dual push loop with capped FPS (default 2 fps)
- T5 | S7 | inline | DONE — brightness commands for both (DLS no-op, FX360 LIG)
- T6 | S1 | inline | DONE — CLI + config file (panelkit.json) with per-panel mode/image/sensors/slideshow
- T7 | all | inline | DONE — manual hardware verification: both panels show the rendered frame (TX916 + FX360)
- T8 | all | inline | DONE — README.md + protocol notes + personalization docs
- T9 | S4,S7 | inline | DONE — sensor reader (LibreHardwareMonitor) + sensor/combined modes + 180 rotation
- T10 | S4 | inline | DONE — slideshow (imageFolder + slideshowSeconds)
- T11 | S1 | inline | DONE — Windows service mode (--service/--install-service/--uninstall-service) (odd/tasks/panelkit.md)
- T12 | S4 | inline | DONE — vendor-style editor parity: round window, rotate slider, preview fit/zoom/pan, gallery pagination, bar/gauge widgets, weather query, background selector, thumbnail size, animated GIF/video previews. Commits a447754, 2137665, 3e985f5, 4f9a2e7, 6abf766, 33d2a44, 726f5d7, 6940767, 68c02f9
- T13 | S5 | inline | DONE — UX refactor: Sensor and Device merged into one scrollable Pantalla section; live edits push to both panels on the leading edge and the runner enqueues both frames in one burst. Commits 9122439, eaed153
- T14 | S4 | inline | DONE — editor shows real sensor values (latest runner snapshot, 1 Hz) and round-layout elements are draggable: layout-based hit test, drag pins X/Y inside the circle (persisted as "pinned"). Commit 4890af6
- T15 | S1 | inline | DONE — editor window uses ClientSize 1160x760 so the status bar is fully visible. Commit 4262371
- T16 | S4 | inline | DONE — fixed chrome (title text and clock) can be hidden: ShowTitle/ShowClock toggles in the editor, preview and panels honor them, hidden chrome is not draggable. Commit 2106989
- T17 | S8 | inline | DONE — panels follow the Windows display state: black frame + brightness 0 while the monitors are off (idle timeout, sleep, lock), restored on resume. Commit a636497
- T18 | S5 | inline | DONE — app flow: loop auto-starts with the tray app, save adopts the config in place (no Stop/Start blink), Esc/Ctrl+S shortcuts, no modal save confirmation, tray tooltip and menu state. Commit 41af841
- T19 | S3,S4 | inline | DONE — TX render capped to its measured ~3 fps (DLS limit), animated WebP renamed to .gif now plays via SKCodec, unreadable temperatures show -- plus a tray warning when not elevated. Commit bd3b495
- T20 | S7,S8 | inline | DONE — full blanking: on display off TrayApp stops the loop (closing both devices is what turns them fully off, backlight included) and restarts it on resume; FX HID writes are serialized in one worker queue. FPS binding verified not inverted (probe: TX tab 30, FX tab 10; startup log TX @30, FX @10, TX capped by DLS). Commits e4b6335, c70a3b9
- T21 | S2,S3 | inline | DONE — TX916 fast path: DLSDevice.Project(SKBitmap,quality) measured at 16-25 ms vs ~300 ms for SaveLogoAsync; DlsBackend streams through Project with an automatic permanent fallback, and App.config redirects SkiaSharp 3.119 to 4.159 so it accepts our bitmaps. TX now runs at the configured 30 fps. Commit 2760d3a
- T22 | S4,S7 | inline | DONE — multiple image elements (imagePath/w/h) rendered on both panels and editable in the preview: drag to move, corner handle to resize, W/H fields, selection chrome; FX Close sends LIG 0 so the backlight turns off. Commit 5f30585
- T23 | S4 | inline | DONE — the background image itself is movable/resizable: ImageX/Y/W/H (default fills the panel), drag body/handle in the preview, Fondo fields and Ajustar al panel; renderer takes the rect and the runner keys it. Commit 58ad8f3
- T24 | S4 | inline | DONE — the round window outline is resizable: RoundRadius (0 = automatic) in the renderer and the runner key, Aro field in Diseño and a drag on the ring itself in the preview. Commit 9f309c6

## Log

- L1: "Fix PC freezes/USB-port dropouts caused by two internal USB LCD panels (ID-COOLING FX360 LCD + X-Micro Invictus Pro 9 / VMAX), then build a prototype unified custom controller for both — in a separate folder and new repo."
- 2026-12-03: NVIDIA stutter fixed and verified (FrameViewKM disabled, FvKMDSvc removed, NVSPCAPS=0); 0 new kernel events.
- 2026-12-03: Panel identity settled — VMAX TX916 = VID 0x33C3/PID 0xF101, CDC COM8, 1920×462; FX360 = VID 0x2000/PID 0x3000, HID, 240×240.
- 2026-12-03: DLS (Vmax.Helper.DLSDevice) confirmed as the TX916 write path: SaveLogoAsync 42KB JPEG in ~540ms + SwitchLogoAsync(slot) shows the frame. Hongtai 55AA@2Mbaud does NOT respond on this PID (wrong family).
- 2026-12-03: FX360 protocol confirmed via fx_lcd_software (w1n-ror): 32-byte CRT/DRA header + baseline JPEG, 1024-byte chunks, report id 0x00.
- 2026-12-03: Created ODD feature doc + repo skeleton. Stack: C#/.NET 10 (DLS reuse + HidSharp).
- 2026-12-03: DLS buffer dims settled: InitializeBuffers(462, 1920). SwitchLogoAsync(true) displays custom frame. Continuous push caused tearing; fixed with single SwitchLogoAsync + 2 fps default. Both panels verified clean.
- 2026-12-03: FX360 requires 180° rotation. FX360 is live-streamed only (reverts to standby on close/stall); PanelKit must run as daemon to keep content.
- 2026-12-03: Added --image, README.md, protocol notes. Commit 5b5036e + b3e223c.
- 2026-12-03: Extracted Fx360Frame helper; added xUnit tests (14 passing) for FrameRenderer + Fx360Frame. Commit 51ab5b4.
- 2026-12-03: Daemon-style run (--duration 0 until Ctrl+C), --image. Commit d147994.
- 2026-12-03: Attempted DLS wire-protocol capture via ETW (Serial-ClassExtension); no serial I/O events captured for this CDC ACM device. Deferred (needs com0com/hardware tap + user consent). DLS reflection path retained.
- 2026-12-04: Windows service mode added (--service/--install-service/--uninstall-service). Commit 87832a6.
- 2026-12-04: Personalization: config file (panelkit.json), sensor reader (LibreHardwareMonitor), modes (image/sensors/combined/clock), slideshow, 180° rotation. Commits 2c5fb49, 94511c3, 0892876.
- 2026-12-04: DLS capture attempts documented (ETW, USBPcap, PsExec, com0com, ILSpy, REA). Commit b48616a.
- 2026-12-04: Application icon + Desktop shortcut. Commit 2751d40.
- 2026-12-04: Animated GIF support (GifPlayer). Commit 5f1b246.
- 2026-12-04: Video/MP4 support via FFmpeg. Commit dd795da.
- 2026-12-04: WinExe tray app (NotifyIcon) with Start/Stop/Config/Exit. Commits 412250d, bde6a71.
- 2026-12-04: Fixed WinExe build (PlatformTarget x64, removed RuntimeIdentifier). Commit fc33708. Window now shows correctly.
- 2026-12-06: TrayApp now delegates to PanelRunner (its duplicate loop ignored placed elements, widgets, round layout and the FX image). Per-panel fps, 1 Hz sensor polling, weather kept between frames, media decoded once and downscaled, GIF frames cached by index. Sensor fixes: CPU Package/Tctl priority, VRAM MB->GB, iGPU skipped when a dGPU exists, disk via DriveInfo (storage/SMART polling off), network summed in KB/s. Preview: cached background, imageFit (cover/contain/stretch), bicubic display, video first frame, FX mounting rotation removed, thumbnails in file lists, per-element colour and font size.
- 2026-12-06: Editor vendor parity: round window (ID-COOLING), rotate slider 0/90/180/270, preview zoom with Ctrl+wheel, measurement gallery with pagination, progress-bar and circular-gauge widgets, Weather Query, Select Background/Reset. Commits a447754, 2137665, 3e985f5, 4f9a2e7, 6abf766, 33d2a44.
- 2026-12-06: UX refactor: Sensor+Device merged into one scrollable Pantalla section with group headers and deduplicated controls. Commit 9122439.
- 2026-12-06: Preview display control: Ajustar / 1:1 / −/+ / % in the status bar (absolute scale, right-drag pan) and Miniaturas −/+ (32-96 px) that rescales the file list and gallery tiles. Harness fixes found two real bugs: tile labels swallowed clicks, and pagination read ClientSize (scrollbar-dependent). Commits 726f5d7, 6940767.
- 2026-12-06: GIF and video backgrounds animate in the editor preview (GifPlayer kept alive, 80 ms timer repaints only on frame change; video converted in the background). Commit 68c02f9.
- 2026-12-06: Live edits reach both panels together: leading-edge push in the editor and a single enqueue burst in the runner (both backends already transmit on their own worker threads). Commit eaed153.
- 2026-12-11: Editor status bar was clipped: the form used Size 1160x770 (outer) while the absolute layout needs a 1160x760 client area, so the third status line fell outside. ClientSize fixes it; harness LAYOUT TEST added. Commit 4262371.
- 2026-12-11: Preview realism and round dragging: the editor now uses the running loop's latest snapshot (published at 1 Hz with a version counter; sample data only as fallback when stopped), so temperatures are real and bars move. Round layout still spreads elements on the circle but honors pinned X/Y: dragging in the preview pins the element where it is dropped (clamped to the visible circle) and the panel renders it there. Hit testing now uses Measurements.ElementLayout, the same layout the renderer draws (text, bar, gauge; free and round). Harness DRAG and SNAPSHOT tests pass; 42 xUnit tests. Commit 4890af6.
- 2026-12-12: The fixed title/clock chrome is now optional: ShowTitle/ShowClock on PanelSettings, renderer showClock parameter, runner uses both in rendering and in the frame key. Editor gets Mostrar título / Mostrar reloj checkboxes in the text-positions group; the preview passes the same flags and hidden chrome cannot be grabbed. Renderer unit test + harness CHROME TEST. Commit 2106989.
- 2026-12-17: Panels now follow the Windows display state like the monitors. DisplayPower registers GUID_CONSOLE_DISPLAY_STATE (6FE69556-704A-47A0-8F24-C28D936FDA47; data 0=off, 1=on, 2=dimmed) and suspend/resume through WM_POWERBROADCAST on the TrayApp window. While the display is off the runner skips rendering, sets brightness 0 and keeps pushing a black frame at 1 fps (the FX360 reverts to standby on a stalled stream); on resume it restores the configured brightness and forces a redraw. Unit tests cover suspend/resume and the black JPEG. Commit a636497.
- 2026-12-17: App flow smoothed: the panel loop auto-starts when TrayApp opens; the editor's save is adopted by the running loop (PanelRunner.AdoptSaved -> BackendState.Adopt updates Original too) instead of Stop/Start, so no blink and COM8/HID stay open; Esc closes and Ctrl+S saves from anywhere; the save confirmation modal is gone; tray tooltip and Iniciar/Detener items mirror the running state. Auto-start verified on hardware (COM8 free before launch, held after). Commit 41af841.
- 2026-12-17: Panel reality check. (1) TX916 over DLS sustains ~3 fps (bench: 22 frames in 7.5 s; SaveLogoAsync is the bottleneck), so the 30 fps setting was only wasting CPU: DlsBackend times each send, exposes IRateLimited.SustainedFps and the runner caps rendering to it, logging the real rate once. (2) The user's pug-dance.gif is actually an animated WebP (RIFF/WEBP, 62 frames, 112x112) that GDI+ cannot decode and ffmpeg also fails on; GifPlayer now falls back to SkiaSharp SKCodec (sequential frame decode with the source timing) and Media classifies by content magic, not extension. (3) CPU temperatures read 0 because the process was not elevated (LHM needs admin for CPU temps/clocks/fans; GPU temps work via NVAPI): unavailable values now render as -- and the tray warns once. Harness MEDIA TEST PASS with the real file; 47 xUnit tests. Commit bd3b495.
- 2026-12-17: The perceived fps inversion is the media's own speed: the case GIF is 10 fps (24 frames, 2.4 s) and the water WebP ~25 fps (40 ms frames), while the panel fps is only a refresh ceiling (TX 30 configured but DLS-capped to ~3, FX 10). The editor status line now shows the file name plus the media's native fps, and the preview animates WebP (it showed it as a still before). 47 tests.
- 2026-12-17: Blanking corrected: the user observed that Detener turns both panels fully off while a black frame leaves the backlight on. TrayApp now stops the loop on display off and restarts it on resume (a manual stop cancels the auto-restart); the runner's black-frame blanking was removed. Fx360Backend still serializes every HID write (a LIG report could interleave with image chunks). FPS verified not inverted: the editor probe shows the TX tab at 30 and the FX tab at 10, matching the config, and the startup log confirms both panels; the case panel is simply capped by the measured DLS throughput (~3 fps). Commits e4b6335, c70a3b9.
- 2026-12-17: TX916 fast path found: a standalone probe (scratch/dlsprobe, using Vmax's own SkiaSharp) timed DLSDevice.Project(SKBitmap,quality) at 16-25 ms per frame against 303 ms for SaveLogoAsync, so Project is the vendor app's live path. DlsBackend now decodes the frame and calls Project first, falling back permanently to SaveLogoAsync if it ever fails, switches the logo once, and SustainedFps = 1000/measured ms. App.config redirects SkiaSharp 3.119 (Vmax's reference) to the 4.159 the app ships so Project accepts our SKBitmap. The in-app log no longer shows the TX fps cap at 30. Commit 2760d3a.
- 2026-12-17: The background image itself can now be moved and resized (the user clarified their request was about the background, not the new elements): PanelSettings.ImageX/Y/W/H default to -1 (fill the panel), BackgroundRect()/HasCustomBackgroundRect centralize the math, FrameRenderer takes an optional SKRect (the round window still clips it) and the runner includes it in the frame key. The editor draws a dashed outline plus an orange corner handle, drags the body to move and the handle to resize, offers Fondo X/Y/An/Al fields and Ajustar al panel, and materializes the rect on the first drag so it starts from the visible state. Harness BG TEST PASS; 52 xUnit tests. Commit 58ad8f3.
- 2026-12-17: The round window outline (the white ring) is resizable: PanelSettings.RoundRadius (0 = automatic minSide*0.46), passed to the renderer and included in the round frame key. The editor shows an Aro field under Diseno and lets the user grab the ring directly in the preview (an orange handle at 45 degrees marks it); the model and field sync under a guard. Harness RING TEST PASS (auto 110 -> 87); 53 xUnit tests. Commit 9f309c6.
- 2026-12-17: Multiple image elements: PlacedElement gains imagePath/w/h; FrameRenderer takes an image overlay (cover fit); BackendState decodes each file once and the frame key tracks path/position/size; the editor adds Agregar imagen..., Ancho/Alto fields, image hit testing on the drawn rect, drag to move and a bottom-right handle to resize with selection chrome. Also Fx360Backend.Close sends LIG 0 after DIS (the backlight stayed on with DIS alone), and a stale numeric write-back while resizing (it re-applied the old height) was fixed. Harness IMAGE TEST PASS; 50 xUnit tests. Commit 5f30585.
