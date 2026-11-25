# Verification record — 2026-10-30

## Actual device results

- Read-only USB descriptor enumeration identified GMMK Pro ISO, Razer Viper V3 Pro, ASUS motherboard/monitor Aura interfaces, Robobloq, and an additional Corsair 1B1C:1C0D interface whose model remains unidentified. No Corsair commands were sent.
- Windows inventory identified Z690 Hero Rev 1.xx, two G.Skill F5-6400J3239G16G DIMMs and an ASUS RTX 4080 subsystem.
- VIA raw-HID protocol query returned version 11. Firmware-version query returned zero. No keymap, lighting, EEPROM, reset, bootloader or flash commands were sent.
- The PG34WCDN Aura interface returned a configuration with three LEDs. HID writes completed, but visual colour verification was interrupted/initially disabled in the monitor menu. Monitor support is not claimed complete.
- OpenRGB 1.1 service initially reported GPU, motherboard, Stream Deck and Robobloq, with no RAM. No PawnIO driver was registered.
- Official PawnIO installer Authenticode signature was valid, signer namazso.eu. After explicit user approval, installer returned 0, the PawnIO driver was Running, and OpenRGB's service was restarted. No fan service was changed.
- Two ENE DRAM controllers then appeared at SMBus 0x71 and 0x73, firmware AUDA0-E6K5-0101, eight LEDs each. These correspond to the two installed G.Skill DIMMs by inventory and visual behaviour.
- Static green SDK writes passed mode/colour readback. The user confirmed both RAM modules and Polymo lighting changed. The GPU's own LEDs are disconnected; its waterblock uses a motherboard header. Hardware Static did not change the ARGB headers.
- A single Direct green frame to the motherboard passed SDK readback. The user confirmed everything in that lighting test was green except the keyboard. The app therefore uses one-shot Direct static updates for the motherboard.

## Automated checks

- Native x64 release build using Windows framework compiler.
- SDK parser tests: transient SDK index independence, controller write allowlist, inconsistent zone/LED count rejection, rejection of every truncation of a valid fixture, mode length/index and colour serialization.
- Direct Aura research packet tests: command/mask bounds, sparse selection, RGB byte order, volatile-only packet fields and mode allowlist.
- SDK readback on actual DIMMs and motherboard. GPU readback was initially tested before physical disconnection was known; the GPU is now excluded from writes.
- Native UI test selected both RAM modules and all motherboard zones, applied green, received matching SDK readback, saved a Green preset, and reloaded the saved preset list after restarting EmberRGB. Start with Windows and restoration stayed opt-in/off.

## Not yet verified

Actual sleep/resume, reconnect after USB relocation, unattended restoration at sign-in, clean-machine deployment, hardware retention without OpenRGB running, long-duration stability, monitor visual support, physical header names/counts, and Razer configuration. SDK state readback does not prove visible light output.

## Keyboard increment — 0.2.0

- Read-only queries returned valid RGB Matrix channel 3 values on the installed VIA protocol 11 firmware. The original observed state was effect 31, brightness 222, hue 6 and saturation 128. A sentinel-filled firmware-version query returned a real zero, not an untouched request buffer.
- Exact PCB revision and firmware build could not be established. Runtime-only VIA control was explicitly approved with that limitation before the first lighting write. No flashing, EEPROM Save, keymap, macro, reset, bootloader or input-interception operation was performed.
- Solid green was applied using hue 85, saturation 255 and normalized brightness 160. Write acknowledgements and readback matched, with firmware brightness rounding to 159. The user confirmed green keys/side lighting and normal typing.
- After closing and reopening the raw-HID handle, effect 1, hue 85, saturation 255 and brightness 159 remained. This tests retention after closing the connection, not USB power loss or reboot.
- Off was acknowledged and read back as effect 0. Reapplying green restored effect 1. Applying the app's current orange colour to the keyboard alone also passed readback and stored its VIA zone identity in the last-applied software preset.
- The native device list shows the keyboard independently of both DIMMs and the motherboard. Unsupported keyboard effects are disabled for selections containing it.
- ViaTests covers lighting-only command construction, rejection of unverified effects/speed/save values, strict report/channel framing, write-ack validation and HSV conversion. Existing SDK/direct-Aura checks still pass.

Keyboard per-key zones, additional effects, exact firmware identification and power-cycle persistence remain unverified and are not exposed as supported features.

## UX increment — 0.3.0

- The main screen was reviewed on the test PC with all four devices present. Device selection, colour controls, saved presets and the fixed action card are visible together.
- Clearing device selection was checked in the UI: the count becomes zero and Apply, Turn off and Save preset become disabled. Existing device controls remain available for reselection.
- An Apply through the redesigned UI returned matching device readback. No hardware protocols changed in this increment.
- The save dialog was visually inspected with an existing preset name: it shows the overwrite notice and Update preset action. Cancel leaves the preset data untouched.
- After feedback on visual clipping/alignment, the footer became a padded rounded action card with equal-height buttons, and the colour wheel can shrink with the available space. The title bar, dialog and tray use the application icon.
- SDK, direct-Aura packet and VIA command/response tests continue to pass. Cross-DPI and full recovery testing remain pending.

