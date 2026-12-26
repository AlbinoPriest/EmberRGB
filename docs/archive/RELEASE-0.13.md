# 0.13 preview: monitoring, displays and connected PC controls

Monitoring retains its layout and adds active RAM transfer rate, dedicated allocated VRAM, negotiated network link speed and per-volume free space. Unsupported secondary readings collapse. No extra sampling timer or sensor provider is added.

Displays provides native per-monitor mode and HDR controls, saved profiles, optional global shortcuts, tray HDR/profile access, confirmation and independent rollback protection. Main-display readback on the test PC is 3440 × 1440 at 360 Hz. The user deferred live display-switch/HDR tests; no real display settings have been changed as part of this increment.

Home Assistant has a separate optional virtual-account bridge, protected setup and credentials, fixed power/RustDesk actions, expiring requests and durable duplicate suppression. RustDesk remains separately installed and handles actual sessions. Live testing verified installation, owner-only control, existing-broker authentication, HA discovery, the HA script-to-broker-to-RustDesk service path, duplicate rejection and the unconfirmed-shutdown gate. No shutdown or phone remote session was initiated. Existing HASS.Agent actions, HRC/HDRTray startup and TeamViewer remain unchanged pending lifecycle acceptance.

0.13.1 tightens configuration acknowledgements and immediate permission changes. Unknown save outcomes disable edits until refreshed; failed status polling after a confirmed save does not pretend to undo it. Generated Home Assistant request IDs respect its Jinja sandbox bound. Shutdown scripts require an explicit confirmation input.

Validation includes the existing twenty suites plus monitoring refinements, display transactions/layout, Home Assistant transport/actions and combined shell checks. The display suite has 21 checks and the Home Assistant suite has 44 checks, including a loopback MQTT broker and fake action tests. Compact and expanded pages were rendered at the supported minimum sizes and reviewed independently.

For the first upgrade from 0.12.x use the complete local installer; its previous update allowlist cannot accept the new optional helper file. The desktop installer remains per-user and unelevated. Home Assistant service installation or update is a separate elevated operation. Do not remove the previous control apps until real display, shutdown/cancel/wake and cold-boot/phone tests pass.

See [Displays](../DISPLAYS.md), [Home Assistant](../HOME-ASSISTANT.md), [monitoring definitions](../MONITORING-DETAILS.md) and [resource measurements](../RESOURCES.md).
