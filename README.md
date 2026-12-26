<p align="center"><img src="assets/brand/lantern-app-128.png" width="64" alt=""></p>
<h1 align="center">EmberRGB</h1>
<p align="center">Hardware monitoring, RGB lighting and device controls in one native Windows app.</p>
<p align="center">
  <a href="https://github.com/AlbinoPriest/EmberRGB/releases/latest"><strong>Download for Windows x64</strong></a> ·
  <a href="docs/COMPATIBILITY.md">Hardware support</a> ·
  <a href="docs/ARCHITECTURE.md">Architecture</a> ·
  <a href="#build-and-test">Build and test</a>
</p>

![EmberRGB monitoring dashboard with CPU and GPU readings, storage, network traffic and per-app usage](assets/brand/monitoring.png)
<p align="center"><sub>Monitoring · Native WPF interface with sample readings</sub></p>

## One place to check your PC

Open a temperature graph to inspect a spike, see which app is using the GPU, then switch the lighting back to your evening preset from the tray. Core features work locally without an account.

| Area | What you can do |
| --- | --- |
| Monitoring | Choose dashboard sensors, inspect historical samples and sort running apps by resource use. |
| Lighting | Adjust colours and brightness live across selected devices or individual zones. Save combinations as presets. |
| Ambient | Match a monitor strip to the screen through [AmbientLite](docs/AMBIENT-INTEGRATION.md), or switch to a static colour. |
| Mouse | Adjust Windows pointer speed and check available battery readings. On a supported Viper V3 Pro, change DPI and polling rate. |

[Display profiles](docs/DISPLAYS.md) and [Home Assistant integration](docs/HOME-ASSISTANT.md) are optional. Live display switching and remote power actions still need wider hardware testing.

## Install

1. On Windows 10 or 11 x64 with .NET Framework 4.8, download **EmberRGB-0.15.0-Setup.exe** from [the release](https://github.com/AlbinoPriest/EmberRGB/releases/tag/v0.15.0). Use Setup for manual upgrades too. The 0.15.0 in-app update check still targets the original development repository.
2. Quit any running copy before upgrading. Setup preserves your preferences and scenes. The installer is unsigned. Check its SHA-256 against the release checksums before running it.
3. Approve Windows hardware setup for the sensor helper, signed PawnIO driver and OpenRGB backend. Setup may download the Microsoft Visual C++ runtime if missing.
4. Open **Monitoring** and choose the readings you want. In **Device lighting**, select the devices you want EmberRGB to manage. Use one lighting controller per device.

Windows supplies basic readings. The bundled LibreHardwareMonitor library and GPU drivers expose additional sensors on supported hardware. Board-specific readings can require vendor software, including ASUS Com Service for coolant and fan readings on the tested Z690 Hero. This release reports RPM and leaves fan and pump control to your existing controller.

## Engineering notes

- **Sensor identity.** A GPU name can describe two installed cards. [Sensor selection](src/NvidiaSensorSource.cs) checks adapter identity before attributing readings. The [native driver fixture](tests/NvidiaDriverFixture.cpp) exercises this without a physical GPU.
- **Device ownership.** The lighting layer uses the OpenRGB SDK and a dedicated VIA path for compatible keyboards. It skips direct keyboard access when the SDK already owns the device. [Protocol boundaries](docs/ARCHITECTURE.md)
- **Resource accounting.** The [measurement notes](docs/RESOURCES.md) distinguish private memory from working set. Include the active helpers, OpenRGB and AmbientLite when comparing configurations.

## Build and test

Run Windows PowerShell from the repository root on x64 Windows with .NET Framework 4.8.

```powershell
.\build.ps1
.\bin\EmberRGB.exe
```

For a release build, run `.\Package.ps1` with Git, Python 3 and WiX 3.14 available. It builds the pinned companion, runs regression checks and validates the installer payload. The [Windows workflow](.github/workflows/release.yml) also checks native telemetry layouts and exercises simulated NVIDIA drivers. Hardware tests are separate. See [device verification](docs/VERIFICATION.md) for the machines and devices tested.

[Earlier releases and validation records](docs/archive/README.md)

## License

[GPL-2.0-or-later](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.md)