## Mouse increment — 0.4.0

- Windows enumerated wireless 1532:00C1, release 0101, interface 0 with a 91-byte feature report. Shared zero-access handle and built-in HID feature APIs successfully returned matching checksummed responses. No input stream, hook, filter driver or firmware operation was used.
- Read-only results: firmware 1.14, battery 189/255 (~74%), charging false, DPI 800/800, polling setting 2000 Hz, sleep 180 seconds, threshold 77/255 (~30%), five DPI stages 400/800/1600/3200/6400 with active stage 2.
- Explicit test changed DPI to 900/900, polling to 1000 Hz and sleep to 240 seconds, checked write responses and readback, then restored 800/800, 2000 Hz and 180 seconds. Stage table stayed unchanged. Repeated retention test checked the changed settings in an independent process with all original control handles closed; restoration passed for all three settings.
- Native Mouse page was visually inspected on the test PC. Invalid DPI 0 disables Apply with a range hint; a linked-axis 900 DPI draft updates both inputs and enables Apply. Apply returned device confirmation; 900/900 remained readable after EmberRGB exited. Original 800/800 was then restored through the UI. Polling/sleep remained 2000 Hz/180 seconds.
- The normal Synapse configuration app was absent, while Razer Central and Game Manager services remained running. Complete service-off operation, physical DPI/cadence, charging transitions, timed sleep/wake, power-cycle retention and stage editing remain unverified. UI navigation uses the mouse device through Windows' normal input path; user confirmation of everyday movement/clicks remains pending.
- MouseTests passes command construction/bounds, all response truncations, checksum/status/identity rejection and extended wireless polling framing. Existing RGB/VIA checks pass. Package validation never runs the hardware-changing test automatically.
- After an idle period, all manual queries returned explicit device timeout status 4 and were rejected. The restored-settings UI confirmation preceded those timeouts. After the user physically moved the mouse, all eight queries succeeded again and the native Refresh mouse action restored the live readout. DPI 800/800, polling 2000 Hz, sleep 180 seconds and the original stage table remained. This verifies recovery from the observed timeout after a physical wake, not exact sleep timing or USB power-cycle retention.

## Mouse reply reliability — 0.4.1

- Reproduced the user's unavailable-controls state while Windows still enumerated the 1532:00C1 interface-0 feature collection. Several queries succeeded, while DPI/stage responses failed strict checksum validation. Captured DPI/stage replies included stale buffer contents or a previous checksum. Repeating the same DPI read yielded a valid reply; no checksum bypass was added. The mouse then reported 800/800 DPI, 8000 Hz and 180-second sleep (the user's current settings).
- Added up to three read attempts with 60/120/180 ms waits. A write is sent exactly once; only its acknowledgement GET can be repeated. Permanent failure/unsupported statuses still fail immediately. A session-wide named mutex prevents overlapping multi-query/readback sequences from cooperating EmberRGB clients. No continuous polling or new service was introduced.
- After the fix, 20 consecutive complete hardware snapshots at the current 8000 Hz setting all succeeded, with zero failed optional fields. No mouse settings were changed during this fix. Opening the packaged Mouse page and manual Refresh returned live firmware 1.14, about 73% battery, 800 DPI, 8000 Hz and three-minute sleep with enabled controls.
- Regression fixtures check recovery from corrupt replies, persistent-corruption limits, exactly one SET on delayed/bad write acknowledgements, no retry on unsupported commands, optional-feature degradation without fabricated readings, core-failure rejection and interface collection suffix matching. Existing strict framing/checksum/status tests and RGB/VIA suites still pass. The bounded sample does not establish long-duration or all-reconnect reliability.

## Sidebar and AmbientLite integration — 0.5.0

- Visually inspected the native sidebar, Device lighting, Ambient lighting, Mouse and Preferences pages. Ambient static mode exposes its wheel/curated colours/hex controls; screen mode exposes smoothing and rate. Setup/startup choices are collapsed by default and the action card remains outside the scrolling content.
- Read the installed AmbientLite 0.3.2 UI and settings before transition: screen sync running, DISPLAY2, GPU capture, 71 LEDs (41 top + 15 per side), reverse true, brightness 100%, smoothing 45%, target 20 fps, saved static colour #FF541F. Backed up the preference file, requested normal shutdown, then ran the compatible companion with the same preferences.
- Applied Blue hour #8CBFFF at 35% through EmberRGB; the engine reported running static mode and saved those values. The first requested physical check reported no visible change; the user subsequently reported that a manual attempt worked. This is documented as a working manual observation, not proof that the first automated visual test succeeded.
- Restored the original screen-sync preferences, then checked pause and start replies. The engine returned running screen mode with the original configuration. No mouse configuration, fan control or motherboard/keyboard lighting write was part of this increment.
- From the packaged EmberRGB, Connect normally closed the installed legacy AmbientLite via its existing local exit event and launched exactly one packaged companion. The engine's screen-frame counter advanced (88 to 106 over the sampled interval), while its standalone window/tray remained hidden. No second capture pipeline was created.
- Quit through EmberRGB Preferences cleanly exited both EmberRGB and the companion it launched. A fresh launch with the launch-with-EmberRGB option started one companion again and reported running screen sync with Transitioning=false. A bounded status handshake fixes a stale Connecting header without continuous polling.
- Combined resource sample is in RESOURCES.md. Launch-with-EmberRGB was enabled temporarily for that launch/resource test and restored afterward; Windows startup preferences were not changed. The original ambient configuration was restored.
- AmbientLite control framing/bounds/version/truncated-client checks pass, as do its session/shutdown and 100 mode round-trip tests. All EmberRGB SDK/Aura/VIA/mouse checks pass. API source equality is checked during packaging; MIT notices and the separately built companion are included. Full sign-in/reconnect/sleep recovery, cross-DPI coverage and additional-device screen-reactive output remain unverified/not implemented.

