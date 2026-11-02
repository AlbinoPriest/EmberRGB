# Display controls

The Displays page replaces everyday resolution, refresh-rate and HDR controls. It is implemented against Windows APIs, without incorporating HRC or HDRTray code.

Select a connected display, select a Windows-advertised mode, then choose **Try display mode**. Keep the picture within 15 seconds or it reverts. A separate short-lived rollback process protects the change if the desktop UI exits or stops responding; it exits after confirmation. Its fallback deadline is 18 seconds after the mode is applied, or immediately after the parent process exits. No permanent display service or polling loop is added.

Profiles save a verified current mode and, where available, its HDR preference. They belong to the monitor's Windows device path rather than its changing DISPLAY number. Profiles never apply automatically at startup. Disconnected displays do not receive writes. Duplicated/clone displays must first be changed to Extend in Windows before independent controls are available.

HDR uses Windows' separate HDR support and user-state fields. The toggle controls the user's HDR preference; the status separately checks the active colour mode and says when HDR is requested but not active. If this API is unavailable, the page reports the limitation and disables HDR control instead of interpreting generic advanced colour/ACM as HDR. HDR changes are read back and protected by the rollback helper. Display mode readback is checked again when Keep is pressed; an unexpected change to another monitor's mode, position or rotation prevents confirmation.

The target 3440 × 1440 at 360 Hz is offered only if Windows advertises it for the selected monitor. Enumerated GDI refresh rates are integer Hz; fractional rates are represented using Windows' integer mode value. Changing refresh rate does not adjust game frame-rate limits.

Stored profiles are in `%LOCALAPPDATA%\EmberRGB\display-profiles.xml`. Temporary rollback snapshots are local and removed after completion. No monitor serial numbers are shown in the page or sent over a network.

The Keyboard shortcuts expander assigns optional Ctrl+Alt+letter/digit shortcuts to a saved profile or a display's HDR toggle. Conflicts are reported; existing OS/app bindings are not replaced. Shortcuts stay inactive unless explicitly assigned. The tray's collapsed Displays section exposes a main-display HDR toggle and saved profiles. HDR targets the current Windows primary display after a fresh capability read; unsupported controls report the limitation. Profile changes open Displays for confirmation.

After a display event settles and any Keep/Revert transaction finishes, EmberRGB coordinates a clean restart of its owned companion so the existing AmbientLite engine reads fresh display bounds. It preserves the runtime running/paused state and saved options, waits for the previous process to exit, and never starts a second capture worker. A brief lighting interruption is possible; if the paused engine has Turn off on exit enabled, its old held frame may turn off until lighting resumes. An engine outside this installation or a standalone instance is not terminated; the page instead asks for a reconnect/reopen. Capture recovery after actual changes is an acceptance test, not yet a verified hardware claim.

## Verification boundaries

Automated tests use a fake backend to check validation, confirmation, rollback, failed rollback retaining guard protection, external changes and snapshot serialization. Read-only inventory verifies native struct layout and actual advertised modes. Real mode/HDR changes, timeout rollback, forced-UI-exit recovery, sleep/resume and capture recovery require user-present device testing before removing HRC/HDRTray. A read-only inventory is not proof that a mode can be applied successfully.

Native definitions were checked against Microsoft's SDK metadata: https://github.com/microsoft/win32metadata/blob/main/generation/WinSDK/RecompiledIdlHeaders/um/wingdi.h

Windows mode-change API: https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-changedisplaysettingsexw
