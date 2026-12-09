<p align="center">
  <img src="assets/brand/readme-header.svg" alt="EmberRGB — Your PC, a little more together." width="1000" />
</p>

<p align="center">
  <strong>A native Windows home for monitoring, lighting and everyday PC controls.</strong><br />
  Charcoal surfaces. Warm typography. A little coral where it matters.
</p>

<p align="center">
  <a href="#getting-started">Get started</a> ·
  <a href="#what-it-does">Features</a> ·
  <a href="#tested-hardware">Hardware</a> ·
  <a href="#development">Development</a> ·
  <a href="https://github.com/AlbinoPriest/ember-rgb/releases">Releases</a>
</p>

<p align="center">
  <img alt="Platform: Windows x64" src="https://img.shields.io/badge/Windows-x64-292D33?style=flat-square&amp;labelColor=202328&amp;color=F39485" />
  <img alt="Runtime: .NET Framework 4.8" src="https://img.shields.io/badge/.NET_Framework-4.8-292D33?style=flat-square&amp;labelColor=202328&amp;color=F39485" />
  <a href="LICENSE"><img alt="License: GPL 2.0 or later" src="https://img.shields.io/badge/license-GPL--2.0--or--later-292D33?style=flat-square&amp;labelColor=202328&amp;color=F39485" /></a>
  <img alt="Status: preview" src="https://img.shields.io/badge/status-preview-292D33?style=flat-square&amp;labelColor=202328&amp;color=F39485" />
</p>

---

## Why EmberRGB?

Useful PC controls tend to live in separate tray apps. EmberRGB brings the ones used every day into a single, quiet interface: see how the PC is doing, set the lighting, adjust the mouse and get back to what you were doing.