## Tray quick access — 0.5.1

- Right-click is wired to a reusable native quick-access window instead of the legacy context menu. Device brightness and Apply/Off use the existing selection/draft. Preset buttons explicitly apply saved targets; ambient actions reuse the existing control connection. Opening performs a bounded status read without launching or mutating the engine. Escape/deactivation dismiss; double-click opens the main window. Placement clamps to the cursor monitor's working area with device-to-WPF coordinate conversion.
- The first preview failed during popup construction with `No NameScope found to register the Name 'QuickClose'`, as shown in the user's screenshot. Fixed by establishing the code-built window's name scope before registering controls, and by guarding synchronization until the full view exists. Popup-opening exceptions now produce an in-app status rather than escaping through the WPF loop/modal startup-error path.
- TrayQuickTests executes the actual popup builder on an STA thread with the main XAML/resources, checks registered controls, two-way brightness drafts, ambient state, busy gating and hidden layout. Neither window is shown, no tray icon is created, no user settings are loaded/saved and no hardware is accessed. It passes and is required by packaging.
- The user requested uninterrupted gaming, so the fix was built/tested/packaged without Computer Use, app activation or restarting running apps. Actual right-click placement/dismissal, taskbar interaction and cross-DPI appearance remain pending for an interactive test when the user is ready. No claim is made that the popup has been visually verified.

## Compact quick controls — 0.5.2

- Removed both popup brightness sliders. Added seven named colour swatches to each lighting card. Device swatches force static colour, clear an Off draft and apply to the existing selected zones at the existing brightness. Saved presets are inside a Presets button/list in that card, with a bounded scrolling area rather than a separate card. Full-app brightness controls remain.
- Ambient Static and Screen sync buttons apply immediately. Ambient colour swatches choose static mode. These actions read current engine settings and change only mode/colour; unrelated live brightness, layout, capture and startup choices are preserved. A paused engine starts after a mode/colour choice. Explicit quick actions update the main ambient view from confirmed live settings; merely opening the popup preserves its unsaved draft.
- Added a Viper V3 Pro card with battery fill/percentage, charging state when known, and six polling buttons. Opening/Refresh reads only polling, battery and charging, using the existing strict report checks and bounded retries. Polling clicks call only the existing polling setter and verify readback; an unchanged rate skips the write. No DPI, sleep, key mapping or input-stream operation is involved. There is no timer polling the mouse. Device-change notifications invalidate the quick state.
- The new read-only path was checked on the actual receiver: 2000 Hz, 70% battery, charging false. No polling rate or other hardware setting was changed while the user was gaming. Live rate-button writes and interactive tray behaviour in this redesign remain unverified.
- Hidden STA tests construct the production view, assert no popup sliders, exercise the integrated preset toggle, check colour/ambient-setting isolation, battery/polling display, busy gating and reconnect invalidation. An offscreen fixture PNG was rendered and inspected without showing or activating any window; it uses simulated state and does not represent live telemetry. Framing, quick-query allowlist and optional battery-failure fixtures pass, along with all existing package checks.

## Per-user installation and launch activation — 0.5.3

- Installed the complete package to the current user's LocalAppData Programs/EmberRGB folder and created EmberRGB.lnk in the current-user Start menu Programs folder. Read back the shortcut target, working directory and icon configuration; the installed executable hash matches the packaged executable, and its companion is present.
- The user's existing enabled EmberRGB startup entry pointed to a preview folder. Installation migrated that existing entry to the stable installed executable with --tray, without enabling any new startup entry or changing AmbientLite startup. Existing preferences were not imported or rewritten.
- Running preview/companion processes were left alone. The first installed launch requires closing the older preview once, since older versions do not have the new activation endpoint. No Search UI or app window was opened during installation, respecting the uninterrupted-gaming constraint.
- New launches use a local named event to signal an already running installed instance to show its window. The primary instance waits asynchronously; only a secondary launch makes bounded startup-registration retries. Isolated activation tests verify repeated signals and endpoint cleanup without opening app windows or addressing the live instance. All existing package checks continue to pass. Actual Windows Search interaction and sign-in remain pending for the user to try.

## Automatic ambient connection — 0.5.4

