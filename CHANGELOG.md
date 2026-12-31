# Changelog

## 0.20 (unreleased)

- Reuse the Quick Panel swatch style and build saved scene artwork once on first open.
- Defer the main window and its pages on launch-to-tray. The Quick Panel can open before the main window.
- Clear the previous pointer's battery when devices change. Keep a measured 0% distinct from a missing reading.
- Clear stale display controls after a failed scan and check HDR, screen identity and saved mode availability before enabling display actions.
- Scenes report applied, failed and unavailable targets. Working devices keep their changes when another target is missing or fails. Run the scene again after reconnecting to include returning devices.
- Wrap long lighting zone names beside Rename. Disable empty display pickers and show the full display name on hover. Display confirmation focuses Revert and accepts Escape there.
- Start keyboard focus on the first section when editing a Quick Panel so the focused control stays visible on short screens.
- Show a dash for Quick Panel brightness when no lighting device is connected or selected. Selected devices still distinguish 0% from Off.
- Refine Halo, Folio and Trace in the Quick Panel. Halo pairs the desk illustration with compact controls, Folio features landscape scene tiles and serif headings, and Trace pairs a dedicated scene column with a control column on wider displays.
- The dashboard and Quick Panel keep independent design choices. Each Quick Panel design keeps its own section visibility and order.
- Escape dismisses an open Quick Panel dropdown before closing the panel. Disabled sliders use the same subdued appearance as other disabled controls.
- Arrange Monitoring cards and choose Automatic, Compact or Comfortable density independently for Halo, Folio and Trace. Saved layouts reload with their design and can be restored to defaults.

## 0.19.5 (unreleased)

- Reworked the tray as a compact Quick Panel with an explicit Run action for scenes, device presets, ambient modes, mouse battery and polling, and display controls.
- Show supported Windows and Logitech mouse battery readings in the tray. Reuse Corsair USB device discovery between power samples while preserving the per-sample ownership checks.
- Show the connected Wi-Fi band in Monitoring and signal quality in Network Details when Windows reports them. Multi-link connections can show more than one band.

## 0.19.4 (unreleased)

- Automatic dashboard slots choose supplemental readings such as battery charge and uptime without duplicating core dashboard rows or each other. Manual selections remain available.
- Use a storage gauge for a single volume and compact rows for multiple volumes.
- Hide sidebar headings and separators for empty groups. Show average measured core clock when the E-core row is unused.

## 0.19.3 (unreleased)

- Wait for a sensor sample collected against the finished Windows inventory before copying a hardware report.
- Include sample time, sensor values and their sources in reports. Move Sensor sources above the Windows inventory list.

## 0.19.2 (unreleased)

- Prefer bundled LibreHardwareMonitor for physical GPU readings on an unambiguously matched adapter. Keep vendor and Windows sources for gaps, VRAM and activity.
- Expose additional CPU and GPU readings in details, the hardware catalogue and the dashboard metric picker.
- Collect sensors activated during an update and avoid reopening other library groups during a temporary CPU helper outage.

## 0.19.1 (unreleased)

- Read independent X and Y DPI and higher polling rates on compatible Logitech HID++ mice, with a fallback to the original features.
- Explain missing Corsair PSU telemetry in Detected hardware and compatibility reports.

## 0.19.0 (unreleased)

- Open Detected hardware from Monitoring or Preferences to see live sensor sources, device-specific guidance, and a copyable compatibility report.
- Automatic dashboard metrics follow available sensors. Pinned readings preserve their selection through disconnects.
- Read Windows battery data for multiple pointers and discover Logitech HID++ mice and trackballs in additional receiver slots. Existing Viper controls remain available.

## 0.18.0 (unreleased)

- Show available Bluetooth and Logitech HID++ mouse battery readings in the title bar. Read DPI and report interval on compatible Logitech devices.
- Expand Corsair USB discovery to 15 RMi/HXi product IDs. Show supported temperatures, fan RPM and AC measurements in Power details and dashboard slots.
- See [peripheral coverage](docs/PERIPHERALS.md) for hardware checks and limitations.

## 0.17.0 (unreleased)

- Discover fan speeds on more desktop Nuvoton, ITE and Fintek controllers using the bundled sensor service. Reuse LibreHardwareMonitor's board mappings and show numbered channels for unrecognized layouts.
- Give cooling sensors custom display names in Preferences → Sensor settings. Assign a numbered channel to the CPU or GPU card without changing its hardware identity.
- Correct monitor address discovery after scanning logical devices. Reject incomplete fan metadata and retry after unsuccessful polls.

## 0.16.0

### Monitoring and devices

- Added a first-launch welcome card and **Hardware diagnostics** in Preferences. Review device inventory, sensor sources and missing readings without a second polling loop.
- The bundled helper reads supported board sensors directly. The optional ASUS compatibility setting is off by default. Refresh the sensor helper during upgrade.
- Lighting recovery groups USB events, pauses during suspend and retries managed connections with backoff.

### Updates

- Manual update checks use the public GitHub release feed without a GitHub account. The desktop app skips preview releases and avoids downloading manifests for older builds.
- Upgrading from 0.15.0 requires the [Windows installer](https://github.com/AlbinoPriest/EmberRGB/releases/latest). Quit EmberRGB first. Your existing preferences and scenes stay in your Windows profile.
- Setup retries interrupted installations without forcing an MSI recache for advertised features. The updater links to the selected release and removes abandoned downloads while preserving backups.

### Development

- Added an x64 Visual Studio solution alongside the PowerShell build and separated dashboard construction into smaller sections.
- Added Windows pull request checks and a release upgrade test against the published 0.15.0 installer.
- Added [paired resource measurement tools](benchmarks/README.md), [architecture diagrams](docs/ARCHITECTURE.md) and [hardware reporting guidance](CONTRIBUTING.md).

## [0.15.0](https://github.com/AlbinoPriest/EmberRGB/releases/tag/v0.15.0)

The first public Windows x64 release includes hardware monitoring, lighting, display profiles, mouse settings and optional Home Assistant integration. See the [compatibility matrix](docs/COMPATIBILITY.md) for device requirements and limitations.

[Earlier validation records](docs/archive/README.md)