Built with **WPF and .NET Framework**, it works locally without an account, telemetry or analytics. Core controls work offline. Hardware effects and static colours are used where supported; screen-reactive lighting reuses [AmbientLite](https://github.com/AlbinoPriest/ambientlite)'s existing capture engine.

This is an actively developed hardware preview. Support is based on the devices tested below, with limitations documented rather than hidden.

## What it does

| | Everyday controls |
| :--- | :--- |
| **Monitoring** | CPU/GPU load, temperatures and clocks; memory, network and storage; sortable top apps; detail pages with hoverable history. Optional PSU and coolant readings appear when verified sensors are available. |
| **System specs** | A cached Windows inventory shared with the Monitoring cards, with device and memory details. |
| **Device lighting** | Device and zone selection, a colour wheel, hex colours, curated swatches, brightness and saved presets. Edits update the selected devices live, so different devices can keep different colours. |
| **Ambient lighting** | Screen sync or static colour, live brightness, smoothing, refresh rate and warmth. One capture pipeline, controlled from EmberRGB. |
| **Mouse** | Windows-reported mice and touchpads, current-user pointer speed, and available Bluetooth battery levels. The verified Viper V3 Pro wireless adapter also exposes DPI, polling, sleep and onboard readouts. |
| **Quick access** | Tray controls for lighting, presets, ambient modes and mouse polling. Closing the main window leaves the tray available. |

The sidebar can collapse, the window can shrink to **720 × 480**, and details stay inside the main window. Startup and lighting restoration are optional. Preferences also includes a manual update check for EmberRGB and compatible AmbientLite companions.

Display profiles/HDR and optional Home Assistant power/RustDesk controls are also being developed and validated. Availability depends on the build; live display switching and full power/remote-access lifecycle testing remain release acceptance items.

## Getting started

### Install

Open **EmberRGB-0.14.5-rc.1-Setup.exe** on 64-bit Windows 10 or 11 with .NET Framework 4.8. Setup installs the app and AmbientLite for your Windows account. Approve Windows hardware setup to provision the bundled sensor helper, signed PawnIO installer and OpenRGB backend. Setup opens Monitoring when it finishes. If the Microsoft Visual C++ runtime is missing and the installer does not carry it, setup retrieves the pinned signed runtime from Microsoft. The Start menu shortcut and Apps & features entry belong to your account. Enable **Start with Windows** in Preferences if wanted.

When upgrading, quit the installed app and its bundled companion if setup reports they are in use. Setup keeps existing preferences, Scenes, profiles and startup choices. Normal uninstall offers to keep your settings. See the [candidate handoff](docs/RC-HANDOFF.md) for validation and remaining acceptance checks.

### Connect the features you use

| Feature | Dependency / setup |
| :--- | :--- |
| **Device lighting** | Setup provisions the bundled OpenRGB backend. EmberRGB starts it when needed and connects on the local machine. Existing compatible OpenRGB installations can still be used. Writable devices and effects depend on controller support. |
| **RGB RAM access** | Setup installs the signed PawnIO driver when it is missing. Driver installation requires Windows approval. |
| **Keyboard** | The tested GMMK Pro uses its existing compatible VIA RGB Matrix firmware. Release VIA's configurator while EmberRGB owns the lighting interface. |
| **Ambient strip** | Open Ambient lighting to connect the bundled companion and choose a physical monitor and strip layout. New profiles start the companion on demand. Upgrades keep saved launch choices. |
| **Hardware sensors** | Windows supplies inventory and basic activity. The bundled LibreHardwareMonitor library and helper discover supported Intel and AMD CPU sensors. GPU telemetry uses supported Windows and vendor-driver interfaces. Board coverage varies by firmware. The current Z690 Hero coolant and tachometer fallback still uses ASUS Com Service. |
| **Per-app network traffic** | Optional one-time helper setup in Preferences. It then runs on demand without repeated elevation prompts. See [app traffic setup](docs/APP-NETWORK.md). |
| **Razer mouse** | Uses the existing Windows HID interface. No separate mouse driver, input hook or Synapse SDK is added. |

Use one configuration app per controller at a time. EmberRGB keeps lighting separate from fan, pump and thermal control.

## Tested hardware

These results describe the test PC, rather than a general compatibility list.

| Device | Support / limitation |
| :--- | :--- |
| **Glorious GMMK Pro ISO** | Static colour, brightness and Off through verified VIA protocol 11. Keys and side lights share one global zone. Runtime lighting only; no flashing, keymap or EEPROM writes. Exact PCB revision and firmware build remain unidentified. |
| **ASUS ROG Maximus Z690 Hero** | Polymo and connected ARGB lighting, including the GPU waterblock, through OpenRGB. Static motherboard colours use a one-shot Direct frame. Physical header names still need individual mapping. |
| **G.Skill F5-6400J3239G16G DDR5** | Both modules detected and static colour visually verified after PawnIO setup. |
| **Razer Viper V3 Pro, wireless** | Battery/charging, current DPI, polling and sleep controls. DPI stages and low-battery threshold are read-only. Power-cycle persistence and long-duration behavior need further verification. |
| **Robobloq monitor strip** | Owned by AmbientLite for screen sync and static lighting; excluded from the OpenRGB lighting writer. |
| **ASUS ROG Strix RTX 4080 onboard RGB** | The original LEDs are disconnected on the test PC. A newly eligible OpenRGB controller starts unselected. |
| **ASUS PG34WCDN Aura** | The direct-HID path remains a research prototype. SDK availability depends on what OpenRGB reports. |
| **Stream Deck MK.2** | Detected on the test PC. Generic SDK colour control depends on a compatible writable mode and explicit selection. |

See [device verification](docs/VERIFICATION.md), [mouse details](docs/MOUSE.md) and [live controls](docs/LIVE-CONTROLS.md).

## Resource use, measured

EmberRGB aims to keep background work small. Its total cost includes the backends that make its features work: **AmbientLite, OpenRGB and active EmberRGB helpers**, alongside the desktop app.

The recorded comparisons separate working set, private resident memory and committed memory. Results vary with the build and enabled features; they do not establish a gaming/FPS benefit or a universal RAM saving.

- [Resource observations and measurement conditions](docs/RESOURCES.md)
- [Monitoring data sources and sampling behavior](docs/MONITORING.md)
- [How process metrics are defined](docs/PROCESS-DETAILS.md)

## Development

**Windows x64 · .NET Framework 4.8 · native WPF**

The build uses the framework compiler and WPF libraries already available on the test PC, without NuGet packages.

```powershell
.\build.ps1
.\bin\ProtocolTests.exe
.\bin\ViaTests.exe
.\bin\MouseTests.exe
```

`Build-Companion.ps1` selects the pinned AmbientLite source. `Package.ps1` builds and validates the complete package. Hardware probes are separate from the unit checks; mutation flags should only be used deliberately with competing controller access released.

| Read more | |
| :--- | :--- |
| [Architecture](docs/ARCHITECTURE.md) | Backend choices, packaging and protocol boundaries |
| [AmbientLite integration](docs/AMBIENT-INTEGRATION.md) | Local control, ownership and compatibility |
| [Monitoring details](docs/MONITORING-DETAILS.md) | Sensor definitions and history views |
| [Interface system](docs/DESIGN-SYSTEM.md) | Typography, spacing and shared controls |
| [Updates](docs/UPDATES.md) | Package checks and release publishing |

## License & acknowledgements

**GPL-2.0-or-later.** See [LICENSE](LICENSE) and [third-party notices](THIRD-PARTY-NOTICES.md).

[OpenRGB](https://openrgb.org/) provides the RGB SDK backend; adapted protocol/research code retains its required notices. The Windows setup carries OpenRGB and the official signed PawnIO installer. Third-party terms are listed in [the notices](THIRD-PARTY-NOTICES.md). [AmbientLite](https://github.com/AlbinoPriest/ambientlite) remains an independently usable app and repository, with its MIT notices included in the companion package.

The visual language follows [AmbientLite](https://github.com/AlbinoPriest/ambientlite) and [SwooshDrop](https://github.com/AlbinoPriest/swooshdrop).