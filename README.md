# EmberRGB

A native Windows home for monitoring, lighting and everyday PC controls, with the charcoal, warm-white and coral visual language of [AmbientLite](https://github.com/AlbinoPriest/ambientlite) and [SwooshDrop](https://github.com/AlbinoPriest/swooshdrop).

EmberRGB exists to bring useful everyday controls together without accounts, telemetry, analytics or a web runtime. Core controls work offline. Home Assistant is an optional connection to your own broker; remote access remains RustDesk's responsibility. It is a separate project and release. The optional AmbientLite integration keeps that app in its own repository while bundling a native companion engine with its MIT notices.

## 0.13 preview

- Monitoring adds actual configured DDR transfer rate, allocated dedicated VRAM, active network link speed and per-volume free space, using the existing sampling pipeline. The test PC reports 6,800 MT/s; the module's advertised rating is not used as the active speed.
- Displays adds monitor-specific Windows-advertised modes, HDR, saved profiles, optional Ctrl+Alt shortcuts and tray profile access. Mode changes require Keep/Revert confirmation and have an independent short-lived rollback guard. The main PG34WCDN was read back at 3440 × 1440 / 360 Hz. Real mode/HDR writes and capture recovery still need user-present acceptance tests. See [Displays](docs/DISPLAYS.md).
- Home Assistant adds optional fixed power/RustDesk actions through a separately installed protected Windows service. Setup requires one Windows elevation and explicit broker configuration. It is not installed or enabled by normal app installation. Existing HASS.Agent/RustDesk services and automations stay unchanged until migration is verified. See [Home Assistant](docs/HOME-ASSISTANT.md).

Use the complete local installer for the first upgrade from 0.12.x: those versions' strict update allowlist does not include the new optional service helper. Subsequent 0.13-compatible packages can use the in-app updater. Updating the desktop app does not silently replace the protected service; a version mismatch asks for helper repair.

The **Ambient lighting → Screen sync → Warmth** slider tunes the monitor strip to your room. Neutral preserves sampled colours; moving right reduces blue for a warmer glow. It updates live, is saved by AmbientLite, and leaves static colours unchanged. Requires the bundled AmbientLite 0.4.1 or newer.

## Monitoring landing page

Monitoring is the default page. Click its metric cards or process rows for details and lightweight history; System specs provides an on-demand Windows hardware inventory. Verified PSU output and coolant readings appear beside the main cards. See [detail views and measurement definitions](docs/MONITORING-DETAILS.md). The overview shows: CPU/GPU load, temperature and clocks, CPU-header RPM, RAM, network totals, storage and sortable top apps/processes. CPU, GPU and RAM cards identify their highest-usage app. Optional app network details identify traffic by process. The integrated header and responsive sidebar let the window shrink to 720 × 480, with scrolling and stacked cards where needed. See [process details and network permission](docs/PROCESS-DETAILS.md). It reuses the HWiNFO shared-memory feed already running for Stream Deck on the test PC. HWiNFO remains a separate dependency for hardware sensors; the non-Pro feed has a 12-hour session limit. There is no cooling control or second sensor service. Monitoring details open inside the same window, with hoverable value/time history. Sampling continues on detail pages and pauses when Monitoring is hidden. Startup can show the dashboard on a remembered display. See [data sources, limits and startup placement](docs/MONITORING.md) and [measured costs](docs/RESOURCES.md).

## Current hardware preview

The current build controls a GMMK Pro ISO through its existing VIA firmware, plus two DDR5 modules and a Z690 Hero through OpenRGB. It includes device and zone selection, a colour wheel, hex entry, curated colours, brightness, named local presets, tray actions and optional start with Windows. This remains an incremental hardware preview, not a complete SignalRGB replacement.

| Device | Observed result on the test PC |
|---|---|
| Two G.Skill F5-6400J3239G16G DIMMs | Both detected after installing PawnIO. OpenRGB reports ENE DRAM at SMBus addresses 0x71 and 0x73, eight LEDs each. Static green visually confirmed. |
| ASUS ROG Maximus Z690 Hero | Polymo responds to hardware Static mode. Connected ARGB lighting responds to a one-shot Direct frame. Both paths tested; the app uses Direct for static motherboard colours. |
| GPU waterblock | Its lighting is wired to a motherboard header and changes through that controller. Exact header-to-physical-device mapping remains to be named. |
| ASUS ROG Strix RTX 4080 onboard controller | Detected, but its LEDs are disconnected because a waterblock is fitted. Excluded from writes in this preview. |
| GMMK Pro ISO, 320F:5044 | Existing VIA protocol 11 RGB Matrix interface verified. Static colour, brightness and Off work; keys/side lighting and normal typing were physically confirmed. One combined lighting zone. Exact PCB revision and firmware build remain unverified; runtime-only VIA control was explicitly approved on that basis. No firmware, keymap, Save or EEPROM commands. |
| ASUS PG34WCDN Aura, 0B05:1D38 | Separate direct-HID prototype reads three LEDs and delivers colour commands. Visual verification incomplete; not exposed in the SDK build. |
| Robobloq monitor strip | Detected by OpenRGB. Excluded from EmberRGB writes because AmbientLite owns this lighting use case. |
| Stream Deck MK.2 | Detected by OpenRGB and excluded from EmberRGB writes. |

The first Phase 2 increment adds a separate Mouse page for the wireless Razer Viper V3 Pro (1532:00C1): battery/charging status, current X/Y DPI, polling rate and sleep timer. It reads the onboard DPI stages and low-battery threshold; those two settings are read-only for now. See [mouse support and verification](docs/MOUSE.md).

## Run

For a stable per-user installation and Windows Search entry, extract the complete ZIP and run `Install.ps1`, or run it from the source checkout after packaging. It copies EmberRGB and its companion/notices to `%LOCALAPPDATA%\Programs\EmberRGB` and adds **EmberRGB** to the current user's Start menu. It needs no administrator access, does not launch/stop running apps, and preserves preferences in their existing AppData locations. If EmberRGB's Windows startup entry is already enabled, it is migrated to a current-user Startup shortcut targeting the installed copy; installation does not enable startup otherwise or change AmbientLite's startup entry. Close an older preview once before launching the installed version. Subsequent launches of the installed version signal the running instance to reopen its window instead of creating another process. Close the installed app/companion before updating its files.

1. Install the official [OpenRGB](https://openrgb.org/releases.html) Windows build. This preview was tested with OpenRGB 1.1, SDK server protocol 6.
2. For RGB RAM, install the official signed [PawnIO](https://pawnio.eu/) driver. OpenRGB needs the appropriate elevated hardware access; the test PC uses OpenRGB's existing Windows service.
3. Keep the SDK listening locally on `127.0.0.1:6742`. Pause competing lighting software. EmberRGB does not start another OpenRGB process or stop services automatically.
4. Run `EmberRGB.exe`. Saved lighting is restored when enabled. Select the devices you want to edit; colour and brightness changes update those devices live. Use **Refresh devices** after releasing access or reconnecting hardware.

## Sidebar and ambient lighting

The sidebar groups **Monitoring**, **System specs** and **Displays** under Your computer; **Device lighting**, **Ambient lighting** and **Mouse** under Make it yours; and **Home Assistant** under Connections. **Preferences** remains at the bottom. Ambient lighting controls the existing AmbientLite screen-sync/static engine from EmberRGB, including colour, brightness, smoothing, refresh rate, display/strip setup and startup/closing choices. No second capture pipeline is created. The full ZIP includes the companion; keep its folder beside EmberRGB.exe. AmbientLite remains independently usable. See [integration architecture, controls and limitations](docs/AMBIENT-INTEGRATION.md).

From 0.5.4, EmberRGB automatically connects to AmbientLite or starts its bundled companion at launch, using AmbientLite's saved mode/startup choices. **Connect AmbientLite** is a recovery action rather than a normal startup step. Startup waits for any foreground device operation before connecting and uses the bounded engine-readiness handshake. Launching EmberRGB with `--tray` keeps its loading window invisible and inactive. **Launch AmbientLite with EmberRGB** can still be unchecked for an explicit opt-out; previews without the new preference marker migrate to automatic connection once. This does not enable Windows startup by itself.

The shared native control styles, spacing and typography are documented in [Interface system](docs/DESIGN-SYSTEM.md).

## Everyday controls

Right-click the tray icon for **Quick access**. Device lighting has five colour swatches, Turn off and saved preset chips. Colours and saved presets apply immediately; colours keep the existing brightness, while presets retain their saved brightness and device selection. Ambient lighting has **Static** / **Screen sync**, five colour swatches and Pause/Start. An ambient colour switches to static mode; mode/colour actions keep unrelated live settings and brightness, then update the main view. Display profiles are available in a collapsed Displays section. Opening the panel preserves an existing ambient draft.

The Viper V3 Pro card shows battery fill/percentage, charging when reported, and six polling-rate choices. Opening the panel or pressing its mouse Refresh makes one bounded settings read; there is no battery polling timer. Clicking a rate changes only polling, skips an unchanged rate, and checks readback; DPI and power settings are untouched. An asleep or unavailable mouse keeps rate buttons disabled until a successful refresh. Native mouse input remains handled by Windows.

Single left-click also opens quick access; double-click opens the main app. Escape, Close or clicking elsewhere dismisses the popup. The main window also has a Quick access button. Both brightness sliders remain in the full app. `--quick-access` opens the panel after initialization (combine with `--tray` to hide the main window). Hidden construction/layout checks and an offscreen fixture render pass without showing windows; actual taskbar interaction and cross-DPI coverage remain pending for this redesign.

- One card selects each device. **All** and **Clear** change the selection together; the status names the selected targets. Changing a selection does not recolour its devices.
- The motherboard's **Choose zones** expander exposes Polymo/ARGB selection. Single-zone devices do not repeat a second checkbox. Detailed controller names and firmware information live in Preferences.
- Colour and brightness edits update only the selected devices, with bounded writes and final-value readback. Turn off remains explicit. Device and colour columns scroll within the available space.
- Named colour choices and saved presets stay on the main screen. Loading a preset applies its saved targets/settings. Saving opens a small name dialog; an existing name shows **Update preset** and an overwrite notice.
- Unsupported effects are hidden for the current selection. Colour cycle explains its own palette and disables controls it does not use.
- Invalid hex input shows an inline hint and does not write, while keeping the hardware connection available.
- **Preferences → Release lighting access** releases the keyboard for VIA. The **Lighting** and **Mouse** tabs switch between controls. Ctrl+Enter applies lighting; Ctrl+S opens Save preset.

## Mouse controls

Open **Mouse** to read the wireless Viper V3 Pro. Close Synapse's configuration app first. Polling-rate changes save immediately. DPI and sleep fields save when you press Enter or leave the field. Unchanged settings are not rewritten. **Refresh mouse** discards the draft and reads current settings and battery status. Battery is a device-reported estimate, refreshed manually.

The mouse adapter uses Windows' existing HID feature-report interface. It needs neither OpenRGB/PawnIO nor a new service, driver, input hook or Synapse SDK. Mouse settings remain available if RGB discovery fails. Handles close after each read/apply operation. Nothing continuously polls or rewrites the mouse in the background, and lighting restoration does not apply mouse settings.

Version 0.4.1 handles transient receiver replies with at most three attempts per manual query. Checksums and command identity are still required. Configuration writes are sent once; only their acknowledgement reads can be retried. Optional battery/charging/stage/threshold read failures no longer disable verified DPI, polling and sleep controls. Error messages distinguish a missing receiver from a connected receiver whose mouse is not replying.

DPI, polling rate and sleep writes passed acknowledgements/readback on the actual receiver and remained readable by a separate process after the original control handles closed. Current DPI also remained after EmberRGB exited. These checks do not establish power-cycle persistence, actual report frequency under load, charging transitions, or long-duration stability. Razer Central/Game Manager services remained running during these tests; the Synapse configuration app was absent. A full Razer-service-off test is still pending.

The SDK connection uses only loopback. The OpenRGB GUI can be closed while its service remains active. Do not edit lighting from multiple SDK clients at once. Disconnecting EmberRGB releases its SDK connection and its keyboard raw-HID handle; OpenRGB continues to own its hardware controllers.

**Keyboard:** close/disconnect the VIA browser configurator while EmberRGB controls its raw-HID lighting interface. Normal typing uses separate HID collections and is not intercepted. The tested profile is GMMK Pro ISO, USB release 0001, raw usage FF60:0061, 33-byte Windows HID reports and VIA protocol 11. Compatible RGB Matrix replies are required before lighting writes. Other profiles/protocols fail closed. Keys and side lights share the firmware's global HSV controls; independent/per-key zones and additional keyboard effects are not implemented. The keyboard remains available when OpenRGB is unavailable, provided its VIA interface can be opened exclusively. Hardware-independent keymaps and input settings are outside this adapter.

The keyboard firmware executes the solid colour. EmberRGB sends a few setting commands on Apply, checks acknowledgements/readback and does not stream frames or poll the keyboard. Closing the connection retained the tested colour. Power-cycle persistence is not claimed: no VIA Save/EEPROM operation is sent. Software presets can reapply the colour; actual restart/sleep recovery testing remains pending. Brightness is normalized by the firmware and may round by one 8-bit step.

**Motherboard zones:** OpenRGB currently reports four addressable zones, each configured to 100 LEDs. These are backend configuration values, not verified physical strip counts or proof that every header is occupied. No header resizing is performed. Use all motherboard zones for the initial switch into Direct mode. Once Direct is active, individual zone updates preserve the backend's other LED colours.

**Effects:** Static colours on the motherboard use one Direct update; EmberRGB does not stream frames or poll lighting continuously. Hardware breathing and colour cycle are exposed only when all selected controllers support them; they remain disabled for motherboard or keyboard selections because only static/off controls are verified there. A controller-wide mode change can affect all its zones, so the preview requires full selection when changing modes. Colour-cycle brightness depends on the controller; RGB scaling only controls modes that accept a colour.

Presets are stored in `%LOCALAPPDATA%\EmberRGB\settings.json` using atomic replacement and a backup. They use device identities, not transient SDK indices. Existing direct-monitor presets are retained but do not silently map to different SDK devices. Device relocation that changes its identity requires reselecting it.

Closing the window keeps the tray controls available. **Quit** exits the app without stopping OpenRGB. Start with Windows is per-user and opt-in. It uses a single `EmberRGB.lnk` in the Windows Startup folder, with `--startup` and an explicit working directory. Disabling the preference removes the shortcut and any legacy Run entry. Background duplicate launches leave the existing window hidden. Local startup diagnostics are saved to `%LOCALAPPDATA%\EmberRGB\startup.log`. Restoration is opt-in and event-driven. At startup and reconnect, EmberRGB reapplies the saved colour/effect and brightness directly to saved targets, preserving the full saved selection even when some devices are absent. It retries missing or failed targets seven times, with 2, 4, 8, 15, 30 and 30 second gaps, then stops; successfully restored devices are not continuously rewritten. Manual lighting changes cancel pending restoration. AmbientLite startup proceeds while RGB devices become ready. Actual sleep/reconnect/reboot testing is still required, and successful SDK readback does not prove physical light output.

Normal launches connect automatically without applying lighting. `--tray` hides the window after initialization; `--disconnected` leaves device access released. `--software-rendering` is a capture-compatibility diagnostic option; normal WPF rendering is the default.

## Build and check

Windows x64 and .NET Framework 4.8 are the intended runtime. The build uses the framework C# compiler and WPF libraries already present on the test PC; no SDK or NuGet packages are required.

```powershell
.\build.ps1
.\bin\SdkTests.exe
.\bin\ProtocolTests.exe
.\bin\ViaTests.exe
.\bin\MouseTests.exe
.\bin\SdkProbe.exe
```

The SDK probe defaults to read-only discovery. `--green`, `--coral` and `--headers` explicitly change the enabled controllers. Do not run them while other clients are changing lighting. `ProbeVia` only queries protocol/version values. `ViaProbe` also reads lighting values; `--green` and `--off` explicitly change keyboard runtime lighting and require EmberRGB/VIA to release its raw-HID interface. `ViaTests` checks packet allowlists, response validation and HSV conversion without hardware writes. Direct Aura prototypes are research tools and must not run against devices owned by OpenRGB.

See [architecture](docs/ARCHITECTURE.md), [implementation plan](docs/PLAN.md), [verification](docs/VERIFICATION.md) and [resource measurements](docs/RESOURCES.md).

`MouseProbe` reads mouse settings without changing them. `MouseHardwareTest --test-and-restore` is an explicit hardware test: it briefly changes DPI, polling and sleep, verifies via an independent process, and attempts to restore each original value in a finally block. It records the original settings in `%TEMP%\EmberRGB-mouse-test-original.txt`. Do not run it alongside another configuration client; an unplug or process termination can prevent restoration.

## Licensing

GPL-2.0-or-later. OpenRGB packet structures and the direct Aura research adapters are adapted from GPL OpenRGB sources, with notices retained. OpenRGB and PawnIO are separately installed dependencies, not bundled binaries. See [third-party notices](THIRD-PARTY-NOTICES.md) and the accompanying license files.

App traffic can start automatically after one-time setup in Preferences → Sensor settings. Its protected helper runs on demand through Task Scheduler, without a service or repeated UAC prompts. See [setup, privacy and removal](docs/APP-NETWORK.md).

Lighting and ambient controls now apply live; mouse polling saves on selection, and DPI/sleep fields save on Enter or leaving the field. The sidebar hamburger remembers expanded/collapsed navigation. See [live controls and independent device colours](docs/LIVE-CONTROLS.md).

0.11.1 corrects live-edit validation/status feedback and shows the installed version in Preferences.

0.11.2 restores the earlier two-column device-lighting layout while preserving live controls. Incomplete backend detection and missing saved zones are reported in diagnostics.

Preferences includes manual checks/downloads for EmberRGB and compatible AmbientLite companion releases. See [update behavior and publishing](docs/UPDATES.md).