- The installed preference was AmbientOnLaunch=false, so launch did not invoke the companion connection at all. Automatic connection is now the default, with a configuration marker that migrates older previews' unconfigured flag and preserves a later explicit opt-out. The current user's preference was enabled without changing RGB restore, ambient mode/brightness/layout, mouse settings or Windows startup enablement.
- Startup awaits the operation semaphore before connecting, instead of returning without trying if another device command happens to be active. Existing bounded pipe/engine-readiness checks remain; no continuously polling service was added. Tray startup initializes the main window invisible/inactive until it is hidden, while an explicit Show/Search request can still reveal it.
- StartupSettingsTests verifies new defaults, old-preview migration, preserved RGB restore, explicit opt-in/out and opt-out serialization, without accessing user preferences or showing windows. All existing package checks pass. Reopening/sign-in verification was deferred because the user is gaming.
- The installed primary executable was replaced for the next launch while retaining the old image as a backup. Its hash matches the packaged 0.5.4 build. The companion binary is unchanged. The running EmberRGB and AmbientLite process IDs remained 40140 and 4716: neither app was restarted or activated. If the older running process saves its older settings schema before exit, the missing-marker migration still enables auto-connect on the next updated launch.

## Startup shortcut correction (0.5.5)

After the user reported an actual reboot with no EmberRGB process, the old HKCU Run command was present and correctly quoted, with no EmberRGB crash in the Application log. The previous preview recorded no startup diagnostics, so the cause of the missed launch could not be established. Replaced that registration with a per-user Windows Startup shortcut carrying an explicit installed working directory and --tray argument. Installer migration preserves enabled/disabled intent and removes the legacy entry. The preference uses the same registration helper. No scheduled task, elevation or background service was added.

The installed shortcut was checked for target/arguments/working folder, and the installed app was launched with those exact values without a visible window. startup.log recorded Tray ready and Startup complete; RGB=True; ambient=True. Both installed processes remained running with no main window handle. This verifies a hidden cold launch in the current session; a subsequent Windows sign-in remains to be tested. New isolated shortcut tests verify the native .lnk round trip, including a target path containing spaces. Startup logging records launch path, tray creation, completion and synchronous startup failures.

## Saved lighting restoration correction (0.5.6)

The configured Restore flag was true, but the earlier flow made one discovery/apply attempt at startup. Missing controllers could prevent application, and successful restoration through the UI could overwrite Last.Zones with only the targets discovered in that session. The new flow keeps an immutable saved snapshot, applies directly to available saved devices, tracks successful targets, and retries only pending targets with bounded backoff. It preserves Last and saved presets. Manual lighting changes, release, suspend, disabling Restore or quitting cancel remaining work. AmbientLite can connect independently while restoration waits for RGB devices.

LightingRestoreTests uses fake backends to cover partial discovery, a late motherboard, failed writes, cancellation, preserved settings, brightness scaling, and stopping writes after success. An explicit hardware invocation of that same restore implementation applied the current saved #FF7A25 at 70% to seven saved OpenRGB zones: both RAM modules and all five motherboard zones. SDK writes/readback passed, remaining targets were zero, and the settings.json hash was unchanged. The keyboard was not in the saved Last selection and was not written. Physical light output and a full reboot using the new build have not been reverified. The installed executable is updated for the next launch without restarting the active apps.

## Monitoring and startup placement — 0.6.0

Added a native Monitoring landing page with the existing four sidebar destinations retained. Read-only Windows counters and the existing HWiNFO shared-memory feed supply CPU/GPU, temperature/clocks/fans, physical memory, network, storage and top-process data. Sampling is guarded against overlap and stops for a hidden/minimized window or another selected page. GPU/waterblock cooling is unassigned until a source is selected. Source failure clears sensor values; the feed's 12-hour non-Pro limit is respected.

MonitoringTests checks sensor table bounds, unsupported cooling-source mapping, dashboard navigation and hidden timer gating, then reads live hardware and renders the actual UI offscreen without showing windows or writing cooling settings. The 1240 x 760 preview was inspected for layout; four process rows, all cards and the footer fit. Startup settings tests cover migration/defaults and explicit dashboard/placement choices. Startup shortcut tests now assert --startup. Live visible-window resource comparison, mixed-DPI/missing-monitor placement and actual reboot remain pending. CAM was left running.

## Complete visible setup versus CAM — 0.6.1

The initial 0.6.0 production launch exposed a dispatcher-affinity bug: visibility could trigger the first asynchronous sensor read before Application.Run installed a synchronization context. The continuation and its error path touched WPF controls from a worker thread. Startup now installs a DispatcherSynchronizationContext before showing windows, monitoring explicitly marshals result/error publication to the window dispatcher, and unhandled UI exceptions are recorded to startup.log. Regression checks exercise success and sensor failure without an ambient SynchronizationContext and verify publication on the owning UI thread.

A clean installed launch was verified visually with Monitoring on DISPLAY1. Startup logging confirmed all seven saved RGB zones restored on the first attempt, with the AmbientLite companion connected automatically. Both CAM and EmberRGB monitoring pages were left visible, the computer-use kernel was reset, and two roughly 45.7-second simultaneous resource samples were taken without further UI inspection. See FULL-STACK-COMPARISON.md for all dependencies, shared helpers, remaining services, drivers, counter definitions and limits. This verifies manual cold launch and display placement, not a full Windows sign-in or sleep/wake cycle.

