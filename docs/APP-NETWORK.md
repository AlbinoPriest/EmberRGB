# Automatic app traffic

Preferences → Sensor settings → **Enable automatic app traffic** performs a one-time Windows setup when required, then remembers the enabled choice. Future EmberRGB launches start the collector without a UAC prompt. **Stop app network details** stops it and remembers Off. Ordinary startup never launches an installer or falls back to requesting elevation. If setup is missing or the collector fails, adapter totals remain available and Preferences offers a retry with an explanation.

Setup must be approved with the same Windows administrator account that runs EmberRGB. Alternate administrator credentials for a standard account are currently unsupported. The main app stays unelevated. No password, driver, Windows service or boot/logon task trigger is installed.

## Protected helper

Windows kernel network tracing needs elevated access. Setup copies the standalone helper to `%ProgramFiles%\EmberRGB\Network\EmberRGB.Network.exe` and makes the directory/file administrator-owned, with ordinary users limited to read/execute. Redirected paths are rejected. The scheduled task `EmberRGB.Network.<current-user-SID>` has one fixed executable/argument action, uses the current interactive account at highest privilege, and grants that user read/run rights without task modification rights. It accepts no executable path or caller-supplied task arguments. The binary has no plugin/configuration loading surface.

The demand-start helper accepts a bounded random session-pipe name and a verified same-session client PID through a same-user broker pipe. The app verifies the helper's protected executable path and Windows session; the helper verifies the session pipe's server PID. Remote/network pipe access is denied. Protocol commands only start/pause/read local counters; they cannot run programs or change network settings. An unclaimed broker exits after twenty seconds.

Only TCP/UDP byte counts attributed to process IDs are read. Packet payloads, endpoints, URLs and browsing history are neither captured nor logged. Local and VPN traffic is included, so app totals can differ from physical adapter totals. Unsupported events or lost samples remain unavailable rather than being estimated from file I/O.

The ETW collector pauses while Monitoring is hidden, minimized or another sidebar page is open. Detail pages count as Monitoring. The helper connection remains available for quick resume and closes when EmberRGB exits. No second collector is started by opening a graph. Preference state and protected setup are separate: ordinary app updates preserve setup; this broker protocol can be reused without elevating for each UI update.

## Removal

Stopping app traffic in Preferences prevents demand-start on later launches. To revoke the persistent task, quit EmberRGB and run the installed protected helper with `--remove <current-user-SID>` from an elevated shell, or delete that task in Windows Task Scheduler as administrator. The setup does not store credentials. Its protected Network folder can then be removed as administrator after the helper exits. The usual per-user app uninstall does not silently request elevation or remove shared protected files.

Task behavior follows Microsoft's [task security contexts](https://learn.microsoft.com/en-us/windows/win32/taskschd/security-contexts-for-running-tasks), [registration and principal ACL flags](https://learn.microsoft.com/en-us/windows/win32/taskschd/taskfolder-registertaskdefinition), and [demand-start API](https://learn.microsoft.com/en-us/windows/win32/taskschd/registeredtask-run).
