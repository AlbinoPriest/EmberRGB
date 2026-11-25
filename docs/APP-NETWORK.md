# Per-app traffic in Monitoring

Choose **Enable app traffic** in Top apps or Preferences. Windows asks for administrator approval once to create a demand-start task and install the collector. Declining leaves the adapter totals available. The enable or retry action remains in the app. Ordinary startup uses only a saved opt-in and never asks for elevation. **Stop app network details** disconnects the collector and saves Off.

## How collection runs

EmberRGB uses the Windows Kernel Network ETW provider to count TCP and UDP send and receive bytes by PID, covering IPv4 and IPv6. Loopback and VPN traffic count toward applications. Physical Ethernet and Wi-Fi adapter totals have a different scope. The helper checks the Windows event schema before tracing. It reads only PID and packet size into interval counters and does not store packets, addresses, browsing history or trace files.

A standard user can approve setup with a separate administrator’s credentials. This installs a fixed task for the requesting account, running as the built-in LocalService identity, with read/run permission for that user. The task has no triggers and stores no credentials. Setup authenticates the initiating SID, pipe owner and PID. A same-account administrator’s existing protected interactive task remains usable. The protected executable lives at `%ProgramFiles%\EmberRGB\Network\EmberRGB.Network.exe`.

For the LocalService path the application verifies the local pipe’s service owner before sending its PID. The helper verifies the pipe client PID and Windows identity. Only the caller’s processes in that Windows session can appear in its reply. A process must span a complete sampling window before its totals are available. A retained handle prevents bytes from an exited process being assigned to a reused PID. An observed idle process can show zero. Lost events, new processes and unavailable readings show a gap.

While Monitoring is visible the collector starts one ETW session. On hide or minimize it ends tracing and releases its process handles. Quitting the application closes its one connection and the helper exits. No Windows service, network listener, driver or group-membership change is installed.

## Upgrade and removal

The per-user installer preserves preferences and existing compatible registrations. A clean install starts with app traffic off. During uninstall EmberRGB checks the exact protected task action, owner and access permissions. With approval it removes the current account’s registration and removes the protected executable when the last EmberRGB app-traffic task is gone. Cleanup can also remove a verified task whose executable disappeared. An interrupted cleanup remains available from Setup.

The hosted Windows test uses an actual non-administrator user, the packaged helper and lifecycle binary, and two processes exchanging loopback TCP traffic. It checks their directional rates, rejects a process from the approving administrator’s session, and exercises partial-uninstall cleanup. Native results are recorded by candidate CI in `account-traffic.txt`.

[Task security contexts](https://learn.microsoft.com/windows/win32/taskschd/security-contexts-for-running-tasks) · [ETW session permissions](https://learn.microsoft.com/windows/win32/api/evntrace/nf-evntrace-starttracew)
