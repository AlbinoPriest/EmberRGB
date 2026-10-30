# Process details and compact shell — 0.7.0

Monitoring shows the leading app under CPU, GPU and Memory. Top apps combines related processes by executable name and a small explicit friendly-name mapping; this is not Windows package identity. Show processes exposes individual PIDs. The six columns sort by CPU, GPU, private resident RAM, download or upload. More expands five rows to twelve. Process measurements refresh every three seconds; totals and sensors retain their existing cadence.

CPU uses Windows PDH deltas normalized across all logical processors. RAM is private working set: resident memory unique to the process, excluding shared pages. This differs from the old total-working-set column and does not sum to system memory usage. GPU uses Windows GPU Engine counters: matching engines are summed within an app, then the busiest engine is shown. This can differ from the HWiNFO device-load reading. Unavailable/warming counters show a dash. Protected processes may lack some counters. System and Memory Compression appear in process view but are excluded from app leaders.

## Optional app traffic

Press Enable app details on Network to start the bundled EmberRGB.Network.exe. Windows requires an elevation prompt each new permission session. The main app remains unelevated. Cancelling leaves system adapter totals available and app traffic unavailable; boot never silently enables this collector or raises this prompt.

The helper uses the existing Microsoft-Windows-Kernel-Network ETW provider and reads only PID and byte-count fields for TCP/UDP send/receive events over IPv4/IPv6. It validates the installed event schema first. No packet contents, endpoints, trace files, analytics, service or driver are added. A same-user local pipe authenticates both process endpoints. Counters and IPC have bounded sizes and timeouts. Dropped events invalidate the affected sample instead of claiming accurate zero traffic.

Tracing pauses when Monitoring is hidden, minimized or another page is selected. The small helper stays connected to retain the current permission session, resumes when needed and exits when EmberRGB quits. Stop app network details releases it explicitly. A later enable asks Windows permission again. App totals include local and VPN traffic and use a different sampling interval from physical adapter totals, so they need not match. They are network bytes, not generic process disk/I/O counters.

Independent live localhost tests verified both directions separately for TCP/UDP over IPv4 and IPv6 on the test PC. The delayed pause-acknowledgement/resume race is covered by a deterministic IPC test. The final extended live pause/resume test was cancelled at elevation and remains pending. Long-duration, high-throughput, VPN and crash-recovery testing remains pending. The collector stops rather than accept more than 16,384 distinct process counters in one tracing session; restarting app details starts a fresh session. Helper-on resource cost has not been measured; no saving is claimed for enabling extra tracing.

## Window layout

The integrated 40-pixel header carries the current page, Quick access and native window actions. The minimum window is 720 × 480. Below 1080 pixels the sidebar uses labelled tooltips and icons. Monitoring cards reflow into rows, lighting stacks its device list above its controls, and page content scrolls while apply actions remain available. The process table retains readable column widths with horizontal scrolling at the narrowest sizes. Window size/display preferences remain in use.

Offscreen renders of the production layout were checked at 1240 × 760, 960 × 640 and 720 × 480, plus compact Lighting and Mouse pages. Mixed-DPI transitions, all Windows Snap interactions and prolonged traffic workloads still require validation.

The implementation uses Windows/.NET APIs without an additional third-party runtime. API references: [PDH arrays](https://learn.microsoft.com/en-us/windows/win32/api/pdh/nf-pdh-pdhgetformattedcounterarrayw), [GPU engine accounting](https://devblogs.microsoft.com/directx/gpus-in-the-task-manager/), [ETW properties](https://learn.microsoft.com/en-us/windows/win32/api/evntrace/ns-evntrace-event_trace_properties), [event records](https://learn.microsoft.com/en-us/windows/win32/api/evntcons/ns-evntcons-event_record) and [WindowChrome](https://learn.microsoft.com/en-us/dotnet/api/system.windows.shell.windowchrome).
