# Hardware and setup

## Connect the features you use

| Feature | Dependency / setup |
| :--- | :--- |
| **Device lighting** | Setup provisions the bundled OpenRGB backend. EmberRGB starts it when needed and connects on the local machine. Existing compatible OpenRGB installations can still be used. Writable devices and effects depend on controller support. |
| **RGB RAM access** | Setup installs the signed PawnIO driver when it is missing. Driver installation requires Windows approval. |
| **Keyboard** | The tested GMMK Pro uses its existing compatible VIA RGB Matrix firmware. Release VIA's configurator while EmberRGB owns the lighting interface. |
| **Ambient strip** | Open Ambient lighting to connect the bundled companion and choose a physical monitor and strip layout. New profiles start the companion on demand. Upgrades keep saved launch choices. |
| **Hardware sensors** | Windows supplies inventory and basic activity. The bundled LibreHardwareMonitor library and helper discover supported Intel and AMD CPU sensors. GPU telemetry uses supported Windows and vendor-driver interfaces. Board coverage varies by firmware. The current Z690 Hero coolant and tachometer fallback still uses ASUS Com Service. |
| **Per-app network traffic** | Optional one-time helper setup in Preferences. It then runs on demand without repeated elevation prompts. See [app traffic setup](APP-NETWORK.md). |
| **Razer mouse** | Uses the existing Windows HID interface. No separate mouse driver, input hook or Synapse SDK is added. |

Use one configuration app per controller at a time. EmberRGB keeps lighting separate from fan, pump and thermal control.

## Tested hardware

These results describe the test PC, rather than a general compatibility list.

| Device | Support / limitation |
| :--- | :--- |
| **Glorious GMMK Pro ISO** | Static colour, brightness and Off through verified VIA protocol 11. Keys and side lights share one global zone. Runtime lighting only; no flashing, keymap or EEPROM writes. Exact PCB revision and firmware build remain unidentified. |
| **ASUS ROG Maximus Z690 Hero** | Polymo and connected ARGB lighting, including the GPU waterblock, through OpenRGB. Static motherboard colours use a one-shot Direct frame. Physical header names still need individual mapping. |
| **G.Skill F5-6400J3239G16G DDR5** | Both modules detected and static colour visually verified after PawnIO setup. |
| **Razer Viper V3 Pro, wireless** | Battery/charging, current DPI, polling and sleep controls. DPI stages and low-battery threshold are read-only. Power-cycle persistence and long-duration behavior need further verification. |
| **Robobloq monitor strip** | Owned by AmbientLite for screen sync and static lighting; excluded from the OpenRGB lighting writer. |
| **ASUS ROG Strix RTX 4080 onboard RGB** | The original LEDs are disconnected on the test PC. A newly eligible OpenRGB controller starts unselected. |
| **ASUS PG34WCDN Aura** | The direct-HID path remains a research prototype. SDK availability depends on what OpenRGB reports. |
| **Stream Deck MK.2** | Detected on the test PC. Generic SDK colour control depends on a compatible writable mode and explicit selection. |

See [device verification](VERIFICATION.md), [mouse details](MOUSE.md) and [live controls](LIVE-CONTROLS.md).

