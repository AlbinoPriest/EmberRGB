# Monitoring dashboard

Monitoring is EmberRGB's landing page. System specs, Device lighting, Ambient lighting, Mouse and Preferences remain in the sidebar. The cards follow the useful layout of CAM's monitoring page with EmberRGB's existing charcoal/coral style; no CAM assets or implementation are copied.

## Read-only data sources

- CPU load: Windows GetSystemTimes deltas across all logical processors. This is time-based utilization, which can differ from frequency-weighted Task Manager CPU utility.
- Physical memory: Windows GlobalMemoryStatusEx.
- Graphics load comes from Windows GPU Engine counters matched by adapter LUID, or a matched GPU core load from the optional HWiNFO feed. A Windows engine percentage and a vendor core-load percentage measure different activity. The detail view identifies the source.
- A compatible NVIDIA display driver can supply GPU die temperature, graphics-domain clock, memory-domain clock and device power through its system-installed NVML library. EmberRGB accepts successful per-field queries. A driver-dependent one-second average is possible for power. Rates are in MHz and power is in watts. Native NVML collection currently requires one NVIDIA GPU. Hybrid Windows adapter matching still requires unambiguous identity. This RC has fixture coverage and awaits physical validation.
- The optional existing HWiNFO64 shared-memory feed preserves the previous physical sensor mappings, including the fastest regular P-core (or fastest regular core), effective clock, motherboard CPU-header RPM, GPU hotspot, PSU DC output and ASUS EC water-in temperature. The active feed supplies the deep readings when present. Each source is read only on demand. The sampler backs off for 30 seconds following an unavailable source and single-sources each deep reading.
- The RTX 4080 uses a waterblock, so its onboard fan value is not treated as waterblock cooling speed. GPU cooling is initially unassigned. Sensor settings lets the user select a verified RPM source for either fan field, using stable sensor-instance/reading IDs. No cooling control commands exist in this module.
- Network: byte deltas summed across active Ethernet/Wi-Fi adapters, excluding descriptions containing virtual. VPN/bridged arrangements can require further validation; adapter resets/new interfaces warm up before rates are shown.
- Storage: used/total space on ready fixed volumes, refreshed every 30 seconds.
- Top apps/processes: native Windows PDH counters sampled every 3 seconds. CPU is normalized across all logical processors; RAM is private resident memory. GPU is the busiest engine, with matching engines combined when grouping an app. CPU warms up before appearing. Unavailable values remain blank. See [process and network details](PROCESS-DETAILS.md).

There is one background sampler at a time. Refresh defaults to one second, with 2/5-second choices. Sampling stops while the window is hidden/minimized or another sidebar page is open. There is no continuously animated gauge. RGB and mouse input/configuration are independent of monitoring.

## Provider selection and pinned library evaluation

The app normalizes deep sensor readings by physical device, metric, units and source before publishing a snapshot. A failed driver query drops that field for the current sample. The optional HWiNFO adapter validates signature, table bounds, finite values and producer timestamp. A sample older than 15 seconds is stale. Failed or inaccessible feeds leave Windows basic Monitoring available. The HWiNFO feed previously ran on the reference PC for Stream Deck. Its non-Pro shared-memory session is limited to 12 hours. [HWiNFO licenses](https://www.hwinfo.com/licenses/)

LibreHardwareMonitorLib **0.9.6**, repository commit `3d331e3370efb858411f19511373eff65a218701`, ships an x64 .NET Framework 4.7.2 assembly. We checked its NuGet package SHA-256 (`60db5e0d9135f4658b385cae139d3b9eaeac0a8e867d322d20b5dbe4c4039197`), verified the embedded nuspec commit, and compiled a sensor-API probe against that assembly and the app's .NET Framework 4.8 reference set. The library exposes identifiers, typed sensors and nullable values. Its package requires HidSharp, DiskInfoToolkit, RAMSPDToolkit-NDD, System.Management, System.Memory and System.Threading.AccessControl. Its source embeds PawnIO modules for low-level access. Several NVIDIA update paths set sensor values only after a successful driver call, so a previous value can still be present when a later query fails. That behavior requires explicit freshness testing before exposing readouts after sleep or disconnect. The RC uses direct read-only NVML calls for the four supported NVIDIA metrics, and ships no LHM/PawnIO binary. Broader independent CPU, board, PSU, fan and coolant collection remains pending. [Pinned project](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/3d331e3370efb858411f19511373eff65a218701) · [NVIDIA driver API](https://docs.nvidia.com/deploy/nvml-api/group__nvmlDeviceQueries.html)

A successful source-level probe cannot confirm a sensor's wiring or meaning on a physical board. On the reference PC compare water inlet temperature, true PSU output versus estimated input, CPU-header RPM, GPU die versus hotspot and regular versus effective clocks against the established feed, before and after sleep. Record source, sensor ID, units, time and display driver. Repeat with HWiNFO unavailable to show exactly which fields survive. Use the full-stack procedure for process and driver cost. [Measurement protocol](RC-RESOURCES.md)

## Startup and monitor placement

The per-user Startup shortcut now passes --startup. This shows Monitoring at sign-in by default; --tray remains an explicitly hidden launch. The dashboard's Sensor settings includes Show Monitoring when Windows starts and a screen selector. Window size, relative position, screen and maximized state are saved after a one-second debounce. A disconnected preferred screen falls back to the main screen. Mixed-DPI and actual reboot placement still require verification. The requested screen on this PC is the left 2560 x 1440 display, DISPLAY1. Existing HWiNFO startup is untouched.

## Measurements and release limits

See RESOURCES.md. CAM was not stopped, uninstalled or disabled. The installed dashboard has been verified on the selected display and measured simultaneously with CAM in two visible-window samples; see FULL-STACK-COMPARISON.md. Do not interpret the prototype workload as a measurement of the complete production EmberRGB + AmbientLite + OpenRGB stack. A full sign-in, sleep/wake, sensor-feed outage and longer gaming/video workloads remain to be verified.

The 0.6.2 allocation pass reuses validated sensor metadata and visual rows while retaining the same update cadence and stale-feed behaviour. See OPTIMIZATION.md for measurements and limits.

Click a CPU/GPU, Memory, Network or Storage card, or an app/process row, for a detail page inside the main window, with hoverable values/timestamps and bounded in-memory history. Monitoring and System specs share a background Windows inventory cache. Manual refresh and hardware changes invalidate it. Unassigned GPU cooling is hidden. Verified PSU output and coolant Water In T Sensor readings appear in a small overview strip and have their own details. See [metric definitions and detail views](MONITORING-DETAILS.md).