## Allocation optimization — 0.6.2

Added regression checks for immutable sensor snapshots, unchanged-data reuse, renamed/reidentified metadata, stale-feed rejection, invalid indices/numeric values, selected sensor changes and read-buffer reuse. Retained UI row identity is checked through sorting, replacement and disappearance. All existing checks remain required by packaging. The running installed app was reloaded through its own Quit control, retained its DISPLAY1 placement and full visual layout, restored all seven saved zones, and connected the active 40-fps companion. UI inspection was detached before the visible after sample. No other backend/driver settings were changed. Results and limits are in OPTIMIZATION.md; no visible-app RAM saving is claimed.

## Process details and compact shell — 0.7.0

Production layout renders were inspected at 1240 x 760, 960 x 640 and 720 x 480, with additional compact Lighting/Mouse pages. Tests assert responsive sidebar widths, caption/action bounds, page navigation, retained rows and hidden sampling. Existing lighting, VIA, mouse, tray, activation, startup and restoration checks pass. Live PDH checks launch two same-named test processes and verify both PIDs are retained: native arrays can repeat the same instance name, and occurrence indices must be preserved before filtering invalid values. On this PC the installed app now includes all 20 Firefox processes in its grouped RAM total (about 2.1 GiB at inspection).

The installed app was restarted through Quit and updated to 0.7.0. Its integrated header, maximize/restore, RAM-column sorting and resize to approximately 960 x 640 were verified on DISPLAY1. The sidebar collapsed to icons and the table remained accessible. The app was left in this compact layout. Startup diagnostics reported RGB restoration of all seven saved zones and automatic ambient connection; this was a normal launch, not a new Windows sign-in.

The optional network collector independently attributed send and receive bytes for IPv4 TCP, IPv4 UDP, IPv6 TCP and IPv6 UDP using localhost fixtures. A deterministic stream test covers a resume request arriving during a pause acknowledgement. The final extended live pause/resume test was cancelled at UAC; network details remain off in the installed app. Mixed-DPI transitions, Snap hover, high throughput, long-duration tracing and physical reboot verification remain pending. See PROCESS-DETAILS.md for accounting and permission boundaries.

## Metric details, specs and sensor corrections — 0.8.0

Thirteen packaged checks pass, including new sensor mapping and monitoring-detail suites. Fixtures cover regular/effective/bus/ring clock separation, exact coolant mapping, missing/negative readings, paired PSU input/output and estimated-input labels; sorting of all five numeric columns in both directions with unknown-last semantics and stale app traffic; retained-row identity; hidden GPU fan text/bar; absent environment readings; detail dismissal through Monitoring navigation; bounded history and explicit pause/source gaps; optional fan cards; responsive detail layouts; cached specs and zero free-space formatting. A separate independent review re-ran the focused suites and found no remaining release blocker.

Read-only Windows inventory returned 31 items with zero unavailable categories. Live HWiNFO confirmed the regular P-core clocks, CPU/GPU power, Corsair RM1000i output/input estimate and ASUS EC Water In T Sensor. Values vary with workload: examples were 5300 MHz fastest P-core, about 148–252 W PSU output and 25°C coolant; these are observations rather than calibrated accuracy claims. No fan/pump commands, firmware changes, new service/driver or UAC prompt were used.

Production renders were inspected at 1240 x 760 and 720 x 480, every metric detail at 430 x 480, two-column CPU details at 760 x 710 and compact System specs at 720 x 480. The installed app's CPU and app/process detail windows displayed live readings/graphs; leaving Monitoring dismissed the owned window. System specs loaded the actual i7-13700K, RTX4080 and other Windows inventory in the compact shell. A final navigation refinement also dismisses details when clicking Monitoring itself and is covered by a regression check. The final installed copy was left on Monitoring on DISPLAY1, with automatic companion connection and all seven saved RGB zones reported restored.

Known limits: process grouping uses executable names; a same-executable PID reused entirely between samples cannot be creation-identity proven. Detail histories describe observed dashboard samples, not continuous recordings. Inventory values come from Windows/firmware and can be incomplete. Mixed-DPI transitions, long-duration history/resource tests and a fresh Windows sign-in remain pending. App network collection remained off throughout this update and its optional overhead is excluded from the new resource observation.

## UI refinement — 0.8.1

Inspected the running 960 x 640 app on Monitoring, Device lighting, Ambient lighting and Mouse. The main issue was density: only one process row fit below the large monitoring cards. Below 740 pixels of window height, smaller gauges and tighter card spacing, paired network rates and compact storage bars now expose all five default process rows at 960 x 640. A regression assertion checks this viewport and checks that the roomier layout returns at larger sizes. The 720 x 480 stacked and 1240 x 760 wide layouts also render successfully.

Clickable metric cards have a subtle detail arrow and hover/focus outline, with a constant border width to prevent focus shifting content. Process rows highlight on hover/focus. Detail-view accounting notes and the specs inventory explanation now use collapsed expanders, preserving access to the complete explanations. The integrated header separates the page name from the brand. All thirteen packaged checks pass. This changes presentation only: monitoring cadence, history bounds and device commands remain the same. No new resource saving is claimed.

