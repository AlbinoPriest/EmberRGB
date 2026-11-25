# EmberRGB 0.14.1-rc.1

The feature branch is `feature/bundled-hardware`. At the start of the work, `origin/main` resolved to `54084df688a3a5f13abc64b347c1efceaac3d0f4`, the previously merged baseline. Hardware observations in the older verification notes predate this candidate. See the [0.14.0 validation record](https://github.com/AlbinoPriest/ember-rgb/blob/feature/bundled-hardware/validation/windows-0.14.md) for the previous build and paired resource measurements.

## Release notes

- Setup installs a single per-user Windows package. Monitoring opens first, shares a cached inventory with System Specs, and identifies CPU, GPU, RAM and verified volume-to-disk associations using Windows APIs. The GPU card uses adapter-specific load. Unavailable metrics display a gap.
- Pick a metric for each of the two bars below CPU and GPU. Automatic mode favors PSU power and coolant when those sensors report data, and uses available laptop metrics otherwise. The two choices are saved independently.
- GPU telemetry can come from AMD, NVIDIA or Windows display drivers. CPU clock can fall back to the value Windows reports. The GA402RK has an ASUS firmware sensor path. Available readings depend on the installed driver and the device. [Monitoring](MONITORING.md)
- Device lighting discovers local controllers through OpenRGB. Controllers with a supported direct RGB path can accept static colour and Off. The Mouse page lists the pointing devices Windows reports and offers system-wide pointer speed. Model-specific onboard controls remain available for the verified Viper receiver.
- Top apps can enable per-app upload and download from the dashboard. Windows approval is part of the one-time collector setup. Home Assistant, RustDesk and device-specific driver setup are optional. The release candidate is unsigned.

## What can run without a vendor app

| Workflow | Available immediately | Additional setup or remaining dependency |
| --- | --- | --- |
| CAM dashboard | Windows inventory, CPU activity, memory use, disk capacity, available network and GPU counters | Temperature, cooling, power and sensor coverage vary. Keep existing fan and pump management. |
| Synapse | Device discovery, Windows pointer speed and battery where the device reports it to Windows. Verified Viper V3 Pro wireless onboard controls. | DPI, polling and onboard profiles vary by model. |
| SignalRGB | Verified VIA keyboard with compatible firmware | Board and DIMM lighting use OpenRGB. RGB RAM can require a signed PawnIO installation. |
| AmbientLite | The backend ships inside the installer | The companion still runs for strip output. Choose the capture screen and strip layout before enabling screen sync. |
| HWiNFO | Core Monitoring and supported AMD, NVIDIA and Windows driver readings work independently | Retain a working HWiNFO feed for deep metrics until the exact sensors have passed side-by-side checks. |
| Integrations | Existing Scenes, theme, display profiles, HDR and tray controls | Broker, RustDesk service and per-app traffic are opt-in. External phone, wake and remote connectivity require their own setup. |

The [compatibility matrix](RC-HARDWARE.md) records the verified controller, revision and transport. The [process inventory and measurement protocol](RC-RESOURCES.md) accounts for helper processes, services and driver costs. No vendor stack has been removed from a real PC in this work.

## Physical acceptance still required

1. Record the board, firmware, DIMMs, mouse transport/revision, GPU set, driver versions, monitor IDs and existing startup configuration on an authorized test machine. Match watts, RPM, degrees and clock domains to an independent sensor source. Compare water inlet, PSU output, CPU header fan, GPU hotspot, graphics clock, memory clock, regular core clocks and effective clocks at idle and load. Record unavailable readings and real zeroes.
2. Verify multi-GPU load attribution against Windows' per-adapter counters. Repeat with integrated and discrete adapters, and with two adapters of the same model. Check dedicated and shared memory, mixed RAM speeds, multi-extent volumes and changed devices after sleep.
3. Follow the [hardware matrix's physical checklist](RC-HARDWARE.md) for separate service and desktop startup, ASUS header lengths and reboot restoration, Viper sleep/reconnect and live ambient screen changes. Record the visible strip colour, device readback and exact setup used. Exercise decline of optional hardware elevation and retry.
4. Run the matched full-stack workloads, including static colour, live screen sync, any retained vendor apps and optional helpers. Record true cold boot separately from warm filesystem launches. Approve vendor app retirement per workflow only after its controls and resource cost are verified on the target hardware.
