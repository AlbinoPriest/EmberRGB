# EmberRGB

A small native Windows lighting app for everyday colours, with the charcoal, warm-white and coral visual language of [AmbientLite](https://github.com/AlbinoPriest/ambientlite) and [SwooshDrop](https://github.com/AlbinoPriest/swooshdrop).

EmberRGB exists to make a handful of RGB controls pleasant to use without a hardware dashboard, accounts, telemetry, analytics or a web runtime. It is a separate project and release. AmbientLite is not modified or bundled.

## Current hardware preview

The current build controls a GMMK Pro ISO through its existing VIA firmware, plus two DDR5 modules and a Z690 Hero through OpenRGB. It includes device and zone selection, a colour wheel, hex entry, curated colours, brightness, named local presets, tray actions and optional start with Windows. This is an incremental Phase 1 preview, not a complete SignalRGB replacement.

| Device | Observed result on the test PC |
|---|---|
| Two G.Skill F5-6400J3239G16G DIMMs | Both detected after installing PawnIO. OpenRGB reports ENE DRAM at SMBus addresses 0x71 and 0x73, eight LEDs each. Static green visually confirmed. |
| ASUS ROG Maximus Z690 Hero | Polymo responds to hardware Static mode. Connected ARGB lighting responds to a one-shot Direct frame. Both paths tested; the app uses Direct for static motherboard colours. |
| GPU waterblock | Its lighting is wired to a motherboard header and changes through that controller. Exact header-to-physical-device mapping remains to be named. |
| ASUS ROG Strix RTX 4080 onboard controller | Detected, but its LEDs are disconnected because a waterblock is fitted. Excluded from writes in this preview. |
| GMMK Pro ISO, 320F:5044 | Existing VIA protocol 11 RGB Matrix interface verified. Static colour, brightness and Off work; keys/side lighting and normal typing were physically confirmed. One combined lighting zone. Exact PCB revision and firmware build remain unverified; runtime-only VIA control was explicitly approved on that basis. No firmware, keymap, Save or EEPROM commands. |
| ASUS PG34WCDN Aura, 0B05:1D38 | Separate direct-HID prototype reads three LEDs and delivers colour commands. Visual verification incomplete; not exposed in the SDK build. |
| Robobloq monitor strip | Detected by OpenRGB. Excluded from EmberRGB writes because AmbientLite owns this lighting use case. |
| Stream Deck MK.2 | Detected by OpenRGB and excluded from EmberRGB writes. |

The Razer mouse is Phase 2 and is not configured by this build.

## Run

1. Install the official [OpenRGB](https://openrgb.org/releases.html) Windows build. This preview was tested with OpenRGB 1.1, SDK server protocol 6.
2. For RGB RAM, install the official signed [PawnIO](https://pawnio.eu/) driver. OpenRGB needs the appropriate elevated hardware access; the test PC uses OpenRGB's existing Windows service.
3. Keep the SDK listening locally on `127.0.0.1:6742`. Pause competing lighting software. EmberRGB does not start another OpenRGB process or stop services automatically.
4. Run `EmberRGB.exe`. It connects automatically without changing lighting. Select devices, choose a colour and press **Apply colour**. Use **Refresh devices** after releasing access or reconnecting hardware.

## Everyday controls

- One card selects each device. **All** and **Clear** change the selection together; the action card names the targets before applying anything.
- The motherboard's **Choose zones** expander exposes Polymo/ARGB selection. Single-zone devices do not repeat a second checkbox. Detailed controller names and firmware information live in Preferences.
- The bottom **Apply colour** / **Turn off** controls stay visible while device/zone lists scroll. Colour and brightness edits are previews; they do not write to hardware until Apply.
- Named colour choices and saved presets stay on the main screen. Loading a preset restores its preview and device selection, then waits for Apply. Saving opens a small name dialog; an existing name shows **Update preset** and an overwrite notice.
- Unsupported effects are hidden for the current selection. Colour cycle explains its own palette and disables controls it does not use.
- Invalid hex input shows an inline hint and disables Apply, while keeping the hardware connection available.
- **Preferences → Release lighting access** releases the keyboard for VIA. **Back to lighting** returns to the main controls. Ctrl+Enter applies; Ctrl+S opens Save preset.

The SDK connection uses only loopback. The OpenRGB GUI can be closed while its service remains active. Do not edit lighting from multiple SDK clients at once. Disconnecting EmberRGB releases its SDK connection and its keyboard raw-HID handle; OpenRGB continues to own its hardware controllers.

**Keyboard:** close/disconnect the VIA browser configurator while EmberRGB controls its raw-HID lighting interface. Normal typing uses separate HID collections and is not intercepted. The tested profile is GMMK Pro ISO, USB release 0001, raw usage FF60:0061, 33-byte Windows HID reports and VIA protocol 11. Compatible RGB Matrix replies are required before lighting writes. Other profiles/protocols fail closed. Keys and side lights share the firmware's global HSV controls; independent/per-key zones and additional keyboard effects are not implemented. The keyboard remains available when OpenRGB is unavailable, provided its VIA interface can be opened exclusively. Hardware-independent keymaps and input settings are outside this adapter.

The keyboard firmware executes the solid colour. EmberRGB sends a few setting commands on Apply, checks acknowledgements/readback and does not stream frames or poll the keyboard. Closing the connection retained the tested colour. Power-cycle persistence is not claimed: no VIA Save/EEPROM operation is sent. Software presets can reapply the colour; actual restart/sleep recovery testing remains pending. Brightness is normalized by the firmware and may round by one 8-bit step.

**Motherboard zones:** OpenRGB currently reports four addressable zones, each configured to 100 LEDs. These are backend configuration values, not verified physical strip counts or proof that every header is occupied. No header resizing is performed. Use all motherboard zones for the initial switch into Direct mode. Once Direct is active, individual zone updates preserve the backend's other LED colours.

**Effects:** Static colours on the motherboard use one Direct update; EmberRGB does not stream frames or poll lighting continuously. Hardware breathing and colour cycle are exposed only when all selected controllers support them; they remain disabled for motherboard or keyboard selections because only static/off controls are verified there. A controller-wide mode change can affect all its zones, so the preview requires full selection when changing modes. Colour-cycle brightness depends on the controller; RGB scaling only controls modes that accept a colour.

Presets are stored in `%LOCALAPPDATA%\EmberRGB\settings.json` using atomic replacement and a backup. They use device identities, not transient SDK indices. Existing direct-monitor presets are retained but do not silently map to different SDK devices. Device relocation that changes its identity requires reselecting it.

Closing the window keeps the tray controls available. **Quit** exits the app without stopping OpenRGB. Start with Windows is per-user and opt-in. Restoration is opt-in and event-driven; actual sleep/reconnect/reboot testing is still required. If the backend restarts or is not ready at sign-in, reconnect explicitly. This preview does not claim reliable unattended restoration yet.

Normal launches connect automatically without applying lighting. `--tray` hides the window after initialization; `--disconnected` leaves device access released. `--software-rendering` is a capture-compatibility diagnostic option; normal WPF rendering is the default.

## Build and check

Windows x64 and .NET Framework 4.8 are the intended runtime. The build uses the framework C# compiler and WPF libraries already present on the test PC; no SDK or NuGet packages are required.

```powershell
.\build.ps1
.\bin\SdkTests.exe
.\bin\ProtocolTests.exe
.\bin\SdkProbe.exe
```

The SDK probe defaults to read-only discovery. `--green`, `--coral` and `--headers` explicitly change the enabled controllers. Do not run them while other clients are changing lighting. `ProbeVia` only queries protocol/version values. `ViaProbe` also reads lighting values; `--green` and `--off` explicitly change keyboard runtime lighting and require EmberRGB/VIA to release its raw-HID interface. `ViaTests` checks packet allowlists, response validation and HSV conversion without hardware writes. Direct Aura prototypes are research tools and must not run against devices owned by OpenRGB.

See [architecture](docs/ARCHITECTURE.md), [implementation plan](docs/PLAN.md), [verification](docs/VERIFICATION.md) and [resource measurements](docs/RESOURCES.md).

## Licensing

GPL-2.0-or-later. OpenRGB packet structures and the direct Aura research adapters are adapted from GPL OpenRGB sources, with notices retained. OpenRGB and PawnIO are separately installed dependencies, not bundled binaries. See [third-party notices](THIRD-PARTY-NOTICES.md) and the accompanying license files.
