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

## Component and privilege inventory

This inventory comes from the baseline source, package and existing reference-PC notes. It is independent of any live installation.

| Component | Feature and activity | Startup / privilege |
| --- | --- | --- |
| EmberRGB.exe | WPF shell, Windows CPU/RAM/network/storage/PDH readings and process table. Hides to tray; pauses dashboard sampling. Scenes check configured process/game triggers at five seconds while enabled. Native display-profile/HDR operations are on demand. | Normal interactive user. Optional per-user Startup shortcut with `--startup`; older previews could have an HKCU Run value. |
| WMI, PDH, DXGI and Windows HID | Windows APIs used in-process or through existing OS infrastructure. VIA owns one compatible keyboard HID collection. Viper controls use native HID; title-bar battery refresh is bounded to two minutes while visible. | Inbox platform. No Ember hardware service. |
| OpenRGB | One localhost SDK backend for supported board/RAM lighting, with static effects applied once. Include desktop and service instances separately if both exist; record conflicts. | Third-party desktop process or installed service; some SMBus access uses separately installed signed PawnIO. Shared drivers incur system costs. |
| AmbientLite.exe | Companion owns the Robobloq strip, rendering static or active screen sync. Its separate WPF process and any enabled preview count toward the workload. | Bundled user-mode app, controlled by per-user feature preferences. |
| HWiNFO64 | Optional shared-memory producer for deep sensors. A PC using HWiNFO for Stream Deck can retain it independently. List HWiNFO driver and widget helper processes. Candidate can use system-installed NVIDIA NVML in-process for supported GPU fields. | Third-party startup/task/driver under the user's separate configuration. Ember reads the feed as the signed-in user. |
| EmberRGB.Network.exe | ETW collection for per-app TCP/UDP traffic. Count the live helper when enabled and active. | Optional elevated registration of a protected helper and highest-available, SID-specific, demand-only scheduled task. |
| EmberRGB.HomeAssistant.exe | Optional MQTT integration persists separately from the WPF window. Count broker-side/remote compute separately if the comparison includes it. | Explicit elevated setup installs an auto-start service with its own virtual service account. Shutdown/remote commands require applicable service rights. |
| RustDesk | Existing remote-access service started only by the enabled integration when requested. Service running status alone cannot establish connectivity. | Shared third-party installation and its existing service rights. |
| EmberRGB.Update.exe / GitHub CLI | Manual release check/download or short-lived update swap; record separately during update. | No idle updater. Baseline private-repo acquisition may use an already signed-in GitHub CLI. Basic offline setup and launch operate independently. |
| Vendor comparison | Include all CAM Electron/helper/service processes, SignalRGB app/service, Synapse clients and services. Track shared Stream Deck, retained fan/cooling software, GPU-driver services and OS composition separately. | Preserve existing installations and record start modes, including disabled services still running. Never credit their footprint as retired until absent in the matched workload. |

## Historical context and comparison coverage

The closest historical sample used two roughly 46-second windows on a 24-logical-processor PC, one-second visible Monitoring, 3440 × 1440 AmbientLite at 40 fps/71 LEDs, OpenRGB and HWiNFO. Its precise app commit and modern workload are unmatched. The CAM comparison ran concurrently and lacked screen capture. [Original measurement](FULL-STACK-COMPARISON.md)

| Historical stack | Machine CPU | Private resident MiB | Busiest GPU engine |
| --- | ---: | ---: | ---: |
| EmberRGB + AmbientLite + OpenRGB + HWiNFO | 0.603% | 158.62 | ~0.58% |
| Above plus two sensor-widget processes | 0.699% | 182.15 | unreported separately |
| CAM, eight processes | 0.717% | 148.07 | ~0.06% |

| Paired scenario | Components to account for | Baseline / candidate |
| --- | --- | --- |
| Clean launch and visible basic Monitoring | EmberRGB, Windows compositor context | See the Windows validation record |
| Minimized / settled tray | EmberRGB, any enabled startup components | See the Windows validation record |
| Static RGB, restore finished | EmberRGB, active OpenRGB service or desktop backend, PawnIO if installed, AmbientLite only for its strip | Pending compatible hardware |
| Active screen sync | EmberRGB + AmbientLite, any other enabled lighting backend | Pending compatible hardware |
| Per-app ETW | Visible dashboard, protected task-launched helper and live kernel trace | See the Windows validation record |
| Home Assistant helper enabled | Visible dashboard plus installed virtual-account bridge and keepalive; loopback fixture peer shown separately | See the Windows validation record |
| RustDesk remote enabled | Existing installed remote service and paired frontend/relay workload | Pending authorized equivalent setup |
| Optional sensors | EmberRGB, HWiNFO when running, its driver, separately attributable Stream Deck helpers | Pending compatible hardware |

The [Windows validation record](https://github.com/AlbinoPriest/ember-rgb/blob/feature/bundled-hardware/validation/windows-0.14.md) lists measured totals, trial ranges and launch order. The Windows job runs three alternating paired trials for each helper after the basic suite. It uses the packaged ETW registration and verifies a live trace before and after each sample. For Home Assistant it verifies the installed service's authenticated control reply and active connection to a synthetic MQTT broker bound to runner loopback. Both device-control permissions are off. The fixture acknowledges keepalives and sends no MQTT commands. Its executable appears under additional workload components, separate from the app and real service. A live external Home Assistant deployment, actual remote sessions and true cold boot remain separate gates. [Runner harness](../tests/Measure-HelperRunner.ps1)

No estimate of vendor retirements or process elimination is counted as a measured reduction. HWiNFO and its driver may still serve independent applications after EmberRGB changes.
