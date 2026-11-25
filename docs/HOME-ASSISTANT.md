# Home Assistant and RustDesk

EmberRGB provides an optional, local Windows bridge for graceful shutdown and preparing an installed RustDesk service. The desktop page does not install or enable this bridge automatically. RGB, monitoring, displays and ambient lighting work without it.

## Current implementation and verification

- Native Home Assistant page, protected helper installation, broker configuration, live permission switches, explicit refresh and a cancellation action that remains accessible while the page is open. Permissions save only their own flags; they do not commit an unfinished broker/password draft. Failed or unconfirmed saves are distinguished from confirmed changes followed by a temporary reconnect-status failure.
- One outbound MQTT 3.1.1 connection. TLS certificate validation is enabled by default. Plain MQTT is an explicit option for a trusted private network; it does not encrypt credentials.
- A separate virtual-account Windows service, `EmberRGB.HomeAssistant`. It can operate with the EmberRGB UI closed or before Windows sign-in. On 2 November 2026 the elevated installer successfully installed and started it under its own virtual account; owner-only local control and real broker authentication passed.
- Fixed `shutdown`, `cancel_shutdown` and `prepare_remote_access` actions. No arbitrary executable paths, shell arguments or scripts are accepted over MQTT.
- Generated Home Assistant scripts, MQTT availability and a discovered PC-control sensor with result/request/RustDesk attributes.
- Read-only discovery on this PC verified the existing `RustDesk` service is running automatically and its executable is protected at `C:\Program Files\RustDesk\RustDesk.exe`. This does not verify unattended authentication or a working phone connection. TeamViewer and HASS.Agent were not modified.
- Tests cover command expiry, duplicates, retained messages, fixed-action permissions, durable receipts across restart, local cancellation, password redaction/protection, MQTT handshake, HA birth subscription, pre-SUBACK delivery, QoS 1 acknowledgements, oversized packets and a silent connection closing through the watchdog. Tests use a loopback fake broker and fake system actions; they do not shut down the PC or start/stop real services.

Live acceptance on 2 November 2026 also verified MQTT discovery in Home Assistant, a non-retained RustDesk preparation request, duplicate rejection, and execution of the new Wake PC & prepare RustDesk script while the PC was already online. The existing wake button was matched to the active Ethernet adapter. No shutdown or real RustDesk session was initiated. A real HA template execution caught the platform's random-range bound; request IDs now stay within that bound and a regression check covers generated templates.

The protected helper update to 0.13.1 and the live permission switches were also verified: RustDesk permission was turned off and back on through the installed UI, read back from the service, and the HA preparation script passed again afterward. Credentials were retained and no shutdown was pending.

Service removal, Windows shutdown cancellation, fresh-boot operation, waking an actually powered-off PC and phone remote access remain acceptance tests. HASS.Agent, HRC, HDRTray and TeamViewer remain unchanged until their replacements pass the required lifecycle checks.

## Setup

1. Open Home Assistant in EmberRGB and choose Set up Home Assistant. Windows requests elevation. Setup uses the same Windows account as the main app and installs a fixed helper into `%PROGRAMFILES%\EmberRGB\HomeAssistant`.
2. Expand Connection settings and enter the existing broker host, port and credentials. Use the broker certificate's actual host name for TLS. Credentials are not imported from HASS.Agent automatically. A blank password preserves a previously saved password; Clear the saved password removes it.
3. Enable only the requested actions, enable the connection, and save. Refresh shows the service's current broker/RustDesk status. The helper needs no recurring UAC prompts for normal permitted commands.
4. Give this PC's MQTT account read access to its exact `emberrgb/<id>/command` topic and `homeassistant/status`, and write access to its own availability/state topics plus `homeassistant/sensor/emberrgb_<id>/control/config`. Give the intended HA account permission to publish commands. Do not grant unrelated clients command access.
5. Copy Home Assistant scripts from the app. Add the individual entries to `scripts.yaml`, or place them beneath `script:` in `configuration.yaml` as indicated. Replace the wake-script and discovered-sensor placeholders in Wake PC & prepare RustDesk before using it. Reload scripts through Home Assistant.
6. Test RustDesk preparation first. A result saying service running means the Windows service is running, not that an authenticated remote session has been established.
7. Arrange a supervised shutdown/cancel/wake test, then test after a fresh boot before sign-in. Preserve the old integrations until each used capability passes.

The bridge's private configuration and bounded recent-command receipts live under `%PROGRAMDATA%\EmberRGB\HomeAssistant`. The broker password is DPAPI-protected with machine scope and the directory grants access only to administrators, SYSTEM and this virtual service account. The UI receives redacted settings through an owner-only, local named pipe whose server PID is checked against the Windows service. Credentials do not appear in MQTT discovery, exported scripts or status messages.

The helper has its own version readback. The page offers Update helper only when the protected service is below the minimum compatible version. UI-only updates do not require a service reinstall; desktop 0.13.2 remains compatible with helper 0.13.1. Updating it requires one new elevation approval; the regular app updater does not silently overwrite an elevated service.

Once setup has loaded the helper's authoritative settings, the Available actions switches save immediately. Editing broker details is a separate Save connection operation. Setup/repair controls are kept inside connection settings when the helper is healthy. The 0.13.1 control reply explicitly acknowledges whether a configuration operation succeeded; a lost reply disables permission edits until refreshed instead of pretending the old settings are still active.

