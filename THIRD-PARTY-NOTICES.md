# Third-party notices

## OpenRazer mouse protocol

Source: https://github.com/openrazer/openrazer — inspected commit `477f4d6d3ab7e9deb6310d5bd3742560c5cbe80d` (2026-10-30).

The Windows mouse adapter follows the report layout, checksum and model-specific commands in `driver/razercommon.h`, `razercommon.c`, `razerchromacommon.c` and `razermouse_driver.c`. Copyright (c) 2015 Tim Theede, Terri Cain and OpenRazer contributors; GPL-2.0-or-later. Source attribution is retained in RazerMouse.cs and the GPL text is included in LICENSE. No OpenRazer Linux driver, daemon or Python dependency is bundled. Windows transport uses built-in HID APIs.

## OpenRGB

Project: https://openrgb.org/ — source: https://github.com/CalcProgrammer1/OpenRGB

License: GNU GPL version 2 or later, as indicated by the adapted source files. The complete GPL version 2 text is included as LICENSE; source files specify the later-version option.

The SDK wire-format client follows NetworkProtocol.h, NetworkServer.cpp and RGBController serialization code. Direct Aura research adapters follow AsusAuraUSBController/AsusAuraMainboardController (Martin Hartl, inlart, 2020, and contributors) and AsusMonitorController (Morgan Guimard, morg, 2025, and contributors). Copyright notices are retained in those adapters. Research source checkout: ae16848, 2026-10-29. Tested separately installed backend: OpenRGB 1.1, commit 8e16de27858cf2be6af54a33ce003df74cb9fd3e.

EmberRGB Setup embeds the official OpenRGB 1.1 portable package. The package is unchanged and keeps its bundled dependency notices. Matching OpenRGB source is available from the release commit at https://github.com/CalcProgrammer1/OpenRGB/tree/release_1.1.

## AmbientLite and SwooshDrop

https://github.com/AlbinoPriest/ambientlite

https://github.com/AlbinoPriest/swooshdrop

The interface follows their visual language, including WPF control styling patterns. Their MIT notices are retained in licenses/ambientlite-LICENSE.txt and licenses/swooshdrop-LICENSE.txt. SwooshDrop is not bundled or modified. EmberRGB 0.5.0 bundles an AmbientLite companion built from its separate feature/local-control branch, commit 97f5b0171fe151ddf84839710b059c226bf9b8a4. AmbientLite/AmbientControlProtocol.cs is copied into the client under its MIT notice. The companion folder contains the AmbientLite MIT LICENSE and retained SwooshDrop-LICENSE.txt. The AmbientLite repository and standalone release remain separate; its main release is not replaced by this preview.

## PawnIO

https://pawnio.eu/ — official installer: https://github.com/namazso/PawnIO.Setup

EmberRGB Setup embeds the unchanged, signed PawnIO 2.2.0 installer for hardware access used by LibreHardwareMonitor and OpenRGB. See `licenses/PawnIO-NOTICES.md` for the upstream installer and source.

## QMK / VIA keyboard protocol

Source: https://github.com/qmk/qmk_firmware/tree/0.19.0/quantum

The keyboard adapter follows QMK quantum/via.h, quantum/via.c and RGB Matrix definitions. Copyright 2019 Jason Williams (Wilba) and QMK contributors; GPL-2.0-or-later. The license text is included in LICENSE, and adapter source retains attribution. The installed keyboard reports protocol 11; the 0.19.0 source is a matching protocol reference, not an identification of the installed firmware build.

The official VIA keyboard definitions were inspected to distinguish legacy lighting-disabled definitions from the v3 RGB Matrix menu: https://github.com/the-via/keyboards/tree/master/v3/gmmk/pro . No layout/definition JSON or configurator code is bundled. No QMK firmware image is distributed or flashed.

## HWiNFO monitoring interface

https://www.hwinfo.com/ — shared-memory interface only. HWiNFO is separately installed and is not bundled, reconfigured or restarted by EmberRGB. The monitoring adapter is an independent read-only parser of the shared-memory v2 layout; no HWiNFO SDK binaries or Stream Deck plugin source are included. HWiNFO's non-Pro 12-hour shared-memory limit is respected. See https://www.hwinfo.com/licenses/ and docs/MONITORING.md. NZXT CAM is a layout/functionality reference only; its assets and implementation are not distributed.

## LibreHardwareMonitor

EmberRGB bundles the unmodified LibreHardwareMonitor 0.9.6 library and its runtime dependencies for x64 Windows. The NVIDIA hotspot channel mapping and thermal query are also informed by LibreHardwareMonitor. The library uses the Mozilla Public License 2.0. Its corresponding source is available at https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/v0.9.6 and the original binaries at https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/tag/v0.9.6. See `licenses/librehardwaremonitor-MPL-2.0.txt` and `licenses/librehardwaremonitor-NOTICES.txt` for the upstream license and notices, including the LGPL-2.1 notice for the PawnIO modules embedded in the library. Module source is available at https://github.com/namazso/PawnIO.Modules/tree/0.2.2. Hardware access through those modules requires the signed PawnIO driver provisioned by EmberRGB Setup.

The bundled BlackSharp.Core 1.0.7, DiskInfoToolkit 1.1.2 and RAMSPDToolkit-NDD 1.4.2 libraries also use MPL 2.0. Their corresponding source is available at https://github.com/Blacktempel/BlackSharp/tree/c70b735c6cec123ee8a046ac4a0bc6c606f52cf0, https://github.com/Blacktempel/DiskInfoToolkit/tree/25319eae5781e75bcf141e844ceab2afe94d40ea and https://github.com/Blacktempel/RAMSPDToolkit/tree/3b47b960e0830fef344624ad5e389675d5f0a1ce.

HidSharp 2.6.4 uses the Apache License 2.0, included in `licenses/hidsharp-LICENSE.txt`. The bundled .NET libraries System.Buffers, System.Memory, System.Numerics.Vectors and System.Runtime.CompilerServices.Unsafe use the MIT license, included in `licenses/dotnet-LICENSE.txt`.
