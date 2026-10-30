# Monitoring dashboard — 0.8.0 preview

Monitoring is EmberRGB's landing page. System specs, Device lighting, Ambient lighting, Mouse and Preferences remain in the sidebar. The cards follow the useful layout of CAM's monitoring page with EmberRGB's existing charcoal/coral style; no CAM assets or implementation are copied.

## Read-only data sources

- CPU load: Windows GetSystemTimes deltas across all logical processors. This is time-based utilization, which can differ from frequency-weighted Task Manager CPU utility.
- Physical memory: Windows GlobalMemoryStatusEx.
- Temperature, GPU load, clock and fan readings: the existing HWiNFO64 shared-memory v2 feed, opened read-only by the current user. Tested on this PC with sensor strides 392 bytes and reading strides 460 bytes. Older v2 base strides are bounds-checked as well. CPU temperature is CPU Package; CPU clock is the fastest regular P-core clock, falling back to the fastest regular core. Average regular-core and effective clock are separate detail readings. Bus, ring and per-thread effective clocks are excluded from the headline. The CPU fan defaults to the motherboard CPU-header RPM sensor.
- The RTX 4080 uses a waterblock, so its onboard fan value is not treated as waterblock cooling speed. GPU cooling is initially unassigned. Sensor settings lets the user select a verified RPM source for either fan field, using stable sensor-instance/reading IDs. No cooling control commands exist in this module.
- Network: byte deltas summed across active Ethernet/Wi-Fi adapters, excluding descriptions containing virtual. VPN/bridged arrangements can require further validation; adapter resets/new interfaces warm up before rates are shown.
- Storage: used/total space on ready fixed volumes, refreshed every 30 seconds.
- Top apps/processes: native Windows PDH counters sampled every 3 seconds. CPU is normalized across all logical processors; RAM is private resident memory. GPU is the busiest engine, with matching engines combined when grouping an app. CPU warms up before appearing. Unavailable values remain blank. See [process and network details](PROCESS-DETAILS.md).

There is one background sampler at a time. Refresh defaults to one second, with 2/5-second choices. Sampling stops while the window is hidden/minimized or another sidebar page is open. There is no continuously animated gauge. RGB and mouse input/configuration are independent of monitoring.

## Existing sensor engine and licensing

HWiNFO already runs on this PC for a Stream Deck plugin, with its own HWiNFO scheduled startup task. This preview reuses its published shared-memory feed and does not bundle, restart, reconfigure or bypass HWiNFO. Sensor table signature/version, counts, strides, bounds, indices, timestamps and finite readings are checked. Missing/stale/inaccessible data becomes unavailable instead of retaining old temperatures. CPU, RAM, network, disk and process monitoring keep working without the feed.

HWiNFO non-Pro shared memory is limited to 12 hours per session. That limit is not bypassed. License information: https://www.hwinfo.com/licenses/ . HWiNFO's separate embeddable SDK has its own commercial terms: https://www.hwinfo.com/sdk/ . No SDK DLL or third-party sensor code is included. A future independent sensor provider would need separate hardware, driver, attribution and resource validation; LibreHardwareMonitor is a candidate, not a dependency of this build.

## Startup and monitor placement

The per-user Startup shortcut now passes --startup. This shows Monitoring at sign-in by default; --tray remains an explicitly hidden launch. The dashboard's Sensor settings includes Show Monitoring when Windows starts and a screen selector. Window size, relative position, screen and maximized state are saved after a one-second debounce. A disconnected preferred screen falls back to the main screen. Mixed-DPI and actual reboot placement still require verification. The requested screen on this PC is the left 2560 x 1440 display, DISPLAY1. Existing HWiNFO startup is untouched.

## Measurements and release limits

See RESOURCES.md. CAM was not stopped, uninstalled or disabled. The installed dashboard has been verified on the selected display and measured simultaneously with CAM in two visible-window samples; see FULL-STACK-COMPARISON.md. Do not interpret the prototype workload as a measurement of the complete production EmberRGB + AmbientLite + OpenRGB stack. A full sign-in, sleep/wake, sensor-feed outage and longer gaming/video workloads remain to be verified.

The 0.6.2 allocation pass reuses validated sensor metadata and visual rows while retaining the same update cadence and stale-feed behaviour. See OPTIMIZATION.md for measurements and limits.

Click a CPU/GPU, Memory, Network or Storage card, or an app/process row, for a detail page inside the main window, with hoverable values/timestamps and bounded in-memory history. System specs loads Windows inventory on demand and caches it until Refresh specs. Unassigned GPU cooling is hidden. Verified PSU output and coolant Water In T Sensor readings appear in a small overview strip and have their own details. See [metric definitions and detail views](MONITORING-DETAILS.md).
