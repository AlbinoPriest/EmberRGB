# Windows mice and touchpads

The Mouse page reads present Windows mouse-class devices and HID Precision Touchpad collections on demand. HID product strings are matched to the exact device instance. Windows can identify a USB receiver without identifying the paired mouse. Quick Access displays the detected product or a device count and omits unsupported polling and battery controls.

Windows pointer speed is scoped to the current user and is distinct from device DPI. Changing it uses the standard SystemParametersInfo mouse-speed settings, checks the current value before saving, and verifies the result. A Bluetooth mouse can display its Windows-reported battery when it belongs to a single identifiable container. The app reads the existing OS property without opening a Bluetooth radio connection. Missing battery information stays unavailable. [SystemParametersInfo](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-systemparametersinfow) · [Windows battery property](https://learn.microsoft.com/windows/win32/properties/props-system-devices-batterylife)

## Viper V3 Pro wireless adapter

Tested receiver: USB VID 1532 / PID 00C1, USB release 0101, firmware response 1.14. The mouse is connected wirelessly. Wired PID 00C0 and other Razer models are not enabled.

## Architecture

Use a small in-process adapter with Windows `HidD_SetFeature` / `HidD_GetFeature`, researched from [OpenRazer](https://github.com/openrazer/openrazer/tree/477f4d6d3ab7e9deb6310d5bd3742560c5cbe80d/driver). This was selected after successful reads and writes on Windows. It adds no service, polling timer, web runtime or driver package. OpenRGB remains the RGB backend; it is not used for mouse configuration. Linux OpenRazer itself cannot serve as the Windows backend. Its GPL protocol adaptations fit EmberRGB's GPL-2.0-or-later distribution; notices are retained.

Windows exposes a 91-byte feature report on interface 0's mouse collection. A shared handle with zero desired access successfully exchanges settings without opening an input stream or requesting exclusive mouse input. The Windows HID driver continues handling input. The adapter does not call ReadFile, install a filter, capture input, change mappings or replace drivers. See Microsoft's [feature report API](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/hidsdi/nf-hidsdi-hidd_getfeature).

Each manual refresh/apply runs on a worker, with a handle scoped to that operation. Commands use transaction 0x1F and an initial 60 ms command/response gap, matching the wireless model's OpenRazer path. Full fixed-length framing, checksum, status, command identity and payload size are checked. Busy is not accepted as confirmed success. Version 0.4.1 makes at most three query attempts, waiting 60/120/180 ms, for corrupt, mismatched, busy or timed-out replies. Every accepted reply must still pass validation. Setting writes are sent once; only their acknowledgement GETs may be repeated, up to three times. Permanent command failures are not retried. Optional battery, charging, stage and threshold failures add an unavailable note without disabling verified core settings. DPI/idle bounds and a six-rate polling allowlist are enforced before writes. Polling uses extended class 00 / command C0 (read) and 40 (write), with divisors of 8000 and both storage selectors 0/1, rather than the legacy divisor-of-1000 command. A 150 ms settle follows the rate change before querying. The read declares one data byte but returns its divisor in argument 1; the fixed 80-byte argument region is retained for this documented protocol quirk.

A local named mutex prevents cooperating EmberRGB processes from overlapping complete control sessions, including multi-query snapshots and settings/readback sequences. It cannot exclude third-party software on a shared Windows collection. Close Synapse before configuring. Known Synapse configuration processes cause the adapter to refuse connection; unknown clients are not detectable reliably. No services are stopped automatically. Apply reads settings again and refuses to overwrite settings that changed since the UI snapshot; writes/readback are serialized by the app. A disconnect/resume invalidates the snapshot and requires a manual refresh. A partially failed multi-setting apply reports that some values may have changed.

## Verified and limited features

| Feature | Observed result | Remaining work |
|---|---|---|
| Battery | Raw 189/255, approximately 74%, not charging | Compare estimate/charging transitions during real use; no continuous polling |
| Current DPI | Initial 800/800; 900/900 write/readback passed; original restored | Other DPI values and independent-axis physical behaviour |
| DPI stages | Five stages, active index 2: 400, 800, 1600, 3200, 6400 on both axes | Stage edits/storage/selection not exposed; table was unchanged by current-DPI test |
| Wireless polling setting | Initial 2000 Hz; 1000/2000 writes and readback passed | Actual input report frequency, 125/500/4000/8000 hardware tests and battery/load impact |
| Sleep timer | Initial 180 seconds; 240/180 writes and readback passed | Manual refresh recovered after idle timeouts and a user-confirmed physical wake; exact timed sleep behaviour remains unverified |
| Low-battery threshold | Raw 77/255, approximately 30% | Read-only; source setter clamps to a different range, so no assumed write support or full power-saving equivalence |
| Retention | Changed DPI, polling and sleep read back by an independent process after control handles closed. 900 DPI also read after the EmberRGB process exited | USB/mouse power loss, Windows restart, full Razer-services-off testing |

No button remapping, macros, calibration, sensor tuning, pairing, firmware operations or Synapse feature parity is claimed. The configuration app was absent during testing, but Razer Central and Game Manager background services were running. The adapter has no dependency on their APIs; complete service-off verification is still pending.

## Native flow and checks

Mouse tab: device/firmware/battery card; linked X/Y DPI, polling choices and sleep time; onboard details collapsed by default; fixed Apply card. Editing previews changes. Invalid values disable Apply. No-op Apply is disabled. Refresh discards the draft. Only changed settings are sent, with immediate readback; the UI never saves a second mouse profile or reapplies one at startup.

`MouseTests` checks framing, allowed command construction, rejected ranges/storage selectors, wireless divisors, all response truncations, wrong status/identity/checksum and the polling payload quirk. `MouseProbe` is read-only. `MouseHardwareTest` requires an explicit test-and-restore argument and is not run by packaging. Hardware evidence is device setting readback; it does not prove measured physical DPI, actual USB report cadence or power loss retention.
