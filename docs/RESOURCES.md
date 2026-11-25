# Resource observations — 2026-10-30

These are short measurements on the actual test PC, not a comparison with SignalRGB or a promise about other systems. CPU is normalized across 24 logical processors. Working set includes resident shared pages and must not be read as unique physical memory. Private bytes are process commit, not resident memory.

## Normal rendering, SDK connected, no live UI inspection

30.03-second window, fresh process with startup included, Static lighting held by the devices:

| Process | CPU-seconds | Average CPU, whole machine | Working set | Private bytes |
|---|---:|---:|---:|---:|
| EmberRGB | 0.375 | 0.052% | 113.01 MiB | 114.46 MiB |
| Existing OpenRGB service | 0.000 at timer resolution | 0.000% | 31.22 MiB | 10.26 MiB |

The separate OpenRGB GUI was closed before this run; the service remained active. Summed working sets were approximately 144.23 MiB, which double-counts shared pages. The executable was approximately 84 KiB before final packaging; Windows' WPF/.NET runtime accounts for much of the process footprint.

## Tray, SDK connected, no live UI inspection

A separate fresh process was launched with `--tray --connect`, allowed three seconds to settle, then measured for 30.02 seconds:

| Process | CPU-seconds | Average CPU, whole machine | Working set | Private bytes |
|---|---:|---:|---:|---:|
| EmberRGB | 0.000 at timer resolution | 0.000% | 109.82 MiB | 115.87 MiB |
| Existing OpenRGB service | 0.000 at timer resolution | 0.000% | 31.22 MiB | 10.26 MiB |

Summed working sets were 141.04 MiB. The higher private-byte count is commit and does not imply all those bytes are resident. These measurements do not establish long-duration idle, effect, sleep or reconnect costs.

An earlier normal-rendering visible-window sample with the OpenRGB GUI still open measured 100.37 MiB EmberRGB, 65.87 MiB OpenRGB GUI and 31.25 MiB service working sets. Keeping a second configuration GUI open adds a measurable process cost; it is not required for EmberRGB's SDK use.

## Keyboard increment — 0.2.0

A fresh tray process with both OpenRGB and the exclusive VIA keyboard connection active was measured after a three-second settling period for 30.02 seconds, with no live UI capture. EmberRGB and the OpenRGB service each recorded 0.000 CPU-seconds at the timer's resolution. Working sets were 114.58 MiB and 31.23 MiB respectively (145.81 MiB summed); private bytes were 116.28 MiB and 10.27 MiB. This is another short observation, not a long-duration benchmark or a causal measurement of the adapter's memory overhead. VIA lighting is queried on connection/apply, not periodically.

## First mouse preview — 0.4.0 tray baseline

Fresh normal-rendering process launched with `--tray`, SDK/VIA lighting connected, three seconds to settle, no UI capture attached, then a 30.01-second sample. Mouse UI is allocated but the Mouse page has not been opened in this sample; this is a tray baseline, not an interaction or mouse-configuration workload.

| Process | CPU-seconds | Working set | Private bytes |
|---|---:|---:|---:|
| EmberRGB | 0.000 at timer resolution | 114.02 MiB | 113.87 MiB |
| Existing OpenRGB service | 0.000 at timer resolution | 25.60 MiB | 10.27 MiB |

Summed working sets: 139.62 MiB, with shared pages potentially counted twice. This short sample does not establish savings relative to previous builds or SignalRGB. Mouse feature reports are exchanged only during manual page refresh/apply; there is no mouse polling timer. Mouse interaction, GPU cost and long-duration battery/resource effects have not been benchmarked.

## GPU observations from the RGB preview

Three one-second Windows GPU Engine counter samples for EmberRGB returned 0.0% on all reported process engines while idle. That is a narrow observation, not proof of zero GPU use during drawing or interaction. No comparable engine samples were exposed for the OpenRGB service in that query. Screen capture is not part of EmberRGB.

## Integrated ambient preview — 0.5.0

