<p align="center"><img src="assets/brand/lantern-app-128.png" width="64" alt=""></p>
<h1 align="center">EmberRGB</h1>
<p align="center">Hardware monitoring, RGB lighting and device controls in one native Windows app.</p>
<p align="center">
  <a href="https://github.com/AlbinoPriest/EmberRGB/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/AlbinoPriest/EmberRGB?color=eb997e&amp;label=stable"></a>
  <a href="https://github.com/AlbinoPriest/EmberRGB/actions/workflows/release.yml"><img alt="Windows build and tests" src="https://github.com/AlbinoPriest/EmberRGB/actions/workflows/release.yml/badge.svg?branch=main"></a>
  <a href="LICENSE"><img alt="GPL-2.0-or-later" src="https://img.shields.io/badge/license-GPL--2.0%2B-656a78"></a>
</p>
<p align="center">
  <a href="https://github.com/AlbinoPriest/EmberRGB/releases/download/v0.19.5/EmberRGB-0.19.5-Setup.exe"><strong>Download 0.19.5 for Windows x64</strong></a> ·
  <a href="https://albinopriest.github.io/EmberRGB/">▶ Try the interactive demo</a> ·
  <a href="docs/COMPATIBILITY.md">Hardware support</a> ·
  <a href="docs/ARCHITECTURE.md">Architecture</a> ·
  <a href="#build-and-test">Build and test</a>
</p>

<a href="https://albinopriest.github.io/EmberRGB/">
  <picture>
    <source media="(prefers-reduced-motion: reduce)" srcset="assets/brand/monitoring.png">
    <img src="assets/demo/dashboard.gif" width="100%" alt="Open the interactive EmberRGB demo. CPU and GPU load rise together when the simulated workload changes from desktop to gaming.">
  </picture>
</a>
<p align="center"><sub>Simulated readings · Click the dashboard to try it in your browser. No installation or hardware access required.</sub></p>

## What’s new in 0.19.5

- **Quick Panel** puts lighting, scenes, mouse battery and display controls in the system tray.
- **Adaptive Monitoring** uses available readings to fill the dashboard, gives a single drive a storage gauge and shows the Wi-Fi band when Windows reports it.
- **Better hardware visibility** adds a copyable hardware report, more LibreHardwareMonitor readings and broader support for Logitech mouse telemetry and Corsair USB PSUs.

