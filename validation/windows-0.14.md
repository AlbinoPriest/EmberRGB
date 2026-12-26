# EmberRGB 0.14.0-rc.1 Windows validation

The private installer targets x64 Windows 10 and 11 with .NET Framework 4.8. Basic setup and first launch work offline. The installer is unsigned. The feature branch started at `54084df688a3a5f13abc64b347c1efceaac3d0f4`, the same revision as the merged baseline supplied for comparison. [Release notes and first-run guide](../docs/archive/RC-HANDOFF.md) · [Supported devices and setup](../docs/archive/RC-HARDWARE.md)

The tested Windows setup was built at `113f1eb860fdd5c693904a99c6b48850ba552a27`. Its SHA-256 is `e930c4c97a7d89d6bc5c4162fd3fd91a561e6210adcdd660daffd603d8d43c65`. Extract `EmberRGB-0.14.0-rc.1-Setup.exe` from the private archive. The archive also includes native screenshots, dependency verification and the standard-user lifecycle transcript. GitHub retains this artifact for seven days. [Installer and evidence](https://github.com/AlbinoPriest/ember-rgb/actions/runs/45622945664/artifacts/15028145407) · [Native build and test log](https://github.com/AlbinoPriest/ember-rgb/actions/runs/45622945664/job/139235598842)

## Installer and native checks

| Evidence | Result |
| --- | --- |
| Shipped application | The native packaging job builds the candidate, runs 29 application fixture executables and checks the pinned companion control protocol before generating the WiX installer. |
| Standard-user first run | Setup was installed with a fresh non-administrator token. The installed executable opened a responsive Monitoring page and displayed the CPU model read independently from Windows. OpenRGB, HWiNFO, AmbientLite, the ETW collector and the Home Assistant bridge were absent. |
| Host policy | The stock Server 2022 default refused an unmanaged per-user MSI with error 1625. The disposable VM then modeled the Windows client default and reran with the same standard account. The harness restored the original policy. AlwaysInstallElevated stayed off. The desktop Windows 10/11 installer UX and interactive UAC cancellation remain separate checks. |
| Recovery and upgrades | The installed app and a staged legacy updater both blocked a concurrent replacement. Re-running the same setup repaired a missing helper and a damaged versioned helper. A normal upgrade from the 0.13.9 ZIP installed the exact new application and companion. After a forced interruption, the old app, companion, settings and startup entry survived. Retrying with the original setup installed the correct files and preserved the disabled startup preference. Keep-settings and explicit-purge uninstall both recovered from a locked file and preserved an unrelated file. |
| Protected integrations | A real ETW task and Home Assistant service with test credentials survived an injected uninstall failure. Committed uninstall removed this account's registrations and protected configuration. |
| Optional hardware packages | The application verifier checked the pinned OpenRGB, Visual C++ and PawnIO downloads on Windows. The harness checked Authenticode on the packages for which the application requires it. The cloud test verified the downloads without installing hardware drivers. |
| Layout | Windows rendered 720×480 and 1240×800 with each sidebar state, plus two compact renders with deliberately long hardware names. Visual inspection found model names and disclosure controls readable. The typical layout showed both Windows volume mappings. The native evidence archive contains all six PNGs. |
| Independent review | A reviewer outside the implementation team checked device identity, partial sensors, polling, single-controller ownership, companion migration and installer recovery. Findings led to fixes for multi-GPU sensor attribution, partial writes, delayed startup and recoverable uninstall cleanup. |

## Windows resource measurements

The comparison used baseline `54084df688a3a5f13abc64b347c1efceaac3d0f4` and application revision `4168ab8dee8024c7470d4584825d338dd822332b`. Later installer and validation changes are outside the measured processes. Three matched trials ran per workload on hosted Windows Server 2022 build 20348 with 2 logical processors and 7.99 GiB RAM. Each baseline/candidate pair used the same VM, alternating which build ran first. Basic trials used three VMs across two AMD EPYC host models. The helper trials used one VM. Each sample covers six ten-second intervals with a one-second dashboard and three-second per-app sampling. Both builds used identical profiles with ambient capture off. [Protocol and component inventory](../docs/archive/RC-RESOURCES.md) · [Private benchmark run](https://github.com/AlbinoPriest/ember-rgb/actions/runs/45607640445)

Values below are medians of three observations for each build. CPU is percent of the whole VM. RAM is private resident memory in MiB. GPU is the mean utilization of the busiest reported engine per interval. A measured zero means the counter recorded zero activity over the sampled intervals. The GPU counter on this VM does not predict hardware capture cost. Shared Windows services, kernel work and the desktop compositor have no separate EmberRGB attribution. The application recorded one process in all three basic workloads and two when a helper was enabled.

| Workload | Machine CPU %, baseline → RC | Private MiB, baseline → RC | Busiest GPU engine %, baseline → RC |
| --- | ---: | ---: | ---: |
| Visible Monitoring | 0.840 → 0.891 | 46.86 → 44.17 | 0.122 → 0.134 |
| Minimized window | 0.000 → 0.000 | 43.73 → 42.67 | 0.000 → 0.000 |
| Settled tray | 0.000 → 0.000 | 25.98 → 25.89 | 0.000 → 0.000 |
| Monitoring + per-app ETW | 1.007 → 1.046 | 49.28 → 50.34 | 0.192 → 0.195 |
| Monitoring + Home Assistant bridge | 0.999 → 1.046 | 47.26 → 48.56 | 0.143 → 0.149 |

| Workload | Baseline CPU range, % | Candidate CPU range, % | Baseline private MiB range | Candidate private MiB range |
| --- | ---: | ---: | ---: | ---: |
| Visible Monitoring | 0.440–0.994 | 0.595–0.969 | 46.56–48.79 | 44.07–44.29 |
| Minimized window | 0.000–0.000 | 0.000–0.000 | 43.72–44.62 | 39.37–43.36 |
| Settled tray | 0.000–0.000 | 0.000–0.000 | 23.98–27.18 | 25.38–26.76 |
| Monitoring + per-app ETW | 1.007–1.083 | 0.891–1.109 | 49.18–49.83 | 50.09–50.64 |
| Monitoring + Home Assistant bridge | 0.955–1.072 | 0.995–1.110 | 47.19–47.42 | 48.35–48.77 |

The Home Assistant loopback broker ran as a third, separately measured process. Its median private footprint was 3.30 → 3.28 MiB and its median CPU was 0.000 → 0.000% of the VM. The broker had no reported GPU counter.

Visible Monitoring used less private RAM in every pair. Its median fell 2.69 MiB and the observed ranges did not overlap. Median CPU rose 0.051 percentage points with overlapping ranges. One pair on the EPYC 9V45 host rose 0.155 points. The earlier dashboard investigation reduced repeated per-app grouping and allocations while retaining the one-second display interval. These samples support lower visible private RAM on the hosted runners. They do not establish lower whole-PC CPU or GPU use.

Each helper-enabled median stayed within the predeclared resource thresholds. Both increased median RAM and CPU slightly. All default, minimized and settled-tray samples contained just `EmberRGB.exe`. ETW added `EmberRGB.Network.exe`. Home Assistant added the installed `EmberRGB.HomeAssistant.exe` service. Service state, per-process rows, private commit and driver observations are included in the run's full JSON artifacts. The checked-in samples preserve the group totals, process names, launch observations and job IDs after the private artifacts expire. [Trial summaries](windows-0.14-samples.json) · [ETW and Home Assistant job](https://github.com/AlbinoPriest/ember-rgb/actions/runs/45607640445/job/139182605016)

### Launch and hardware identification

| Warm filesystem launch | Baseline | Candidate |
| --- | ---: | ---: |
| Responsive window, median (range) | 1,954 ms (682–2,614) | 889 ms (686–2,875) |
| RAM visible, median (range) | 2,410 ms (1,309–3,365) | 1,256 ms (930–3,611) |
| Windows CPU model visible, median (range) | Absent in all three trials | 1,256 ms (930–3,617) |

The first build launched on each VM paid a larger startup cost. On the VM where the candidate launched first its RAM appeared at 3,611 ms, and the baseline followed at 1,309 ms. The times confirm when a usable page appeared. The order effect prevents a startup-speed claim. The hosted runners did not supply repeatable reboot-and-restore snapshots for the five paired cold starts specified in the protocol.

### Physical and external workloads

| Workload still open | What the comparison must include |
| --- | --- |
| Static RGB and reboot restore | EmberRGB, the owning OpenRGB backend and any required PawnIO driver, plus AmbientLite if its strip is active. Verify both ASUS header lengths and resulting physical colours. |
| Screen sync | EmberRGB and AmbientLite capturing the same physical monitor at matched resolution, frame rate and LED count. Exercise sleep, renumbering and reconnect with the preview closed. |
| Deep sensors and multiple GPUs | Compare water-in, PSU output, CPU fan RPM, GPU hotspot and clock domains against independent readings on the target hardware. Include a retained HWiNFO producer, its driver and any widget consumers. Check adapter attribution under load. |
| Mouse and remote access | Verify the allowlisted wireless Viper's readback, sleep and reconnect on hardware. Count the installed RustDesk service during an authorized, matched remote session. |
| Equivalent vendor stack | Count all CAM, SignalRGB, Synapse and other processes and drivers retained by the selected workflows. The historical 24-logical-processor PC samples used different workloads and cannot establish savings for this candidate. |

The cloud VM had no matching physical controller, strip, mouse, deep-sensor source or current vendor stack. The Home Assistant benchmark used a real bridge with a loopback test broker and disabled actions. Connected-home and interactive UAC outcomes require their own acceptance checks. [Physical-device checklist](../docs/archive/RC-HANDOFF.md#physical-acceptance-still-required) · [Historical comparison](../docs/FULL-STACK-COMPARISON.md)
