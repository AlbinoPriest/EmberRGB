# Verification record — 2026-10-30

## Actual device results

- Read-only USB descriptor enumeration identified GMMK Pro ISO, Razer Viper V3 Pro, ASUS motherboard/monitor Aura interfaces, Robobloq, and an additional Corsair 1B1C:1C0D interface whose model remains unidentified. No Corsair commands were sent.
- Windows inventory identified Z690 Hero Rev 1.xx, two G.Skill F5-6400J3239G16G DIMMs and an ASUS RTX 4080 subsystem.
- VIA raw-HID protocol query returned version 11. Firmware-version query returned zero. No keymap, lighting, EEPROM, reset, bootloader or flash commands were sent.
- The PG34WCDN Aura interface returned a configuration with three LEDs. HID writes completed, but visual colour verification was interrupted/initially disabled in the monitor menu. Monitor support is not claimed complete.
- OpenRGB 1.1 service initially reported GPU, motherboard, Stream Deck and Robobloq, with no RAM. No PawnIO driver was registered.
- Official PawnIO installer Authenticode signature was valid, signer namazso.eu. After explicit user approval, installer returned 0, the PawnIO driver was Running, and OpenRGB's service was restarted. No fan service was changed.
- Two ENE DRAM controllers then appeared at SMBus 0x71 and 0x73, firmware AUDA0-E6K5-0101, eight LEDs each. These correspond to the two installed G.Skill DIMMs by inventory and visual behaviour.
- Static green SDK writes passed mode/colour readback. The user confirmed both RAM modules and Polymo lighting changed. The GPU's own LEDs are disconnected; its waterblock uses a motherboard header. Hardware Static did not change the ARGB headers.
- A single Direct green frame to the motherboard passed SDK readback. The user confirmed everything in that lighting test was green except the keyboard. The app therefore uses one-shot Direct static updates for the motherboard.

## Automated checks

- Native x64 release build using Windows framework compiler.
- SDK parser tests: transient SDK index independence, controller write allowlist, inconsistent zone/LED count rejection, rejection of every truncation of a valid fixture, mode length/index and colour serialization.
- Direct Aura research packet tests: command/mask bounds, sparse selection, RGB byte order, volatile-only packet fields and mode allowlist.
- SDK readback on actual DIMMs and motherboard. GPU readback was initially tested before physical disconnection was known; the GPU is now excluded from writes.
- Native UI test selected both RAM modules and all motherboard zones, applied green, received matching SDK readback, saved a Green preset, and reloaded the saved preset list after restarting EmberRGB. Start with Windows and restoration stayed opt-in/off.

## Not yet verified

Actual sleep/resume, reconnect after USB relocation, unattended restoration at sign-in, clean-machine deployment, hardware retention without OpenRGB running, long-duration stability, monitor visual support, keyboard lighting, physical header names/counts, and Razer configuration. SDK state readback does not prove visible light output.
