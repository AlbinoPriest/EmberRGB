# AmbientLite integration — 0.5.0 preview

## Screen-sync warmth (EmberRGB 0.12.1 / AmbientLite 0.4.1)

The ambient page includes a live Warmth slider. Neutral preserves the captured colours; higher values reduce blue and a smaller amount of green before AmbientLite's existing smoothing. Static colours are unaffected. AmbientLite owns and saves this setting. Protocol 1 gains an optional nullable Warmth field: older clients omit it and the engine preserves its current setting; the new UI disables the slider for older engines. No additional screen capture, device writer or service is introduced.

One EmberRGB interface, with independent native lighting engines. The sidebar contains Device lighting, Ambient lighting, Mouse and Preferences. AmbientLite remains a separate repository, standalone app and release; its capture/strip code is not merged into EmberRGB.

## Why this architecture

Both projects use WPF/.NET Framework. A small named-pipe interface lets EmberRGB control AmbientLite's existing worker without duplicating capture, the USB strip writer or settings storage. It adds no browser runtime, service, driver, account, TCP port or analytics. The companion can be hidden without another tray icon, while AmbientLite can still run independently.

The tradeoff is two native processes and two initialized WPF interfaces. This increment does not extract a headless core or promise a memory reduction. A later shared-core extraction could reduce that cost, but would require refactoring the mature capture, shutdown and device-lifecycle code. Combined measurements are recorded separately; unchanged capture code is not proof of identical performance.

## Everyday flow

Open Ambient lighting to read an already running compatible AmbientLite. If it is absent, Connect AmbientLite launches the bundled companion using its saved startup choices. If a running instance has no responding control endpoint, close it from its tray and connect again. Only the instance EmberRGB launched can receive a quit request on app exit. The installed executable is not overwritten.

Screen sync and static colour, colour wheel/palette/hex, brightness, smoothing and refresh rate are controlled here. Controls update automatically using bounded latest-value writes. Start applies a valid draft before starting; Pause retains the current physical colour. Turn off stops and blacks out the strip. Display, top/side LED counts, direction and capture method are tucked into the setup expander and require paused lighting. Startup and off-on-exit choices remain AmbientLite preferences. A dim-blue Test strip and Open standalone window are available there too.

Clean installations start the companion on demand. Users can enable Launch AmbientLite with EmberRGB in the ambient page. Older previews without an explicit-choice marker migrate to automatic connection; a later explicit opt-out remains off through subsequent launches. Existing Windows startup entries are not enabled automatically. For one Windows startup entry, explicitly turn off AmbientLite's Windows startup option and enable EmberRGB's Start with Windows in Preferences. Actual Windows sign-in testing is still pending. Startup connection queues behind in-progress device work rather than silently skipping the request; engine readiness still uses bounded status queries, not continuous polling.

Closing EmberRGB's window keeps the tray and lighting running. Quitting EmberRGB requests a normal exit only for a companion it launched, after checking its process ID. A separately launched AmbientLite is left running. AmbientLite's own off-on-exit choice is respected. A crash/force termination may leave the companion running; a subsequent front end can attach to it. Unresponsive exit is not force-killed.

## Protocol, compatibility and ownership

The canonical MIT-licensed framing/schema is copied from AmbientLite's AmbientControlProtocol.cs. Same-user, local-only named pipe; protected user DACL and network-SID denial; 16 KiB bounded JSON messages; request/reply version 1; asynchronous idle wait and bounded I/O. No arbitrary process/file/HID commands are exposed. A settings fingerprint rejects overwriting a draft when another front end changed the engine settings. Settings mutations are never replayed automatically after a timeout; refresh before repeating them. The idempotent Start command has a separate bounded recovery policy. Incompatible versions fail with an update message. The UI can disconnect while an already dispatched command finishes.

AmbientLite owns the Robobloq strip. EmberRGB/OpenRGB continue excluding it from RGB writes. The existing engine parks capture in static mode and reuses it when screen mode resumes. No second screen capture is introduced. This preview controls the monitor strip; screen-reactive output to the keyboard/RAM/motherboard is not implemented. That later feature should reuse colour output from this worker over a separately versioned frame subscription.

## Packaging and source

The complete ZIP includes AmbientLite/AmbientLite.exe, its README/docs, MIT license and retained SwooshDrop notice. `installed.marker` selects the existing `%LOCALAPPDATA%\AmbientLite\settings.txt`; no settings are imported or rewritten behind the running engine. Keep the extracted companion folder beside EmberRGB.exe. Build-Companion.ps1 fetches and builds pinned AmbientLite commit `34fd8ad27a0b3f971ff2b3321788999ab90edfec` and applies the MIT companion patch in `helpers/AmbientLite-CaptureCalibration.patch`. Fetching is build-time only; the delivered apps work offline. Package.ps1 checks that the client and companion protocol sources match and runs control regression tests. For a local companion checkout, pass `-AmbientLiteDirectory <path>`.

