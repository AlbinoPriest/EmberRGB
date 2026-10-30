# Dashboard allocation optimization — 0.6.2

This pass preserves the existing interface, one-second dashboard refresh, three-second process sample, 30-second disk sample, all existing lighting/mouse/tray controls and the 40-fps AmbientLite configuration. HWiNFO, OpenRGB and AmbientLite were not modified or reconfigured. No memory trimming, forced periodic garbage collection, resolution reduction or polling-rate reduction is used.

## Changes

- Read the HWiNFO mapping in a bulk copy into a reusable per-sampler buffer instead of allocating temporary byte arrays and strings for every field on every tick. Reopen the mapping each time so a restarted producer is not held behind an old mapping handle.
- Cache table metadata only after signature/version/layout/count/bounds/index checks. Byte-for-byte metadata comparison detects renamed/reordered/reidentified readings. Timestamps and current values are checked on every read. The dashboard keeps all needed CPU/GPU readings and all RPM sources; unused sensor values are not materialized for the UI.
- Publish a fresh reading list when selected values change, retaining the previous published values unchanged. Reuse the previous list only when its selected values and metadata are unchanged. Missing/stale feeds still become unavailable through the existing path.
- Retain process and disk row controls and update their text/values instead of repeatedly recreating WPF visual trees. Process sorting, PID tooltips, disappearance/replacement and volume changes continue to update; unchanged source lists skip rebuilding work. Gauge brushes are shared and frozen.

## Short measurements

All values are measured on the test PC; they are not guaranteed savings on other workloads.

| Offscreen dashboard workload, 30 frames at the same cadence | Before | After |
|---|---:|---:|
| Duration | 30.92 s | 30.90 s |
| Managed allocations during workload | 45.79 MiB | 29.95 MiB |
| CPU time | 0.5938 s | 0.5156 s |
| Average whole-machine CPU | 0.0800% | 0.0695% |
| Gen 0 / 1 / 2 collections | 10 / 1 / 1 | 7 / 1 / 1 |
| Working set | 81.50 MiB | 86.50 MiB |
| Private commit | 75.19 MiB | 80.60 MiB |

The workload used the production dashboard, live Windows/HWiNFO samples and offscreen bitmap rendering. Managed allocations fell about 35%; sampled CPU time fell about 13%. This diagnostic is not the complete app or a GPU-composited live-window benchmark. Its memory counters increased, so it does not demonstrate a RAM saving.

| Real visible EmberRGB process, roughly 45.7 s per window | Before | After |
|---|---:|---:|
| CPU time | 0.6250 s | 0.60938 s |
| Whole-machine CPU | 0.05703% | 0.05562% |
| Working set | 130.02 MiB | 135.12 MiB |
| Private resident RAM | 55.34 MiB | 60.25 MiB |
| Private commit | 132.21 MiB | 130.81 MiB |

The CPU difference in the real app is tiny and within short-run variation. The before process had been running longer; the after process was restarted. Resident RAM was approximately 5 MiB higher, while commit was approximately 1.4 MiB lower. Do not describe this as a demonstrated visible-app RAM or meaningful CPU saving. The visible before window overlapped a brief package build; this is another reason not to make a causal CPU percentage claim from these samples.

The four-process stack measured approximately 0.41% CPU before and 0.36% after, but HWiNFO/OpenRGB were unchanged and their usage varies. That whole-stack change cannot be attributed to the dashboard optimization. Backend costs remain dominant, as shown in FULL-STACK-COMPARISON.md.

## Verification

Regression checks cover unchanged snapshot reuse, changed values without mutation of prior snapshots, renamed sensors, changed reading IDs, invalid numeric values, stale cached feeds, invalid indices, selected-sensor filtering and reusable buffers. UI checks cover retained row identity, immediate sorting, process replacement/removal and disappearing disks. Existing dispatcher-affinity, tray, lighting, VIA, mouse, SDK, startup and companion checks also pass. The installed dashboard was inspected on DISPLAY1; actual startup restored seven saved zones and connected the companion. Saved settings still report a one-second dashboard and the companion status reports active 40-fps screen sync. No fan/pump/thermal controls were written.

Raw observations are retained separately in outputs/optimization-before-2026-10-30.txt, optimization-after-filtered-2026-10-30.txt, optimization-live-before-2026-10-30.json and optimization-live-after-2026-10-30.json.
