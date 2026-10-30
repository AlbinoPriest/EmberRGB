# Complete running setup versus CAM — 30 October 2026

Two simultaneous visible-dashboard samples, 45.694 and 45.715 seconds, on the actual 24-logical-processor PC. Both Monitoring pages were verified open before measurement. EmberRGB was on the left DISPLAY1 screen, updating once per second. AmbientLite was actively following the main 3440 x 1440 display at a configured 40 fps, with 71 LEDs. No live UI inspection was attached during sampling; the computer-use runtime was reset and a settling interval was allowed. No game/video workload was introduced. These are short desktop measurements, not gaming/power benchmarks.

The earlier 80 MiB offscreen dashboard result is not used as the full-app cost. The old running EmberRGB process was exited through its own Quit control and the installed monitoring build was launched. A startup UI-thread failure in the first build was corrected before measurement; the dashboard, lighting restore and companion then started successfully.

## Actual process costs

Arithmetic means of the two similarly sized windows. CPU is percent of the entire machine, not one core. Memory columns are MiB.

| Component | CPU | Working set | Private resident RAM | Private commit |
|---|---:|---:|---:|---:|
| EmberRGB, visible dashboard | 0.051% | 132.23 | 58.15 | 133.21 |
| AmbientLite, screen sync | 0.113% | 139.56 | 60.34 | 203.11 |
| OpenRGB service | 0.140% | 23.81 | 2.16 | 10.23 |
| HWiNFO64 sensor engine | 0.299% | 40.69 | 37.98 | 74.22 |
| **Core Ember stack: four processes** | **0.603%** | **336.28** | **158.62** | **420.76** |
| HWiNFO Stream Deck helpers: two processes | 0.096% | 46.12 | 23.53 | 61.70 |
| **Core plus sensor-widget helpers** | **0.699%** | **382.40** | **182.15** | **482.46** |
| **Complete CAM stack: eight processes** | **0.717%** | **566.92** | **148.07** | **717.04** |

CAM's count includes its five Electron processes, two cam_helper processes and CAMService. EmberRGB does not depend on either Stream Deck helper; they are listed and also included in a conservative expanded total because they run alongside its sensor source. HWiNFO64 itself is fully counted against Ember, although it was already running for Stream Deck before this dashboard existed. No HWMonitor process was found: the actual sensor engine is HWiNFO64.

The main Stream Deck application was also measured: 0.100% CPU, 175.60 MiB working set, 43.73 MiB private resident RAM and 321.50 MiB private commit. It is not required by EmberRGB; it is an independently retained device platform. Charging it only to Ember would be misleading if Stream Deck remains in use with CAM too. To include the whole Stream Deck application, add the same host cost to both comparisons where it is retained. It is not silently omitted from the inventory.

## Interpretation

- The core stack averaged 16% less CPU than CAM, but the core varied from 0.511% to 0.698% between runs while CAM was 0.711–0.722%. The absolute mean difference is only 0.114 percentage points; this does not establish a gaming/FPS benefit.
- Counting the sensor-widget helpers as well gives approximately 0.70% versus CAM's 0.72%: effectively similar CPU in these samples.
- Expanded working-set totals are about 185 MiB or 33% lower than CAM; private commit is about 235 MiB or 33% lower. These are not 185/235 MiB of proven physical RAM freed. Working set includes shared pages, which sums can count repeatedly. Private commit is committed allocation, not resident RAM.
- Expanded private resident RAM was about 34 MiB higher than CAM. Even the four-process core was around 11 MiB higher. Thus this snapshot does not demonstrate a reduction in uniquely resident RAM, despite lower working-set and commit totals. Windows memory trimming, shared runtimes and warmup make short resident samples variable.
- Group GPU-engine running-time counters averaged approximately 0.58% for the busiest Ember-stack engine versus 0.06% for CAM. This is the busiest reported engine, not total GPU use or power. Ember includes active 40-fps ambient capture/output; CAM's monitoring page does not perform that task. The comparison does not establish a GPU saving.

The CPU breakdown identifies HWiNFO and OpenRGB as larger costs than Ember's UI. Optimizing only the dashboard will not remove those backend costs. Current evidence supports a compact, consolidated interface and lower committed-memory demand, with a modest/variable CPU difference; it does not support dramatic whole-system debloating claims.

## Remaining background services and drivers

Razer Game Manager, Razer Central and SignalRGB's service remain running in this session, although their startup types are Disabled. Their separate combined footprint averaged 0.005% CPU, 179.17 MiB working set, 42.28 MiB private resident RAM and 178.24 MiB private commit. They are neither dependencies of the new monitoring UI nor part of CAM's process total. They were not stopped during this audit.

PawnIO and HWiNFO_204 drivers are loaded. A CPUID driver, cpuz162, is also loaded, but ownership was not established from this inventory. Kernel-driver memory, DWM composition and shared Windows-service work cannot be reliably assigned to individual apps with these process counters. Those costs are not claimed to be zero and are outside these per-process sums. No drivers/services were unloaded, disabled or installed for this measurement.

## Raw data and reproduction

- full-stack-visible-2026-10-30.json
- full-stack-visible-repeat-2026-10-30.json
- full-stack-current-session-2026-10-30.json: old pre-dashboard tray session, not used in the final totals
- full-stack-ambient-status.json and full-stack-ambient-status-after.json
- Measure-FullStack.ps1: reads raw Windows performance counters and service/driver inventory; no app-control actions

The script samples memory four times per run and derives CPU from cumulative process-time deltas. Process identity/creation time must remain stable across the sample. GPU values use matching per-process/per-engine running-time counters between snapshots. No tools that continuously inspect app UI should remain attached while reproducing the sample.
