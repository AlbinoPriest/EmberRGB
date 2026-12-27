# Windows stack benchmark

Collect the same Windows counters for each build and workload. The collector reads running processes and writes one JSON report containing raw samples and per-window summaries. It runs in PowerShell 7 on Windows and does not start, stop, or configure applications or devices.

## Run a paired comparison

1. Use the same PC, Windows build, drivers, power plan, displays and refresh rates, connected devices, and RGB configuration. Keep the same sensor count, polling intervals, FPS cap, and network integrations. Document the app version and helper versions with any configuration differences that are part of the comparison. Confirm the configured workload is working.
2. Select one repeatable scenario per pair. For tray idle, close the main window to the tray and leave controls untouched. For monitoring, open the same view at the same size. For static RGB, use the same devices, brightness, and color. For screen sync, use the same content, displays, capture area, and frame rate. Warm up each setup for the same fixed time, such as two minutes, before collecting.
3. Keep unrelated work fixed, including background services, Stream Deck, remote access, recording and overlays. If either configuration relies on an extra executable outside the built-in groups, pass its exact process name via `-AdditionalProcessNames` in both runs. Record the expected process list for each configuration. Inspect it against the report because a missing helper can make a configuration appear cheaper to run.
4. Collect three consecutive five-minute windows per scenario and build using the same options. For higher confidence, repeat the pair in reverse order. Save each run under a unique filename. Leave the machine and workload in the selected state until the command finishes.

Run from the repository root. Start the intended build and prepare the workload before each collector invocation.

```powershell
./benchmarks/Measure-Stack.ps1 -Build 0.14.5 -Scenario tray-idle -Windows 3 -OutputPath ./tray-idle-0.14.5.json
./benchmarks/Measure-Stack.ps1 -Build 0.16.0 -Scenario tray-idle -Windows 3 -OutputPath ./tray-idle-0.16.0.json
./benchmarks/Compare-Stack.ps1 -Baseline ./tray-idle-0.14.5.json -Candidate ./tray-idle-0.16.0.json |
    Format-Table Window, Group, Metric, Baseline, Candidate, Delta
```

The collector defaults to one 300-second window with a snapshot every five seconds. Adjacent windows share a boundary snapshot. Use `-WindowSeconds` and `-SampleSeconds` for smoke tests only. Report individual windows, their spread, and all required helper groups when publishing a comparison. The comparator checks the scenario, window settings, Windows build, logical CPU count, and process patterns. Verify the rest of the matched conditions manually.

## Read the data

| Metric | Windows raw counter and calculation |
| --- | --- |
| CPU seconds | `Win32_PerfRawData_PerfProc_Process.PercentProcessorTime` difference divided by 10 million. |
| CPU percent of machine | CPU seconds divided by provider elapsed seconds and logical CPU count, multiplied by 100. |
| Working set | Mean sampled `WorkingSet` in MiB. Group totals may count shared pages more than once. |
| Private working set | Mean sampled `WorkingSetPrivate` in MiB. This is resident private memory. |
| Private commit | Mean sampled `PrivateBytes` in MiB. This is private committed virtual memory. |
| Mean busiest GPU engine percent | From `Win32_PerfRawData_GPUPerformanceCounters_GPUEngine`. Divide the per-process engine `RunningTime` difference by provider elapsed ticks, sum usage by engine within the group, take the highest engine value in each interval with paired samples, then average those values. Check `PairedIntervals` against the expected count before interpreting this metric. |

Each sampled process goes into the first matching group. The EmberRGB group includes the main application, Network, Home Assistant, CPU Sensors and Update companions, OpenRGB and AmbientLite. HWiNFO and ASUS Com Service each have a separate group. Include either when the tested setup depends on it. Count the other groups relevant to your comparison as well. If the machine uses a vendor service under a different executable name, include it explicitly.

`Absent` means the collector observed no matching process in that window. `Incomplete` means it observed a process restart, presence in only part of the window, or invalid CPU readings. A process that starts and exits wholly between samples can be missed. Group totals are blank for absent or incomplete groups. Rerun affected windows with stable processes for a steady-state comparison. GPU provider failures and insufficient paired samples are visible in the report. Blank GPU data cannot establish zero utilization. GPU engine figures describe the observed process groups and do not capture driver, compositor, system-wide GPU load, or power consumption.

The report excludes host and user names, command lines, executable paths, actual process IDs, GPU device identifiers, and absolute timestamps. Use public build and scenario labels and review any additional executable names before sharing the JSON.
