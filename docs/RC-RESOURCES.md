# Full-stack resource acceptance

Compare the fetched baseline `54084df688a3a5f13abc64b347c1efceaac3d0f4` and the candidate on the same Windows x64 image, on AC, with the same power plan, driver versions, monitor arrangement, DPI, WPF rendering mode and installed prerequisites. Use the candidate's measurement script for both builds. Record the commit, OS/build, hardware, runner class and actual display/capture configuration with each sample. Virtual runners can verify application overhead and startup on their image. GPU capture and device backends require equivalent hardware on both runs.

## Procedure and decision thresholds

1. Start from clean per-user settings or identical copies of one profile. Capture five alternating baseline/candidate process launches from equivalent rebooted/snapshotted images for cold start. Time from process creation to the first responsive visible Monitoring window; also record time to first populated CPU/RAM and inventory. Report warm launches separately. Visible-window timing alone cannot establish time to usable data.
2. Use a one-second Monitoring setting, three-second app samples and the same window size/sidebar state. Settle for 30 seconds, then capture six ten-second intervals. Repeat three times per build and scenario. Alternate build order. Keep UI inspectors, games and benchmark recorders closed. Use an unchanged desktop input for both capture workloads.
3. Measure Monitoring visible (basic), freshly minimized to tray, tray idle after 60 seconds, static RGB after restore, and screen sync with matching resolution, frame rate, brightness and LED count. Independently repeat with each enabled helper, including ETW while Monitoring is visible, Home Assistant service, sensor feed, and optional remote-access service while active. Run matched vendor workloads only on an authorized runner with those apps already available.
4. Pass the scenario and run conditions to `Measure-FullStack.ps1`. Preserve raw JSON, individual process rows, unavailable counters, driver states and totals. Whole-machine CPU is percentage of all logical processors. Private working set is resident process-private memory. GPU is group busiest engine utilization, with per-process contributions on the same physical engine summed. DWM, kernel and shared Windows services have unallocated costs. Flag churned or missing processes; repeat incomplete runs. Compare medians across runs with the observed range.
5. Predeclared regression targets per matched scenario: no new continuously resident process in basic Monitoring/tray; investigate any candidate median increase exceeding 0.10 percentage points whole-machine CPU, 10 MiB full-stack private resident RAM, 0.20 percentage points busiest GPU engine, or 150 ms to first usable Monitoring. These are investigation thresholds, not claims about detectable savings. Require repeatable improvement beyond within-build spread before reporting a saving.

Example cloud Windows invocation after selecting the workload:

```powershell
.\Measure-FullStack.ps1 -Scenario Monitoring -BuildId 54084df -Conditions '1240x800; 1s dashboard; 3s apps; no optional sensors' -Intervals 6 -IntervalSeconds 10 -OutputFile baseline-monitoring-1.json
```

## Historical context and comparison coverage

The closest historical sample used two roughly 46-second windows on a 24-logical-processor PC, one-second visible Monitoring, 3440 × 1440 AmbientLite at 40 fps/71 LEDs, OpenRGB and HWiNFO. Its precise app commit and modern workload are unmatched. The CAM comparison ran concurrently and lacked screen capture. [Original measurement](FULL-STACK-COMPARISON.md)

| Historical stack | Machine CPU | Private resident MiB | Busiest GPU engine |
| --- | ---: | ---: | ---: |
| EmberRGB + AmbientLite + OpenRGB + HWiNFO | 0.603% | 158.62 | ~0.58% |
| Above plus two sensor-widget processes | 0.699% | 182.15 | unreported separately |
| CAM, eight processes | 0.717% | 148.07 | ~0.06% |

| Paired scenario | Components to account for | Baseline / candidate |
| --- | --- | --- |
| Clean launch and visible basic Monitoring | EmberRGB, Windows compositor context | Pending matched Windows runs |
| Minimized / settled tray | EmberRGB, any enabled startup components | Pending matched Windows runs |
| Static RGB, restore finished | EmberRGB, active OpenRGB service or desktop backend, PawnIO if installed, AmbientLite only for its strip | Pending compatible hardware |
| Active screen sync | EmberRGB + AmbientLite, any other enabled lighting backend | Pending compatible hardware |
| Per-app ETW / Home Assistant / remote enabled | EmberRGB + each active helper/service and driver, measured individually | Pending enabled-service Windows runs |
| Optional sensors | EmberRGB, HWiNFO when running, its driver, separately attributable Stream Deck helpers | Pending compatible hardware |

No estimate of vendor retirements or process elimination is counted as a measured reduction. HWiNFO and its driver may still serve independent applications after EmberRGB changes.