Fresh visible EmberRGB and hidden AmbientLite companion, existing OpenRGB service, four-second settling period, then 30.01–30.02 seconds without UI inspection attached. AmbientLite was running GPU screen sync on DISPLAY2 with the original 71-LED layout, target 20 fps, brightness 100% and smoothing 45%; the desktop was mostly static. The engine still reported running screen sync and an advancing screen-frame counter after the sample. This is not a video/game or interaction benchmark.

| Process | CPU-seconds | Average CPU, whole machine | Working set | Private bytes |
|---|---:|---:|---:|---:|
| EmberRGB | 0.2969 | 0.0412% | 122.24 MiB | 118.23 MiB |
| AmbientLite companion | 0.1875 | 0.0260% | 134.41 MiB | 196.89 MiB |
| Existing OpenRGB service | 0.000 at timer resolution | 0.0000% | 24.58 MiB | 10.27 MiB |

Summed working sets: 281.23 MiB, potentially double-counting shared pages. Combined CPU was approximately 0.0672% of this 24-logical-processor machine in this narrow sample. No savings relative to separate app launches or SignalRGB are established. AmbientLite still initializes WPF internally; only its window/tray are hidden. GPU use was not measured for this integrated sample. Measure active content, effects, reconnect and long-duration workloads separately.

## UI inspection interference

Visible-window samples taken while the UI inspection/capture tooling was active consumed approximately 19–20 CPU-seconds per 30 seconds. This occurred with forced software rendering and normal rendering. A fresh normal-rendering process with the same SDK connection, measured without attaching that tooling, consumed 0.375 CPU-seconds. The high samples are retained here as a tooling/interference limitation, not presented as ordinary idle usage. No single cause beyond the differing inspection conditions has been proven. Software rendering is available only as an explicit diagnostic flag, not the default.

## Reproduce

Run `Measure-Resources.ps1 -Seconds 30` without live UI inspection or a profiling/capture overlay. It snapshots process CPU time before and after the window, and working set/private bytes at the end. It does not sample lighting or change any device settings. Test visible, tray, interaction, effect and reconnect workloads separately; use longer repeated runs before making comparative claims. Unattended long-duration measurements and a SignalRGB baseline are still pending.


## Monitoring landing page — 0.6.0 first measurement

CAM baseline on 2026-10-30: eight CAM-owned processes including CAMService, its five Electron processes and two cam_helper processes. A 30.162-second Windows raw-performance-counter sample measured **0.7081% whole-machine CPU**, **750.16 MiB summed working set**, **336.84 MiB private working set** and **711.17 MiB private commit**. Window state and user workload were unchanged but uncontrolled; no UI capture tool was attached. An earlier conversational estimate of 810 MiB was an arithmetic error; 750.16 MiB is the sum of the recorded rows. Raw results are retained separately as outputs/cam-baseline-2026-10-30.json.

The already-running HWiNFO64 process measured 0.2417% CPU, 42.32 MiB working set and 37.84 MiB private working set in that window. EmberRGB measured 0.0000% CPU and 120.06 MiB working set before adding monitoring. HWiNFO also serves Stream Deck and is retained; its cost must not disappear from a full-system comparison.

A separate first dashboard workload initialized the production main XAML, sidebar/control pages and Monitoring UI, then sampled real Windows/HWiNFO data and rendered the full 1240 x 760 surface to an offscreen bitmap once per second. After warmup, 30 frames over 30.81 seconds consumed 0.4688 CPU-seconds (**0.0634% of the 24-logical-processor machine**), averaging **80.14 MiB working set** and **74.90 MiB private commit**. This diagnostic has no tray icon, lighting connection or ambient companion; offscreen bitmap rendering also differs from visible GPU-composited rendering. It is evidence that the dashboard approach is inexpensive, not a matched comparison or a full-app resource claim. Initial live reads returned plausible CPU-package temperature, RTX 4080 temperature/load/clock and CPU-header RPM. Physical fan mapping was not changed.

A complete, visible production-app comparison with CAM at equivalent refresh settings remains pending. GPU utilization was not measured. No CAM services or startup entries were modified during these checks.

## Full production comparison — 0.6.1

