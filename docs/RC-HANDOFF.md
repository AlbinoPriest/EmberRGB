# EmberRGB 0.14.0-rc.1

The feature branch is `feature/bundled-hardware`. At the start of the work, `origin/main` resolved to `54084df688a3a5f13abc64b347c1efceaac3d0f4`, the previously merged baseline. Hardware observations in the older verification notes predate this candidate. The branch carries the [Windows validation record](https://github.com/AlbinoPriest/ember-rgb/blob/feature/bundled-hardware/validation/windows-0.14.md), including the exact build revision, installer link, resource measurements and open gates.

## Release notes

- Setup installs a single per-user Windows package. Monitoring opens first, shares a cached inventory with System Specs, and identifies CPU, GPU, RAM and verified volume-to-disk associations using Windows APIs. The GPU card uses adapter-specific load. Unavailable metrics display a gap.
- Supported NVIDIA drivers can supply GPU temperature, clocks and power in process. Water-in, PSU output, CPU fan, GPU hotspot and model-specific clocks still require a known-good sensor source. The source assessment, clock meanings and LibreHardwareMonitor pin are in [Monitoring](MONITORING.md).
- Device lighting discovers local controllers and reuses the supported OpenRGB SDK server. Verified wireless Viper controls use Windows HID. AmbientLite runs on demand on a new install and preserves the physical capture monitor through display changes.
- Settings, startup choices and existing controller profiles remain per user. Home Assistant, RustDesk, per-app traffic and device-specific driver setup are optional. The release candidate is unsigned.

## What can run without a vendor app

| Workflow | Available immediately | Additional setup or remaining dependency |
| --- | --- | --- |
| CAM dashboard | Windows inventory, CPU activity, memory use, disk capacity, available network and GPU counters | Temperature, cooling, power and sensor coverage vary. Keep existing fan and pump management. |
| Synapse | Allowlisted Viper V3 Pro wireless revision, supported HID controls and readback | Other mice and transports remain detection-only. |
| SignalRGB | Verified VIA keyboard with compatible firmware | Board and DIMM lighting use OpenRGB. RGB RAM can require a signed PawnIO installation. |
| AmbientLite | The backend ships inside the installer | The companion still runs for strip output. Choose the capture screen and strip layout before enabling screen sync. |
| HWiNFO | Core Monitoring and the supported NVIDIA driver readings work independently | Retain a working HWiNFO feed for deep metrics until the exact sensors have passed side-by-side checks. |
| Integrations | Existing Scenes, theme, display profiles, HDR and tray controls | Broker, RustDesk service and per-app traffic are opt-in. External phone, wake and remote connectivity require their own setup. |

The [compatibility matrix](RC-HARDWARE.md) records the verified controller, revision and transport. The [process inventory and measurement protocol](RC-RESOURCES.md) accounts for helper processes, services and driver costs. No vendor stack has been removed from a real PC in this work.

## Physical acceptance still required

1. Record the board, firmware, DIMMs, mouse transport/revision, GPU set, driver versions, monitor IDs and existing startup configuration on an authorized test machine. Match watts, RPM, degrees and clock domains to an independent sensor source. Compare water inlet, PSU output, CPU header fan, GPU hotspot, graphics clock, memory clock, regular core clocks and effective clocks at idle and load. Record unavailable readings and real zeroes.
2. Verify multi-GPU load attribution against Windows' per-adapter counters. Repeat with integrated and discrete adapters, and with two adapters of the same model. Check dedicated and shared memory, mixed RAM speeds, multi-extent volumes and changed devices after sleep.
3. Follow the [hardware matrix's physical checklist](RC-HARDWARE.md) for separate service and desktop startup, ASUS header lengths and reboot restoration, Viper sleep/reconnect and live ambient screen changes. Record the visible strip colour, device readback and exact setup used. Exercise decline of optional hardware elevation and retry.
4. Run the matched full-stack workloads, including static colour, live screen sync, any retained vendor apps and optional helpers. Record true cold boot separately from warm filesystem launches. Approve vendor app retirement per workflow only after its controls and resource cost are verified on the target hardware.