## Shared interface system — 0.9.0

Replaced the mix of default Windows and custom controls with shared native WPF templates for buttons, fields, radio choices, dropdowns, expanders, tooltips and scrolling. Unified cards, heading typography and selected sidebar states; removed the unrelated lighting banner from Preferences and fixed-height lighting blocks. The colour wheel/presets use a natural layout. Disabled controls retain readable content. Existing hardware commands, cadence and saved preferences remain unchanged.

All fourteen packaged checks pass. The new ThemeTests cover normal single-line input height, toggling expanders through their header binding, vertical scrolling, horizontal scrolling through the native routed command, and dropdown selection/required popup structure without showing windows. Production renders of compact Lighting/Ambient/Mouse/Preferences, Monitoring and detail/specs/tray views were inspected. Shared control parts are retained rather than replacing controls with input hooks. See DESIGN-SYSTEM.md for visual rules and outstanding validation limits.

The 0.9.0 executable and matching helper are installed for the next launch. Desktop control twice returned 'failed to activate captured window', so the current 0.8.1 session was not forcibly stopped. The unchanged companion executable was hash-checked before the main executable was staged and renamed in place with a rollback copy. Start menu/startup paths remain unchanged. The running lighting engine was left intact. Live popup interaction on 0.9.0 is consequently pending; the fourteen noninteractive checks and production-layout renders passed. Quit through Quick access and reopen from Search to load the installed build.

## Dashboard balance and Preferences sensors — 0.9.1

The overview now shows four grouped apps by default. The Top apps heading expands/collapses the existing twelve-row view; separate More and Show processes controls are removed. Clicking an app row still opens its usage details. Compact gauges use 84-pixel rings, 20-pixel maximum text and a bounded downscaling Viewbox; 100% text bounds are checked against the inner space for CPU/GPU/Memory. CPU/GPU sensor rows align from the top, and app leader rows share a bottom-aligned footer.

The auxiliary strip is a full-width, evenly spaced row of PSU output, CPU package power, GPU power and coolant inlet temperature. Smaller layouts reflow it into two columns. These use the already verified HWiNFO sources; unavailable values remain hidden. PSU output is still distinct from wall power and the component readings.

Sensor settings and the sensor-source/update indicator moved into Preferences, under Monitoring & sensors. Preferences refreshes only the shared sensor feed through the existing timer; it does not open process counters, read disks or trace network activity. The dashboard sampler and optional network tracing pause there, resume on returning to Monitoring, and stop when hidden/minimized. Other page transitions retain their existing sampling pause behaviour. No additional polling loop was added.

All fourteen packaged checks pass. New checks cover the four-row default and heading toggle, 100% gauge text bounds, four visible rows within 960 x 640, reversible density, and a sensor-only read without process/disk results. Rendered layouts were inspected at 960 x 640 and 720 x 480 plus Preferences. Desktop automation returned out-of-bounds coordinates and unreliable navigation, so the existing running session was left intact; the installed update takes effect after Quit and reopening. A live Preferences polling/navigation exercise with the final build remains pending.

## Processor card readings and wheel routing — 0.9.2

The CPU/GPU model names now sit beside their titles. The GPU title no longer includes Core load; its underlying HWiNFO load source remains unchanged and is still explained in its tooltip/detail view. Compact processor gauges are 100 pixels (112 in the roomier layout), with bounded inner labels. Memory retains its 84/92-pixel gauge. Added fastest regular E-core beneath P-core, GPU Hot Spot Temperature beneath GPU Temperature, and GPU Memory Clock beneath core clock. Both the mapping fixture and actual read-only feed verified these sources. Memory clock is reported MHz, not an inferred effective GDDR data rate. The detail views retain histories for these new fields.

Network uses aligned full-width Download/Upload rows and the common card footer. Its optional tracing setup moved into Preferences. The overview says App traffic off when disabled, and retains the leading app when tracking is ready. These presentation changes do not start tracing or add polling.

Wheel events over the process card are now handled before its nested horizontal ScrollViewer consumes them. Vertical input scrolls the main dashboard; Shift+wheel keeps horizontal table scrolling available. A regression expands the app list, raises an actual routed PreviewMouseWheel event over the inner table and verifies that the main dashboard offset changes. Existing 100% gauge-text, four-row default, heading expansion/collapse, shared controls and sensor checks pass. All fourteen packaged checks pass; rendered 960 x 640 and 720 x 480 layouts and detail windows were inspected. Physical pointer testing in the installed build remains pending because desktop control was unreliable in the preceding update. The executable is installed for the next launch; the existing lighting/session is left running.


## Inline details and automatic app traffic — 0.10.0

All fifteen package test suites pass. Detail fixtures exercise CPU, GPU, Memory, Network, Storage, Power, Coolant and app detail pages inside the existing main window at 720 × 480 and 960 × 640. Checks cover Back navigation, no second window, bounded history, unknown readings, nearest-sample hover values with units/local timestamps and pause gaps. GPU fan collapse, process PID isolation, cached specs, sorting and normal hidden sampling checks remain covered.