Two simultaneous approximately 45.7-second desktop samples with both monitoring pages visible, EmberRGB on DISPLAY1, dashboard updating every second, and AmbientLite running 40-fps screen sync. UI inspection was detached before sampling. The four core processes averaged 0.603% whole-machine CPU, 336.28 MiB summed working set, 158.62 MiB private resident RAM and 420.76 MiB private commit. Counting the two independently used HWiNFO Stream Deck helpers increases that to 0.699%, 382.40 MiB, 182.15 MiB and 482.46 MiB. CAM's eight processes averaged 0.717%, 566.92 MiB, 148.07 MiB and 717.04 MiB. Thus full expanded CPU is similar, working-set/commit totals are lower, and uniquely resident private RAM is higher in these samples. GPU busy-engine counters were higher for the full stack with active ambient capture. No FPS, energy or exact physical-RAM saving is established. See [complete report](FULL-STACK-COMPARISON.md). These production observations supersede the offscreen prototype as evidence for daily running cost.

## Dashboard allocation pass — 0.6.2

Bulk sensor reads, validated metadata caching, filtering to all needed readings/all RPM sources, and retained WPF process/disk rows reduce recurring managed allocation in the 30-frame offscreen workload from 45.79 to 29.95 MiB (about 35%). CPU-seconds were 0.5938 versus 0.5156. Real visible-app CPU was essentially unchanged (0.05703% versus 0.05562% across two roughly 45.7-second windows), and resident RAM increased approximately 5 MiB in the new process. No RAM saving or meaningful whole-stack CPU improvement is established by this pass. One-second updates, all controls and 40-fps screen sync remain unchanged. See [implementation, regression checks and measurement limits](OPTIMIZATION.md).

## Process-detail release — 0.7.0

One 45.776-second simultaneous desktop sample after installing 0.7.0, with Monitoring visible at approximately 960 x 640 on DISPLAY1, one-second dashboard updates, three-second process counters and the existing 40-fps AmbientLite companion. UI inspection was detached before sampling. The optional elevated network helper was off and absent. No backend refresh settings were changed.

| Scope | Whole-machine CPU | Summed working set | Private resident RAM | Private commit |
|---|---:|---:|---:|---:|
| EmberRGB alone | 0.05973% | 140.33 MiB | 68.79 MiB | 146.69 MiB |
| EmberRGB + AmbientLite + OpenRGB + HWiNFO | 0.69120% | 317.27 MiB | 146.47 MiB | 432.14 MiB |
| Above plus both Stream Deck sensor helpers | 0.74667% | 363.38 MiB | 169.74 MiB | 494.95 MiB |
| CAM, eight processes including its service/helpers | 0.75379% | 567.46 MiB | 144.98 MiB | 798.10 MiB |

EmberRGB CPU ranged from 0.05548% to 0.06402% over the three intervals. Full-core mean busiest GPU-engine use was 0.467%, versus CAM 0.051%, with screen capture still active. These are short simultaneous observations, not controlled matched before/after benchmarks. Window size, live workload, shared-page accounting and sensor/capture dependencies differ. The richer dashboard shows no obvious large CPU increase against the prior 0.05562% observation, but neither a performance improvement nor lower RAM is established. The expanded stack's private resident RAM remains higher than CAM's in this sample, while working-set and commit totals are lower. App-level ETW tracking adds an elevated process and kernel tracing; its resource overhead is unmeasured and excluded here. No gaming FPS, energy or long-duration stability claim is made. Raw output: outputs/dashboard-070-resource-check.json in the local workspace.

## Detail/specs release — 0.8.0

A single simultaneous 45.780-second desktop sample after the final installed launch, Monitoring visible at approximately 960 x 640 on DISPLAY1, one-second sensor updates, three-second processes and the existing 40-fps companion. Detail windows were closed, System specs was not polling, app network tracing was off, and UI inspection was detached before sampling. Main EmberRGB: 0.05688% whole-machine CPU (three intervals 0.05124–0.06403%), 140.70 MiB working set, 70.82 MiB private resident RAM and 140.96 MiB private commit.

| Scope | Whole-machine CPU | Summed working set | Private resident RAM | Private commit |
|---|---:|---:|---:|---:|
| EmberRGB + AmbientLite + OpenRGB + HWiNFO | 0.68545% | 312.62 MiB | 144.37 MiB | 425.52 MiB |
| Above plus both Stream Deck sensor helpers | 0.78784% | 359.01 MiB | 167.89 MiB | 488.24 MiB |
| CAM, eight processes | 0.81345% | 568.27 MiB | 145.73 MiB | 795.67 MiB |

