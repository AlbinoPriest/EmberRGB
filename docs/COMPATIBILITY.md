# Hardware and setup

## Feature requirements

| Feature | Dependency / setup |
| :--- | :--- |
| **Device lighting** | Setup provisions the bundled OpenRGB backend. EmberRGB starts it when needed and connects on the local machine. Existing compatible OpenRGB installations can still be used. Writable devices and effects depend on controller support. |
| **RGB RAM access** | Setup installs the signed PawnIO driver when it is missing. Driver installation requires Windows approval. |
| **Keyboard** | The tested GMMK Pro uses its existing compatible VIA RGB Matrix firmware. Close the VIA configurator before connecting EmberRGB. |
| **Ambient strip** | Open Ambient lighting to connect the bundled companion and choose a physical monitor and strip layout. New profiles start the companion on demand. Upgrades keep saved launch choices. |
| **Desktop fan readings (0.17 candidate)** | Selected NCT67xx, IT86xx/87xx and F718xx chips. Board labels depend on the pinned library. Unknown layouts get numbered channels. |
| **Hardware sensors** | Windows supplies inventory and basic activity. The bundled LibreHardwareMonitor library and helper discover supported Intel and AMD CPU sensors. GPU telemetry uses supported Windows and vendor-driver interfaces. Board coverage varies by firmware. On the Z690 Hero, an optional ASUS Com Service fallback can fill missing coolant and tachometer readings. It is disabled by default. |
| **Per-app network traffic** | Optional one-time helper setup in Preferences. It then runs on demand without repeated elevation prompts. See [app traffic setup](APP-NETWORK.md). |
| **Logitech mouse** | [HID++ read-only telemetry](PERIPHERALS.md) on eligible long-report devices. Protocol fixtures only. |
| **Digital PSU** | [Selected Corsair RMi and HXi USB interfaces](PERIPHERALS.md). RM1000i tested on hardware. |
| **Razer mouse** | Uses the existing Windows HID interface. No separate mouse driver, input hook or Synapse SDK is added. |

Use one configuration app per controller at a time. EmberRGB reports fan and pump readings. Cooling control stays with the existing controller.

## System coverage

Open **Preferences → Monitoring & sensors → Detected hardware** to check inventory, available controls and the source of each reading. When upgrading, refresh the bundled sensor helper through hardware setup to enable the direct board endpoint.

| Configuration | Hardware validation | Limits |
| --- | --- | --- |
| Intel Core i7-13700K, ROG Maximus Z690 Hero, GeForce RTX 4080 | Owner tested startup, telemetry, RGB restoration and resource usage on the desktop. | A locked fan controller can prevent direct RPM reads. The bundled library describes Water In, Water Out and T Sensor. Physical availability depends on the probes and firmware. |
| ASUS ROG Zephyrus G14 GA402RK | Owner tested startup, telemetry, RGB restoration and resource usage on the laptop. | Firmware sensors vary by BIOS. Desktop header mappings do not apply. |
| Other PCs | Windows inventory, supported GPU driver interfaces and device-specific providers are detected at runtime. | Only the capabilities reported on the machine are available. |

These reports cover prior hands-on checks. Newly added recovery logic and direct board channels have fixture coverage and still need physical confirmation. [Sensor implementation](INDEPENDENT-SENSORS.md)

## Tested hardware

Results apply to the hardware and firmware configurations exercised on the reference system.

| Device | Support / limitation |
| :--- | :--- |
| **Glorious GMMK Pro ISO** | Static colour, brightness and Off through verified VIA protocol 11. Keys and side lights share one global zone. The adapter uses runtime lighting commands only. Exact PCB revision and firmware build remain unidentified. |
| **ASUS ROG Maximus Z690 Hero** | Polymo and connected ARGB lighting, including the GPU waterblock, through OpenRGB. Static motherboard colours use a one-shot Direct frame. Physical header names still need individual mapping. |
| **G.Skill F5-6400J3239G16G DDR5** | Both modules detected and static colour visually verified after PawnIO setup. |
| **Razer Viper V3 Pro, wireless** | Battery/charging, current DPI, polling and sleep controls. DPI stages and low-battery threshold are read-only. Power-cycle persistence and long-duration behavior need further verification. |
| **Robobloq monitor strip** | Owned by AmbientLite for screen sync and static lighting; excluded from the OpenRGB lighting writer. |
| **ASUS ROG Strix RTX 4080 onboard RGB** | The original LEDs are disconnected on the reference system. A newly eligible OpenRGB controller starts unselected. |
| **ASUS PG34WCDN Aura** | The direct-HID path remains a research prototype. SDK availability depends on what OpenRGB reports. |
| **Stream Deck MK.2** | Detected on the reference system. Generic SDK colour control depends on a compatible writable mode and explicit selection. |

See [device verification](VERIFICATION.md), [mouse details](MOUSE.md) and [live controls](LIVE-CONTROLS.md).