One-time protected network setup was approved on the test PC. An unelevated test process then started its scheduled helper without another UAC prompt. Live loopback tests attributed both download/upload for TCP and UDP independently on IPv4 and IPv6; pausing/resuming retained the helper connection and resumed accounting. Registration checks cover the fixed Program Files action, no boot/logon trigger, no argument substitution or stored password, read/run-only user task permissions, bounded random pipe names and rejection of an unrelated process as the helper. This is an on-demand task, not another boot service. No system restart has been performed as part of this update.

Installed 0.10.0 was opened with the saved app-traffic preference enabled: traffic warmed up without a UAC prompt, RGB restoration applied all seven selected zones, and AmbientLite reconnected. Live GPU details stayed inside the main window; graph inspection displayed the recorded temperature/time, and Alt+Left returned to Monitoring.

A second clean Quit followed by `--startup` launch also restored app traffic without a prompt. Exactly one app, one network helper and one AmbientLite companion were present; the task DACL reported ordinary-user read/execute rights (0x1200a9), with full control reserved to SYSTEM/Administrators. This simulates the startup entry; it is not a full Windows reboot test.


## Live controls and collapsible navigation — 0.11.0

All eighteen package test suites pass. New fake-backend/transport checks cover immutable per-zone edits, latest-value coalescing, selection and refresh isolation, edits during transmission, independent saved states, acknowledged ambient versions, invalid text cancellation, mouse Enter/focus commits, changed-only mouse writes, external setting conflicts and disconnect recovery. Sidebar layout checks cover explicit expansion at compact width and collapse at wide width without saving user settings. Compact monitoring fixtures render at 720 × 480 and 960 × 640.

An independent review caught a mixed-colour motherboard restore issue after a controller mode reset. Restoration now batches the explicitly saved controller zones into one per-LED frame, then switches mode once. SDK tests verify mixed-colour full-frame transitions, rejection of partial mode changes, preservation of unselected LEDs and rejection of mixed colours in a global palette. Adapter tests also retain the motherboard Static/Off allowlist. No guard was weakened to paint unknown zones.

On the installed build, dragging the wheel changed Memory 1 from its original RGB word 0x1A55B2 to 0x38B225; SDK readback confirmed Memory 2 and the motherboard retained their original colours. The original colours, modes and selected devices were restored and compared against their saved snapshot. Sidebar expansion/collapse was checked in the running app.

AmbientLite readback confirmed live brightness 50%, a live switch to Static and restoration to Screen sync at 100%, with the strip running throughout. No Apply command was clicked. The awake Viper V3 Pro confirmed automatic 1000 → 2000 → 1000 Hz polling through separate readback; its 800/800 DPI and three-minute sleep timer were retained. Numeric field commits are covered by isolated tests; no physical DPI/sleep changes or full Windows reboot were performed for this update.

The independent review checked queue isolation and Quit draining. Quit disables new main-window edits, hides quick controls, cancels delayed restoration, drains committed queues and persists successful RGB state before releasing access. No new UAC prompt, service, driver, capture pipeline or cooling control was added.


## UX audit — 0.11.1

Reviewed the running dashboard, CPU details, System specs and device lighting at the user's current window size. Corrected misleading “Updating” feedback when no valid command can be queued. Invalid hex input now removes older unsent edits for the currently selected zones while preserving captured edits for other zones; an in-flight hardware command cannot be recalled. Regression checks verify pending-edit cancellation, target isolation and validation messages, without hardware writes. Preferences displays the assembly version to identify the installed build. Current compact/wide fixtures and the full package checks remain required.

Remaining UX priorities: saved-colour previews and a mixed-selection indication; clearer sensor/helper connection status and recovery actions; preset rename/delete management; and graph time/scale labels. These are recommendations, not shipped features in this audit.


## Device-lighting layout repair and motherboard recovery — 0.11.2

The expanded sidebar reduced content width below the lighting page's stacking breakpoint. This produced a full-width device list above the colour controls, nested scrolling and clipped controls. The lighting page now retains its original two-column arrangement at every supported width: devices at left, colour/presets at right. Each column scrolls within the page height. The colour wheel scales down only in the narrowest layouts. Live controls remain enabled and Apply remains hidden.

A dedicated offscreen test uses four populated device cards and five motherboard zones at 720, 960, 1014 and 1240 pixels, with both sidebar states. It checks column placement, bounded hex input, independent scrolling at minimum size and no lighting writes/settings changes. The full package now has nineteen test suites.

After the reported reboot, a direct SDK probe showed an unnamed controller with version “1” and zero zones in place of the motherboard. Windows still reported AURA LED Controller (0B05:18F3) as present and healthy. Restarting the existing OpenRGB service with the user's Windows elevation restored ROG Maximus Z690 Hero, firmware AULA3-6K75-0309, with five zones. No device allowlist, firmware, RGB header size or cooling setting was changed. This establishes recovery from an incomplete backend detection session; the exact startup failure is not proven, and a subsequent full Windows reboot has not yet been tested.

Unnamed/empty backend inventory and missing saved zones now produce availability diagnostics instead of silently treating the detected subset as a complete setup. Saved per-zone colours remain preserved for missing devices. EmberRGB does not silently request elevation or restart system services at startup.


## Manual updates — 0.12.0