The AmbientLite branch is intentionally separate from its existing main release. Its [local control documentation](https://github.com/AlbinoPriest/ambientlite/blob/feature/local-control/docs/LOCAL-CONTROL.md) describes the API and lifecycle.

## Verification and remaining limits

AmbientLite's framing/bounds/version/disconnected-client checks and its existing shutdown/session/100 capture-mode round-trip tests pass, alongside EmberRGB's SDK/Aura/VIA/mouse tests. The native sidebar and ambient page were visually inspected. Actual-device tests read the original 71-LED layout and running screen mode, applied static Blue hour at 35%, paused/resumed the worker and restored screen mode at 100%, 20 fps, 45% smoothing and the original layout/direction/colour. Initial visual confirmation was inconclusive; the user subsequently confirmed a manual change worked. Software state/readback is distinguished from physical observation.

Full sign-in/sleep/reconnect recovery, long-duration capture stability, cross-DPI/minimum-window coverage and screen-reactive output to additional RGB devices remain future work. No mouse settings or fan/thermal controls changed in this increment.

## Startup and worker recovery (EmberRGB 0.13.3)

Connecting to the pipe is not proof that lighting started. At launch EmberRGB reads the saved Start lighting choice, including when it attaches to an engine left running by an earlier session. A stopped companion is started when that choice is enabled. A missing/late pipe or failed USB/capture start retries after 2, 5, 10, 20, 40 and 60 seconds; repeated failures then stop until Reconnect or a device/resume/display event. No settings writes or capture-backend changes are replayed.

During screen sync, one local status query every 30 seconds detects a worker that has exited. After a confirmed static colour, the health timer parks until a device, resume or display event. A successful Start acknowledgement is checked again before resetting the failure budget. Pause, Turn off, suspend and exit cancel automatic work; a pause through standalone controls is also respected. Automatic recovery does not take over a standalone engine. Connection/start failures and retry outcomes go to the bounded startup log. No extra service or capture pipeline is added.

Validation uses an isolated transport for boot failures, late attachment with startup disabled, repeated worker failures, healthy status-only checks, pause/off during an in-flight request, standalone pause, suspend/resume and quit. The user's intermittent boot failure has not been reproduced in a live reboot; boot acceptance remains to be checked after the staged update is loaded. A running engine whose capture stops producing frames without reporting failure is not automatically restarted, because an idle desktop can legitimately produce no new frames.
## Physical monitor selection (EmberRGB 0.13.4)

The monitor choice is also saved by its Windows monitor device-interface identity in `%LOCALAPPDATA%\EmberRGB\ambient-monitor.json`. Windows display numbers are resolved from that identity at connection/recovery time, rather than treated as permanent identifiers. Existing selections migrate once; only an acknowledged explicit monitor choice replaces the preference. The sidecar is separate from older application settings, so an older running copy cannot accidentally erase it.

A new companion starts paused until the saved monitor is resolved, then honors its saved lighting startup choice. A missing or ambiguous preferred monitor pauses lighting and retains the preference; no fallback is adopted. On a topology change or resume during screen sync, EmberRGB pauses the bundled worker and refreshes its screen list over the same pipe. Static output keeps its colour and holds its saved monitor preference. Switching back to screen sync revalidates the physical monitor before capture starts. It resumes previously active lighting after resolving the saved device-interface path. A paused worker stays paused. A missing monitor exposes a page action to select a replacement. The action saves the replacement only after the companion acknowledges it and Windows still reports the same path. Reconnecting under a new display number then restores the saved monitor. Changing physical ports or reinstalling display drivers can change the Windows device-interface identity and require explicit reselection.

Isolated tests cover swapped display numbers, missing/reconnected monitors, stale worker inventories, explicit reselection, migration, unchanged no-write connections and ambiguous identities. Actual renumbering and cold-boot acceptance remain to be checked without interrupting an active session.

## Candidate checks

The Linux cloud fixture exercised a physical monitor moving between Windows display numbers, a disconnected monitor returning, duplicated identities, a pause/off racing a refresh, and leaving a standalone engine under its owner’s control. The fixture used synthetic inventories and the same restore functions as the UI.

The packaged companion has Windows file version `0.4.1.1` and retains protocol version 1. Existing EmberRGB clients keep their original commands. This host reads status from an older worker and requires its process-identity capability before sending a control command. Close an older running copy and connect the bundled companion to enable controls.

The preview asks the existing capture worker for one thumbnail per request. Closing, minimizing or leaving the page stops the preview timer. The companion can finish the last requested frame. A hidden companion parks its own statistics timer. Static strip output waits for a control change without sampling pixels.

Physical acceptance remains open. With an authorized test rig, record the selected device-interface path, start screen sync, then sleep/resume and reconnect the display with a different Windows display number. Verify that the strip follows the original monitor, missing hardware leaves playback paused, choosing a replacement records its identity, and explicit Pause persists. Also verify static output, preview close/reopen, and the standalone owner's behavior on a display change.
