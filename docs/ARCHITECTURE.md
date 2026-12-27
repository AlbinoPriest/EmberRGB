# EmberRGB architecture

EmberRGB is an x64 Windows desktop application built with WPF and .NET Framework 4.8. The window and tray share one desktop process and per-user settings. Device adapters, companion processes and privileged helpers have distinct ownership boundaries.

```mermaid
flowchart LR
    subgraph Desktop["EmberRGB desktop process · standard user"]
        Shell["WPF window and tray"]
        Lighting["LightingHub and live controls"]
        Ambient["Ambient controls"]
        Monitoring["Monitoring and System specs"]
        Displays["Display transactions"]
        Settings["Per-user settings"]
        Shell --> Lighting
        Shell --> Ambient
        Shell --> Monitoring
        Shell --> Displays
        Shell --> Settings
    end

    Lighting -->|"SDK on loopback"| RGB["OpenRGB backend"]
    RGB --> Controllers["RGB controllers"]
    RGB --> PawnIO["Signed PawnIO driver"]
    Lighting -->|"VIA raw HID"| Keyboard["Compatible keyboard"]
    Shell -->|"Windows HID feature reports"| Mouse["Supported mouse"]
    Ambient -->|"Same-user named pipe"| Companion["AmbientLite"]
    Companion --> Strip["Capture and ambient strip"]

    Monitoring --> Windows["Windows counters and GPU driver telemetry"]
    Monitoring -->|"Read-only local pipes"| Sensors["Protected sensor service"]
    Sensors --> PawnIO
    Monitoring -->|"On-demand local pipe"| Traffic["Optional ETW collector"]
    Displays --> Rollback["Short-lived rollback process"]
    Shell -->|"Owner-only local pipe"| Bridge["Optional Home Assistant service"]
    Bridge -->|"MQTT"| Broker["Configured broker"]
```

## Device ownership and writes

- **OpenRGB.** Reuse the backend for controller detection, driver access and device quirks. The SDK client connects to `127.0.0.1:6742` and requests the version 2 wire format. The backend adds a process, so resource comparisons include it. [Resource measurements](RESOURCES.md)
- **Target identity.** Before applying a lighting edit, resolve the device by stable identity and validate its current zone layout. SDK indices can change after enumeration. Bound packet lengths and timeouts, validate mode and colour readback, and record visible output separately in hardware testing. The tested Z690 Hero uses a one-shot Direct frame for motherboard headers. Its tested DIMMs use hardware Static.
- **Direct HID.** LightingHub skips the VIA adapter when the SDK already lists the keyboard. VIA protocol 11 access uses the exclusive vendor-defined raw-HID collection and allows only version queries and runtime RGB Matrix controls. The verified GMMK Pro ISO has one global zone. USB release `0001` and a zero firmware-version reply leave the exact PCB and firmware revision unresolved. The Razer adapter uses short-lived Windows HID feature-report handles, validates replies and sends each write once. [Mouse](MOUSE.md)
- **Persistence.** Lighting commands change runtime state. Software presets and opt-in per-zone restoration are stored in `%LOCALAPPDATA%\EmberRGB\settings.json`. Restoration retries missing saved targets within a bounded window. The device adapters omit OpenRGB SaveMode and VIA EEPROM writes. [Live controls](LIVE-CONTROLS.md)
- **AmbientLite.** The pinned companion owns screen capture and strip output. EmberRGB uses versioned same-user IPC for settings and playback. The ambient strip is excluded from OpenRGB writes. Hidden companion mode still initializes WPF. [Ambient integration](AMBIENT-INTEGRATION.md)

## Monitoring and privilege boundaries

| Component | Boundary |
| --- | --- |
| Monitoring and System specs | Windows counters, PDH and GPU driver interfaces feed the dashboard. Sampling pauses outside the visible Monitoring page. Detail histories hold up to 120 in-memory samples with gaps. Explicit System specs requests fetch cached inventory from Windows and WMI. [Monitoring](MONITORING.md) · [Details](MONITORING-DETAILS.md) |
| Sensor service | Setup provisions the protected service and signed PawnIO for supported low-level reads. The desktop validates timestamped, typed readings over local pipes. Board and firmware support determine source selection. Fan and pump readings are telemetry. [Independent sensors](INDEPENDENT-SENSORS.md) |
| App traffic | A protected, demand-start task runs the optional ETW collector. The collector scopes results to the requesting user and session, pauses tracing with Monitoring visibility and exits when the connection closes. [App traffic](APP-NETWORK.md) |
| Display modes | Apply Windows-advertised modes with timed confirmation. A separate process restores the snapshot on timeout or desktop process exit. [Displays](DISPLAYS.md) |
| Home Assistant | A separately installed virtual-account service handles opt-in MQTT actions. The desktop manages it through local IPC. Permissions are scoped to graceful shutdown and starting an eligible installed RustDesk service. [Home Assistant](HOME-ASSISTANT.md) |
| Updates | A short-lived helper replaces validated per-user application files after a readiness handshake and desktop exit. Setup maintains protected hardware components separately. [Updates](UPDATES.md) |

Normal WPF hardware rendering is the default. Use `--software-rendering` when diagnosing capture compatibility. See [Compatibility](COMPATIBILITY.md) for supported setups and [Verification](VERIFICATION.md) for recorded observations. Bundled dependencies and their licences are listed in [Third-party notices](../THIRD-PARTY-NOTICES.md).
