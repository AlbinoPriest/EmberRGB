# Monitoring details — 0.10.0

Click a dashboard metric or app row to open its detail page inside the existing window. Back to Monitoring, Escape or Alt+Left returns to the dashboard and its previous scroll position. Sidebar navigation remains available. Enter/Space work for focused cards and rows. Histories stay in memory, are bounded to 120 samples, and share the existing sampler. Minimizing or hiding pauses sampling and preserves the detail page; leaving Monitoring returns to the normal dashboard on the next visit.

Hover any metric history to highlight the nearest recorded sample. A coral marker and crosshair identify its position; the tooltip shows the value with units and local time to the second. Missing samples and pauses stay “Not sampled”; no value is interpolated across a gap. A stationary pointer continues inspecting that position as live history advances. Inspection adds no timer, hardware query or persistent history. Network app graphs need app traffic enabled; their history begins when that selected app page opens.

App traffic remembers an explicit enabled choice and connects automatically on future launches after one-time setup. See [automatic network details](APP-NETWORK.md).

Monitoring and System specs share one Windows inventory read on a background worker. Device changes and resume invalidate the snapshot. A visible inventory consumer refreshes it after a short debounce. Refresh specs requests an immediate read. The live sampler continues while inventory is loading. Windows supplies CPU/core counts, graphics/driver identity, motherboard, firmware, memory modules, physical drives, volumes, audio, adapters and OS details. Missing values stay unavailable. Firmware maximum clocks and memory data rates are labelled configuration values; no live RAM clock, timings, CPU codename or power specification is invented from a model name. Serial numbers and account identifiers are not queried.

## Why readings can differ

- CPU: EmberRGB measures scheduled busy time across all logical processors. Windows changed Task Manager to standard CPU metrics in its 2025 updates; its older frequency-weighted CPU Utility remains a separate concept. Sampling windows and rounding still differ. EmberRGB retains standard busy time rather than changing to match a momentary screenshot. [Microsoft's Windows 11 change notes](https://learn.microsoft.com/en-gb/windows/whats-new/whats-new-windows-11-version-25h2).
- App RAM: private resident memory, summed across grouped executable names. This avoids counting shared pages repeatedly. Task Manager can group apps by package/process tree differently. The old EmberRGB screenshot displayed individual processes and total working sets; current grouping and metrics are different. System used memory also includes kernel/shared memory and does not equal the sum of app private RAM. [Windows memory counters](https://learn.microsoft.com/en-us/windows/win32/memory/memory-performance-information).
- GPU: the dashboard selects the DXGI hardware adapter with the most dedicated video memory. DXGI enumeration order breaks ties. The sampler uses the existing GPU Engine counter collection. It groups processes on each physical engine by the full adapter LUID, then uses the busiest engine for the chosen adapter. Zero is shown only when Windows supplied a valid zero sample. A missing counter can fall back to a matching optional GPU sensor. An ambiguous model match cannot attach provider readings to a specific DXGI adapter. System specs separates dedicated VRAM capacity and the shared system memory limit. [Microsoft's GPU accounting explanation](https://devblogs.microsoft.com/directx/gpus-in-the-task-manager/).
- Traffic: adapter totals and optional per-process TCP/UDP accounting have different scopes and sample intervals. Local/VPN traffic can appear in app rates without matching physical Ethernet/Wi-Fi totals. File I/O is not used as a network estimate.

CPU and RAM defaults therefore remain comparable Windows metrics without promising identical numbers to CAM, whose implementation is not established by screenshots. CPU/GPU/RAM/download/upload headers sort descending first, then ascending on another click. Unavailable values stay after known values in either direction.

## Clock, cooling and power corrections

The former CPU headline accidentally averaged regular core clocks together with per-thread effective, bus and ring clocks. It now shows the fastest regular P-core clock (or fastest regular core when no P-core labels exist). The detail view separates average regular-core and effective clocks. On this PC a read-only check showed a 5300 MHz P-core alongside much lower effective clocks at light load; those readings describe different things.

Unassigned GPU cooling collapses both its text row and bar. Assigning a source remains available in Sensor settings. No fans, pumps, thermal profiles or firmware are controlled.

The verified Corsair RM1000i exposes PSU Power Out and PSU Power In (est). The overview uses DC output as **System power · PSU output**, and clearly labels an input fallback. This is not CPU plus GPU power and is not an external wall-meter measurement. CPU package/GPU power remain separate readings. The verified ASUS EC Water In T Sensor supplies the coolant inlet temperature. Missing/stale sensor feeds remove these overview readings instead of retaining old values. Input/output readings are paired to the same PSU source.

The baseline physical checks used HWiNFO shared memory and its existing licensing/session limits. See RESOURCES.md and VERIFICATION.md for measured costs and the limits of testing.

The overview shows four apps by default. Click Top apps to expand/collapse up to twelve rows. Sensor settings and the live sensor-source indicator are in Preferences. The expanded Sensor settings section reuses the existing timer for sensor-feed reads only. Collapsing it pauses collection in Preferences. The four auxiliary values show PSU output, CPU package/GPU power and coolant inlet temperature.

Fastest E-core uses the maximum regular E-core clock, excluding effective clocks. GPU hotspot and memory clock map to the verified HWiNFO labels GPU Hot Spot Temperature and GPU Memory Clock. The latter is sensor-reported MHz; no effective GDDR data rate is inferred. Optional app-network tracking is enabled/stopped in Preferences.

The Memory card identifies the installed modules and distinguishes firmware-configured MT/s from a live DDR memory clock converted to MT/s. Mixed or unknown module rates remain per-module in System specs. Volume labels join Windows disk-to-partition and partition-to-volume associations. Missing or spanned mappings keep the volume label by itself, including when different disks report the same model.