## Phone controls

Use the generated scripts as Home Assistant dashboard actions. The shutdown script requires an explicit `confirm_shutdown: true` input, defaulting to false. Add a confirmation dialog to the dashboard button too:

```yaml
type: button
name: Shut down PC
icon: mdi:power
tap_action:
  action: perform-action
  perform_action: script.emberrgb_shutdown_pc
  data:
    confirm_shutdown: true
  confirmation:
    text: Shut down this PC? Unsaved apps will not be forced closed.
```

The dialog applies to that button. Other automations must explicitly supply `confirm_shutdown: true`; without that input the script stops before publishing a shutdown command. Do not put shutdown into unattended automations until that behaviour is intentional.

Wake is performed by Home Assistant or the existing verified wake automation. An off PC cannot receive an EmberRGB MQTT command. Confirm the NIC/UEFI configuration and test sleep, hibernation and full shutdown separately. The generated Wake & prepare script waits at most two minutes for the bridge's Connected state, then requests RustDesk preparation. It deliberately contains placeholders for the existing wake script and discovered entity rather than inventing entities for this installation.

Each action message contains a unique ID, an issued timestamp and a short expiry. The copied scripts create those values when executed. Retained commands, stale/future timestamps and duplicated IDs are rejected. MQTT commands have no persistent offline queue, and the subscription uses a clean session. Recent receipts are flushed to protected storage before performing an action, preventing QoS redelivery after a service restart from executing the same request twice during its valid lifetime.

## Shutdown behaviour

Windows receives a graceful shutdown request with a 30-second warning and no forced app closure. Cancel pending shutdown remains available on the Home Assistant page and through the generated cancellation script. An expired cancellation window or a blocked application is reported without claiming the PC has powered off. MQTT offline is service availability, not proof of physical power state.

Helper repair/removal refuses to proceed while the running bridge reports a pending cancellation window. An unexpected service crash during that window is not a guarantee of cancellation; keep the Windows warning in mind during initial tests.

## RustDesk boundary

RustDesk stays a separate installed client/service with its own authentication, phone app and update lifecycle. EmberRGB verifies the fixed `RustDesk` service executable is an administrator-protected, non-redirected Program Files installation, then starts that service only if stopped and explicitly permitted. It never changes the unattended password, server configuration or startup policy, and never automatically stops a possibly active session.

The initial implementation uses the existing automatic-service configuration. A lower-idle on-demand policy is a later measured experiment, not a promised resource saving. The service adapter does not have a trustworthy active-session API, so there is no automatic shutdown timer for RustDesk and no misleading Ready to connect guarantee. Opening the phone app remains a separate user action; no deep-link behaviour has been assumed.

Use an appropriate trusted VPN or RustDesk rendezvous/relay configuration. A self-hosted relay, if later desired, belongs on an always-on host rather than the PC being awakened. EmberRGB adds no inbound Internet listener and does not host a remote-desktop server.

## Service permissions, maintenance and rollback

The bridge runs as `NT SERVICE\EmberRGB.HomeAssistant`, rather than SYSTEM. Setup grants that account local shutdown privilege and, for a verified installed RustDesk service, query/start permission. It receives no arbitrary service-control or command-execution interface. The installer rejects redirected directories, hard-linked files, unexpected owners and writable pre-existing helper trees, creates directories with protected ACLs, and validates again before overwriting files.

Do not disable HASS.Agent until its actual HA entity/automation mappings and satellite commands have been audited. Switch the intended shutdown button to the new script without leaving two shutdown consumers for one command. Keep existing Wake-on-LAN working. Retire TeamViewer only after real RustDesk access succeeds from the phone outside the home network and after a cold boot. Installation does not perform any of those migrations automatically.

To remove the bridge, disable the connection first and run its packaged helper elevated with `--remove <Windows-user-SID>` as the owning account. This stops/deletes only the EmberRGB bridge service; protected saved configuration is retained for deliberate cleanup/rollback. It does not uninstall RustDesk or change existing integrations. Privilege/ACL cleanup of the now-unused service SID is not currently automated; a future fully verified uninstaller should remove those grants as well. Record this limitation before distribution beyond the current preview.

## Resources and licences

No resource-saving claim has been verified for the new bridge. Measure its working set, private commit and CPU time together with the UI, sensor provider, OpenRGB, AmbientLite and RustDesk. Include connected/disconnected broker states, visible/minimized UI and remote-session workloads. The bridge uses one connection, a 15-second keepalive, a monotonic response watchdog and bounded reconnect delays; the page refreshes on demand without a polling timer.

The small managed MQTT client is part of EmberRGB; no additional broker or web runtime is bundled. RustDesk is an independent AGPL-3.0 project and is not redistributed or linked into EmberRGB. Review its licence and attribution before any future code reuse or bundling.

- [Home Assistant MQTT](https://www.home-assistant.io/integrations/mqtt/)
- [Home Assistant Wake-on-LAN](https://www.home-assistant.io/integrations/wake_on_lan/)
- [RustDesk Windows client](https://rustdesk.com/docs/en/client/windows/)
- [RustDesk service deployment](https://rustdesk.com/docs/en/self-host/client-deployment/)
- [RustDesk source and licence](https://github.com/rustdesk/rustdesk)
