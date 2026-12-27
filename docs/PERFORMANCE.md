# Performance measurements

## Matched Windows trials

[Raw trial values](../benchmarks/windows-2022.csv) · [Hosted run](https://github.com/AlbinoPriest/EmberRGB/actions/runs/52036721428) · [Physical PC protocol](../benchmarks/README.md)

A Windows Server 2022 VM with four logical processors ran stable 0.15.0 and an early 0.16.0 build (`deb42bf`) in alternating order. Each cell below shows the median of three one-minute windows, with six ten-second intervals per window. CPU is a percentage of the entire machine. Memory is the private working set in MiB.

| Workload | 0.15.0 CPU | 0.16.0 CPU | 0.15.0 MiB | 0.16.0 MiB |
| --- | ---: | ---: | ---: | ---: |
| Monitoring | 0.369% | 0.349% | 55.92 | 55.63 |
| Minimized | 0.000% | 0.000% | 55.52 | 50.40 |
| Tray idle | 0.000% | 0.000% | 36.45 | 28.43 |
| Monitoring + network helper | 0.657% | 0.671% | 53.95 | 53.61 |
| Monitoring + Home Assistant helper | 0.760% | 0.755% | 53.01 | 53.16 |

The first three rows cover the desktop process. Helper rows include the named helper. The local test broker, physical devices, ambient capture and kernel drivers are outside these totals. A zero means the sampled counters recorded no CPU time. The differences are too small or workload-dependent to establish an overall speedup. These measurements predate the diagnostics and reconnection changes. All four profiling jobs passed. The separate packaging job in that run failed on a formatting assumption in the PawnIO staging script, corrected in `f908331`.

To reproduce the hosted workload, run the [candidate workflow](../.github/workflows/candidate.yml) on a same-repository release PR with application changes. It builds both revisions on the same runner for each pair, runs [desktop samples](../tests/Measure-Runner.ps1) and [helper samples](../tests/Measure-HelperRunner.ps1), then prints the measurement records. To recalculate the medians locally, run the following from the repository root.

```powershell
Import-Csv benchmarks/windows-2022.csv | Group-Object Workload, Build | ForEach-Object {
    if ($_.Count -ne 3) { throw 'Expected three trials' }
    [pscustomobject]@{
        Workload = $_.Name
        CPU = ($_.Group.MachineCpuPercent | ForEach-Object { [double]$_ } | Sort-Object)[1]
        MiB = ($_.Group.PrivateResidentMiB | ForEach-Object { [double]$_ } | Sort-Object)[1]
    }
}
```

## Desktop observations

The README reports two short desktop observations of EmberRGB 0.14.5 on a 24-thread Core i7-13700K with 32 GB of RAM and an RTX 4080. The browser demo generates sample data independently. Its gauges do not supply these numbers.

## What was measured

| Process | First observation, MiB | Second observation, MiB |
| --- | ---: | ---: |
| EmberRGB | 49.11 | 50.60 |
| AmbientLite | 17.42 | 19.59 |
| OpenRGB | 1.43 | 1.46 |
| Network helper | 2.36 | 7.42 |
| Home Assistant helper | 1.42 | 1.52 |
| ASUS Com Service (shared) | 0.89 | 0.91 |
| **Combined private resident memory** | **72.62** | **81.50** |
| **Whole-machine CPU usage** | **~0.259%** | **~0.267%** |

The first observation combines 62 and 31 seconds of sampling, weighted by duration. The second covers 20.7 seconds. Totals use values before rounding. The README rounds both memory results to whole MiB and reports approximate CPU usage weighted by duration. The memory range describes those two averages, not peaks or a guaranteed minimum.

Windows raw process counters provided private working set and cumulative CPU time at roughly five-second intervals. CPU use is the difference in process time divided by elapsed time and logical processor count, expressed as a percentage. Private working set counts process-private pages resident in physical memory. Shared pages, kernel drivers, desktop composition and GPU memory are outside that metric.

Only the six processes listed above are included. The shared ASUS service is counted in full. Utilities that remained installed, fan management, external remote-access software and other workloads are outside the total. These observations do not measure gaming performance, a fully enabled installation or the current release on other hardware.

## Reading the comparison

The README links each external figure to its source. SignalRGB's lower figure describes a basic lighting effect with the app minimized. Its upper figure comes from guidance for a particular release. The Synapse report includes the app and associated services. The Armoury Crate and CAM figures are individual user reports. The SyncLight test used two strips, and the TeamViewer estimate is an idle figure published by a competitor.

HASS.Agent and its satellite service averaged about 80 MiB combined on the test PC. The HWiNFO number comes from an [earlier paired measurement](FULL-STACK-COMPARISON.md). The [earlier measurements](RESOURCES.md) also illustrate how results change when the window is hidden or the workload changes.

Published MB and GB values retain their original labels. Sources differ in how they count memory, and some functions still require other software. These numbers cannot establish a percentage saving.

## Repeat the measurement

Open Monitoring, allow startup activity to settle and record the enabled features. Run the [sampling script](../Measure-FullStack.ps1) from Windows PowerShell in the repository root.

```powershell
.\Measure-FullStack.ps1 -Scenario Monitoring -Intervals 6 -IntervalSeconds 5 -AdditionalProcessNames @('atkexComSvc.exe','EmberRGB.CpuSensors.exe') -OutputFile "$env:TEMP\EmberRGB-sample.json"
```

Check the process inventory and incomplete-sample warnings. Select matching processes by name from the report, including any extra helpers running on your machine. The script's default grouping also covers older configurations. Compare like-for-like workloads and use the same memory counter throughout. Repeat with the dashboard visible, hidden in the tray and running screen sync. Keep the same display resolution, capture rate and connected devices for each comparison.