Full-core mean busiest GPU-engine use was 0.569%, CAM 0.058%; active screen capture is part of the Ember stack. The new main-process observation is close to 0.7.0's 0.05973% CPU / 68.79 MiB private RAM, with around 2 MiB more private residency. These separate short windows do not establish a saving or regression. Costs with detail graphs open or optional network tracing enabled remain unmeasured; prolonged gaming, energy and mixed-display workloads remain unverified. Group working sets can include shared-page double counting, and expanded private resident RAM remains higher than CAM in this sample. Raw local result: outputs/dashboard-080-resource-check.json.


### 0.10.0 detail pages and automatic traffic

Inline detail pages reuse the same Monitoring sampler and 120-sample memory histories. Hover redraws the inspected graph and updates a tooltip; it adds no sampling thread, timer or hardware access. Automatic traffic setup registers a demand-start task with no logon/boot trigger. When enabled, EmberRGB starts one protected network helper; its ETW collector pauses outside Monitoring, and exiting the app closes its pipe and collector. These implementation changes do not establish a new measured CPU/RAM saving; prior measurements are not substituted for a fresh full-stack comparison.


### 0.11.0 live controls

Device lighting coalesces the newest edit for each target at intervals of at least 80 ms between completed batches; ambient settings use a 120 ms interval, and mouse committed edits coalesce at 140 ms. Each queue allows one operation at a time through the existing device-operation gate. These timers stop when their queues drain. Saved RGB state uses a 500 ms quiet-period debounce, avoiding a settings file write for each wheel movement. The sidebar and header watts add no sensor polling. These are implementation bounds, not a new measured resource comparison or a promised CPU reduction.


### 0.12.0 manual updates

Release checks and downloads run only after an explicit Preferences action; there is no periodic checker or updater service. GitHub CLI may run briefly for authenticated private release access. The native helper exists only during installation and exits after restarting the app. Update work can temporarily allocate download/decompression buffers and disk backups; it is not included in previous idle/resource measurements. No new capture or sensor polling is added.

### 0.13.1 monitoring and Home Assistant — 2 November 2026

Actual 30.74-second sample on 24 logical processors, with the Monitoring page visible at its saved one-second refresh, automatic app traffic enabled, screen sync running, and existing HASS.Agent/remote-access processes left active. No UI inspection or interaction occurred during the interval after opening Monitoring. This is an observed workload, not a controlled before/after comparison or a CAM benchmark.

| Component | Whole-machine CPU | Working set MiB | Private resident MiB | Private commit MiB |
|---|---:|---:|---:|---:|
| EmberRGB desktop | 1.036% | 146.92 | 69.19 | 143.16 |
| App traffic helper | Below timer resolution | 27.39 | 6.67 | 21.06 |
| Home Assistant helper | Below timer resolution | 31.73 | 6.68 | 21.43 |
| AmbientLite | 0.070% | 133.65 | 60.20 | 199.30 |
| OpenRGB, two existing processes | 0.371% | 72.77 | 6.17 | 44.64 |
| HWiNFO | 0.250% | 14.33 | 11.55 | 75.95 |
| Combined core above | 1.726% | 426.79 | 160.46 | 505.54 |

The existing HASS.Agent client/satellite together measured 0.047% CPU, 280.03 MiB working set and 73.53 MiB private resident memory in the same interval. They remain running pending shutdown/wake/cold-boot acceptance, so their resources have not actually been freed. RustDesk/TeamViewer and shared Stream Deck components are recorded separately by the measurement script; remote access remains a real dependency, not functionality absorbed into the EmberRGB process.

Working-set sums include shared pages; private resident and private commit measure different things. Zero sampled CPU time means below this short measurement's counter resolution, not zero overhead. These figures do not establish long-duration idle or minimized usage, the incremental CPU cost of the new monitoring fields, or savings from removing apps. The measurement script now includes the optional bridge and the actual HASS.Agent/RustDesk/TeamViewer service PIDs, excluding stopped services with PID zero.
