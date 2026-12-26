# EmberRGB architecture

EmberRGB is a C# desktop application built on WPF and .NET Framework 4.8. The window and tray share settings. Hardware access is split by device and privilege.

| Path | Responsibility |
| --- | --- |
| [Monitoring](MONITORING.md) | Combine Windows counters, driver telemetry and [independent sensors](INDEPENDENT-SENSORS.md) into dashboard readings. |
| [Lighting](LIVE-CONTROLS.md) | Route selected devices to OpenRGB or a supported direct adapter. |
| [AmbientLite](AMBIENT-INTEGRATION.md) | Keep screen capture and strip output in the companion process. |
| [App traffic](APP-NETWORK.md) | Collect per-process traffic through an optional privileged helper. |

## Rendering and device access

Normal WPF rendering is the default. The `--software-rendering` diagnostic option helps with capture compatibility. See [resource measurements](RESOURCES.md) for the impact of running a capture during profiling.

The bundled or existing OpenRGB backend owns supported hardware. EmberRGB uses its public SDK through a single TCP connection to 127.0.0.1:6742. It negotiates the backward-compatible version 2 wire format with the tested protocol 6 server. This reduces dependency and serializer complexity; newer SDK features such as acknowledgements and fine-grained zone mode APIs are not implemented in this first client.

The GMMK Pro ISO is controlled separately through its existing VIA protocol 11 RGB Matrix interface. LightingHub combines it with the OpenRGB devices under the same selection/preset flow. It opens only the vendor-defined raw-HID collection, exclusively; the input collections remain untouched. It avoids opening the VIA adapter if the SDK already lists that keyboard. Busy or incompatible keyboard interfaces are reported while other lighting remains available. The keyboard can also be used if the SDK is unavailable.

Only protocol/version queries and RGB Matrix brightness, hue/saturation and Off/Solid commands are implemented. Packet construction is allowlisted and replies/readback are validated. No keymap, macro, reset, bootloader, custom-save or EEPROM command exists in the adapter. Normal editing does not persist settings to keyboard flash. Static lighting is rendered by the keyboard's firmware, with no continuous host update loop.

The installed keyboard's exact firmware build and PCB revision remain unidentified: USB release 0001 is consistent with QMK rev1 defaults, while its VIA firmware-version field is zero. After this gap was explained, runtime-only control through the verified lighting API was explicitly approved. This does not establish a revision or authorize flashing; revision-specific extensions remain gated on further evidence.

Before every apply, the client resolves the selected device by an identity derived from name, vendor, serial and backend location. It validates the current zone layout, uses bounded packet lengths and I/O timeouts, and checks software mode/colour readback. An ID change must not silently target another device. SDK readback is not electrical or visual proof; physical observations are documented separately.

Static motherboard colours use a one-shot Direct update because the test PC's Polymo responded to hardware Static while its ARGB headers did not. RAM uses hardware Static. No SaveMode command or EEPROM/flash commit is issued. Hardware retention across closing the backend, power loss and sleep is not yet proven.

## Alternatives and tradeoffs

| Option | Advantages | Costs and limitations |
|---|---|---|
| Direct native adapters for every device | No general-purpose backend process; tight control of supported commands | Reimplements detection, protocols, low-level access, reconnect behaviour and quirks. RAM/GPU access may still require privileged code and a driver. The first prototype demonstrated this maintenance cost. |
| OpenRGB SDK plus native interface — chosen | Reuses mature hardware support; local interface can remain independent; no duplicate device owner | Additional process/service and dependencies; combined resource usage must be measured. Hardware limitations remain. Runtime backend disconnects and index changes need careful handling. |
| Linking or forking OpenRGB into a new native executable | Potential future single-process packaging and tailored detection | Significant C++/Qt integration/build work, upstream merge burden and GPL source-distribution obligations. Resource savings are unmeasured. |
| SignalRGB plugin engine | Broad existing device support | Would retain the dependency this app aims to replace; redistribution/reuse cannot be assumed from locally installed plugin files. They were inspected read-only, not copied into this project. |

OpenRGB is GPL-2.0 software. This project uses GPL-2.0-or-later consistently because protocol/adaptor implementation draws from its source. Required notices and source references are retained. A future bundle must include licenses and corresponding source for the exact distributed components; a private protocol connection does not remove obligations for copied code. The current package does not redistribute OpenRGB or PawnIO.

PawnIO is a persistent kernel driver used by OpenRGB for motherboard SMBus RAM access. Its official signed installer was checked before installation; the driver was installed with user approval. The unsigned/unrestricted edition was not requested. Only OpenRGB is restarted for detection; ASUS fan services and thermal settings are outside this app.

Do not add a second service merely to wrap OpenRGB. Do not let a direct adapter and OpenRGB own the same controller. The VIA handle is released by Disconnect or Quit; close VIA's configurator before connecting it. The monitor adapter can be integrated later only with explicit ownership coordination. AmbientLite's Robobloq strip remains excluded from EmberRGB writes. Optional AmbientLite integration belongs to Phase 3 and must reuse its colour output rather than create another capture pipeline.

References: [SDK](https://openrgb.org/sdk.html), [SMBus setup](https://github.com/CalcProgrammer1/OpenRGB/blob/master/Documentation/SMBusAccess.md), [PawnIO](https://pawnio.eu/).

## Mouse configuration

Phase 2 uses an in-process Windows HID feature-report adapter for the verified wireless Viper V3 Pro, independently of OpenRGB. Native reads/writes succeeded with the existing Windows driver and no input stream or additional service. Handles close after manual refresh/apply. Known Synapse configuration clients block access; shared HID access cannot guarantee exclusion of arbitrary clients. Protocol commands derived from GPL-2.0-or-later OpenRazer retain attribution under the existing project license. See [mouse architecture, supported features and limitations](MOUSE.md).

## Unified controls and companion engine

The 0.5.0 sidebar adds Ambient lighting through a versioned same-user named pipe. AmbientLite remains a separate native process/repository and the sole owner of its strip and capture pipeline. The full package bundles a pinned MIT companion with retained notices. Hidden companion mode still initializes WPF; no memory savings or headless runtime is claimed. See [integration design and limits](AMBIENT-INTEGRATION.md).

## Process monitoring and responsive shell — 0.7.0

Native PDH supplies process CPU/private resident memory and GPU engine counters; the dashboard groups related executables and retains existing three-second process sampling. Per-app TCP/UDP accounting is an optional, separately elevated, bounded local ETW collector, with no installed service or driver. It is disabled at startup and pauses tracing with dashboard visibility. See PROCESS-DETAILS.md for IPC, permission and accounting limits. The main WPF app uses WindowChrome for its integrated caption and changes layout at width breakpoints; it does not add a web runtime.

## Detail windows and system inventory — 0.8.0

Owned WPF detail windows reuse the existing Monitoring sampler. Histories are bounded to 120 samples, include gaps across pauses/unavailable sources and are kept only in memory. Detail windows close on hide/minimize, page changes and Quit. System specs reads cached, explicit WMI fields only when opened/refreshed, on a background task; System.Management is an existing .NET Framework component. No inventory loop, external library, additional driver or service was added. Sensor selection separates regular core clocks from effective/bus/ring clocks and pairs power readings by PSU source. See MONITORING-DETAILS.md for measurement definitions.