[Full release notes](https://github.com/AlbinoPriest/EmberRGB/releases/tag/v0.19.5)

## Why I built EmberRGB

I got tired of running five different applications in the background just to manage one PC. Each had its own interface, background services, update cycle and resource overhead.

EmberRGB started as a personal project to bring everyday hardware monitoring, RGB lighting and peripheral management together in a single, lightweight application.

The goal is simple. **One application, fewer background processes, more control over your hardware.**

## Explore the app

Open a preview below or [try a gaming workload](https://albinopriest.github.io/EmberRGB/#gaming) in the interactive demo. All previews use simulated data.

<details>
<summary><strong>Hardware monitoring</strong></summary>

Inspect a CPU load spike alongside temperature, clocks, fan speed and power. [Try it in the demo](https://albinopriest.github.io/EmberRGB/#gaming)

![Inspect a CPU load spike alongside temperature, clocks, fan speed and power.](assets/demo/history.gif)

</details>

<details>
<summary><strong>Device lighting</strong></summary>

Drag around the colour wheel to change the memory and motherboard lighting while the keyboard keeps its colour. [Try it in the demo](https://albinopriest.github.io/EmberRGB/#lighting)

![Drag around the colour wheel to change the memory and motherboard lighting while the keyboard keeps its colour.](assets/demo/lighting.gif)

</details>

<details>
<summary><strong>Ambient lighting</strong></summary>

Watch the light behind the monitor follow the colours on screen. [Try it in the demo](https://albinopriest.github.io/EmberRGB/#ambient)

![Watch the light behind the monitor follow the colours on screen.](assets/demo/ambient.gif)

</details>

<details>
<summary><strong>Mouse controls</strong></summary>

Adjust sensitivity and polling rate on a simulated Viper V3 Pro. [Try it in the demo](https://albinopriest.github.io/EmberRGB/#mouse)

![Adjust sensitivity and polling rate on a simulated Viper V3 Pro.](assets/demo/mouse.gif)

</details>

<details>
<summary><strong>Personalization</strong></summary>

See the same dashboard in Original, Copper Clay, Juniper, Glacier, Mulberry and Honeycomb. [Try it in the demo](https://albinopriest.github.io/EmberRGB/#preferences)

![See the same dashboard in Original, Copper Clay, Juniper, Glacier, Mulberry and Honeycomb.](assets/demo/themes.gif)

</details>

## Lightweight by design

EmberRGB uses native Windows components and samples hardware on demand. I measured the desktop app alongside the processes that support it.

| Average CPU usage | Private resident memory | Native Windows |
| :---: | :---: | :---: |
| **~0.26%** | **73–82 MiB** | **C# / WPF** |

**Test system** · Intel Core i7-13700K · RTX 4080 · 32 GB DDR5 · Windows 11 · EmberRGB 0.14.5

[Matched Windows trials](docs/PERFORMANCE.md#matched-windows-trials) · [Reproduce a five-minute measurement](benchmarks/README.md)

<details>
<summary><strong>How does it compare?</strong> Published figures from other setups</summary>

These applications cover features I wanted to bring together. The figures come from different machines and workloads, so they can’t be added up to estimate savings.

| Application | Reported memory | Function |
| :--- | ---: | :--- |
| [SignalRGB](https://www.reddit.com/r/SignalRGB/comments/1xp4hhy/signalrgb_2586_megathread_lcd_control_macro/) | ~400 MB to 1.5 GB | RGB lighting |
| [Razer Synapse 4](https://www.reddit.com/r/razer/comments/1x0qzcj/another_razerappengine_ram_wth_800mb/) | ~820 MB | Peripheral management |
| [Armoury Crate](https://www.reddit.com/r/Asustuf/comments/1gmih5c/finally_solved_high_ram_usage_blame_armoury_crate/) | ~500 MB | Hardware management |
| [SyncLight](https://github.com/KaeTahr/ledsync) | ~400 MB | Ambient lighting |
| [NZXT CAM](https://www.reddit.com/r/NZXT/comments/1mayz9f/) | 300–468 MB | Hardware monitoring |
| [TeamViewer](https://www.anyviewer.com/best/ad-alternative.html) | 280–350 MB | Remote access |
| [HASS.Agent](docs/PERFORMANCE.md) | ~80 MiB | Home Assistant integration |
| [HWiNFO](docs/FULL-STACK-COMPARISON.md) | ~38 MiB | Hardware telemetry |
| **EmberRGB** | **73–82 MiB** | **Integrated desktop controls** |

> [!NOTE]
> EmberRGB measurements include the application and its active supporting processes, including ambient lighting, RGB control, network monitoring and Home Assistant integration.
>
> Third-party figures come from published measurements and community reports. Hardware, settings and memory metrics vary. These figures provide context and do not constitute a controlled benchmark.

</details>

## Features

Open a temperature graph to inspect a spike, see which app is using the GPU, then switch the lighting back to your evening preset from the tray. Core features work locally without an account.

| Area | What you can do |
| --- | --- |
| Monitoring | Choose dashboard sensors, inspect historical samples and sort running apps by resource use. |
| Lighting | Adjust colours and brightness live across selected devices or individual zones. Save combinations as presets. |
| Ambient | Match a monitor strip to the screen through [AmbientLite](docs/AMBIENT-INTEGRATION.md), or switch to a static colour. |
| Mouse | Adjust Windows pointer speed and check available battery readings. See [mouse and PSU coverage](docs/PERIPHERALS.md). On a supported Viper V3 Pro, change DPI and polling rate. |

[Display profiles](docs/DISPLAYS.md) and [Home Assistant integration](docs/HOME-ASSISTANT.md) are optional. Live display switching and remote power actions still need wider hardware testing.

## Install

1. Download [EmberRGB 0.19.5 Setup](https://github.com/AlbinoPriest/EmberRGB/releases/download/v0.19.5/EmberRGB-0.19.5-Setup.exe) for Windows 10 or 11 x64 with .NET Framework 4.8. [How updates work](docs/UPDATES.md)
2. Quit any running copy before upgrading. Setup preserves your preferences and scenes. The installer is unsigned. Check its SHA-256 against the release checksums before running it.
3. Setup includes AmbientLite, LibreHardwareMonitor and the hardware setup files for OpenRGB and the signed PawnIO driver. Approve the hardware setup prompt to enable those components. Setup may download the Microsoft Visual C++ runtime if missing.
4. Open **Detected hardware** from the welcome card or Preferences to check devices and sensor sources. Choose your dashboard readings in **Monitoring**. In **Device lighting**, select the devices you want EmberRGB to manage. Use one lighting controller per device.

Available sensors and lighting controls depend on your hardware. EmberRGB reports fan speeds and leaves fan and pump control to your existing controller.

## Engineering notes

[Architecture and data flow](docs/ARCHITECTURE.md) · [Tested hardware](docs/COMPATIBILITY.md#tested-hardware) · [Verification guide](docs/VERIFICATION.md)

- **Sensor identity.** A GPU name can describe two installed cards. [Sensor selection](src/NvidiaSensorSource.cs) checks adapter identity before attributing readings. The [native driver fixture](tests/NvidiaDriverFixture.cpp) exercises this without a physical GPU.
- **Device ownership.** The lighting layer uses the OpenRGB SDK and a dedicated VIA path for compatible keyboards. It skips direct keyboard access when the SDK already owns the device. [Protocol boundaries](docs/ARCHITECTURE.md)
- **Resource accounting.** The [measurement notes](docs/RESOURCES.md) distinguish private memory from working set. Include the active helpers, OpenRGB and AmbientLite when comparing configurations.

## Build and test

Open [EmberRGB.sln](EmberRGB.sln) in Visual Studio 2022 with the .NET desktop development workload and the .NET Framework 4.8 targeting pack. See the [developer guide](docs/DEVELOPMENT.md) for staging dependencies.

For the command-line build, run Windows PowerShell from the repository root on x64 Windows with .NET Framework 4.8.

```powershell
.\build.ps1
.\bin\EmberRGB.exe
```

For a release build, run `.\Package.ps1` with Git, Python 3 and WiX 3.14 available. It builds the pinned companion, runs regression checks and validates the installer payload. The [Windows workflow](.github/workflows/release.yml) also checks native telemetry layouts and exercises simulated NVIDIA drivers. Hardware tests are separate. See [device verification](docs/VERIFICATION.md) for the machines and devices tested.

[Changelog](CHANGELOG.md) · [Contributing](CONTRIBUTING.md) · [Earlier validation records](docs/archive/README.md)

## License

[GPL-2.0-or-later](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.md)