All twenty package test suites pass. Update checks cover JSON round trips, required files, host/protocol requirements, SHA-256 checks, zip traversal/ADS/reserved paths, extracted file hashes and executable version, staged tampering, preservation of settings outside the install folder, and rollback after a locked replacement target. Update installation uses a separate bounded helper and a readiness handshake before the main app quits. No update check runs from startup or an idle timer.

The live GitHub feed was queried using the existing CLI sign-in; no tokens were extracted or stored. Older standalone AmbientLite releases without the companion manifest are correctly skipped. The private 0.12.0 preview release feed and authenticated package download were verified against the published assets. The ordinary RGB/ambient/mouse flows and layout tests remain part of the full package checks. Capture and colour-processing code were not changed by this update feature.


The published package was downloaded, staged and checksum-verified, then installed over 0.11.2 using the new helper readiness handshake and a normal Quit. This bootstrap exercised the helper directly because 0.11.2 did not yet contain the update UI. The helper restarted installed EmberRGB 0.12.0 without elevation; every installed payload hash matched its release manifest. Startup logs confirmed all eight saved lighting targets restored with no error and AmbientLite reconnected. The bundled AmbientLite 0.4.0 executable remained identical to the pinned companion. In installed Preferences, clicking Check for updates completed and reported both installed versions with no newer compatible published updates. No full Windows reboot was performed for this verification.


## Everyday tray quick access — 0.12.2

Implemented the selected Everyday concept as a native 374-DIP popup: compact branded header, five circular curated colours per lighting section, saved device presets always visible in a bounded area, equal-width Screen sync/Static controls, ambient playback, mouse battery and one six-rate polling dropdown. No brightness slider or Apply button was introduced. Device colours retain the existing selection; saved presets retain their documented saved-device behaviour. The device power action is explicitly labelled Turn off selected devices; choosing a colour turns them on again.

All twenty packaged test suites pass. Tray checks cover hidden construction/name registration, visible integrated presets, compact width/height, no sliders, brightness preservation, ambient option isolation, mouse battery, rate selection synchronization and busy/disconnect disabling. An offscreen rendering and the installed popup were visually inspected. Installed 0.12.2 restored all eight lighting targets and reconnected AmbientLite; live quick controls showed the actual battery and polling rate. No extra polling loop, service or companion capture change was added. Desktop automation could not reliably target the popup's dropdown for an interactive selection check, so physical selection/navigation through that dropdown remains to be verified. Existing mouse write/readback tests pass; no physical mouse or lighting settings were changed during this UI check.


## Lantern identity — 0.12.3

Replaced the letter badge with the selected Lantern symbol in the executable/window icon, dedicated transparent tray icon, main header and quick-access header. Editable SVG masters and light/coral/monochrome variants are included in the repository, with deterministic PNG/ICO exports and a serif wordmark. A compact optical variant widens gaps at 16–24 pixels. WPF reuses one frozen vector DrawingImage; tray artwork is embedded and selected at the Windows small-icon size. No polling or external graphics dependency was added.

All twenty package test suites pass. Inspected large artwork, the 16-pixel transparent export, Windows icon and rendered quick access. Installed 0.12.3 opened with the new header; startup restored all eight lighting targets and reconnected AmbientLite. No hardware settings or capture processing changed. Windows Search may retain a previously cached shortcut icon until its normal icon refresh.


## Editorial sidebar and line icons — 0.12.4

Applied the approved sidebar only, preserving the existing charcoal/coral palette and all main-page controls. Expanded navigation groups Your computer (Monitoring, System specs) and Make it yours (Device lighting, Ambient lighting, Mouse). Preferences stays anchored below. The expanded active page has a small coral dot; the compact rail uses a subtle selected background. Existing expansion preference, keyboard focus indication and tooltips are retained. The expanded rail is 196 DIPs; the compact rail remains 60. The main navigation can scroll at short window heights while Preferences remains accessible.

Six original vector icons share line weight and alignment. Device lighting uses the approved bulb; Ambient lighting uses a monitor with a distinct U-shaped strip and no glow. Rendering is native WPF with frozen geometry/pen resources and no additional timer, runtime or hardware polling. No ambient illustration, page heading typography or settings panel was added from the mockup.

All twenty packaged suites pass. Existing layout coverage now checks the active-dot/compact contracts, icon identity, hit targets and Preferences bounds at 720 x 480 with both rail states. Populated device-lighting layout checks pass at all existing sizes. Offscreen expanded ambient rendering and installed compact/expanded navigation were inspected. Installed 0.12.4 restored all eight saved lighting targets and reconnected AmbientLite. Main-page functions, warmth preference, mouse settings and hardware protocols were not changed.


## Smaller sidebar icons and selected accent — 0.12.5

Reduced the icon boxes from 24 to 20 DIPs while retaining 40-DIP button hit targets. The current tab's vector strokes use the existing coral accent, including the ambient strip; inactive icons and strip are neutral. Selection still follows the shared Navigation method for main pages and inline monitoring details. No blur, animation, additional timer or hardware change is introduced. Existing minimum-window, expanded/compact and indicator checks remain in the package suite, with a check that only the current tab's icon is active.
