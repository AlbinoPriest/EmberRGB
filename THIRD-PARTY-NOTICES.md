# Third-party notices

## OpenRazer mouse protocol

Source: https://github.com/openrazer/openrazer — inspected commit `477f4d6d3ab7e9deb6310d5bd3742560c5cbe80d` (2026-10-30).

The Windows mouse adapter follows the report layout, checksum and model-specific commands in `driver/razercommon.h`, `razercommon.c`, `razerchromacommon.c` and `razermouse_driver.c`. Copyright (c) 2015 Tim Theede, Terri Cain and OpenRazer contributors; GPL-2.0-or-later. Source attribution is retained in RazerMouse.cs and the GPL text is included in LICENSE. No OpenRazer Linux driver, daemon or Python dependency is bundled. Windows transport uses built-in HID APIs.

## OpenRGB

Project: https://openrgb.org/ — source: https://github.com/CalcProgrammer1/OpenRGB

License: GNU GPL version 2 or later, as indicated by the adapted source files. The complete GPL version 2 text is included as LICENSE; source files specify the later-version option.

The SDK wire-format client follows NetworkProtocol.h, NetworkServer.cpp and RGBController serialization code. Direct Aura research adapters follow AsusAuraUSBController/AsusAuraMainboardController (Martin Hartl, inlart, 2020, and contributors) and AsusMonitorController (Morgan Guimard, morg, 2025, and contributors). Copyright notices are retained in those adapters. Research source checkout: ae16848, 2026-10-29. Tested separately installed backend: OpenRGB 1.1, commit 8e16de27858cf2be6af54a33ce003df74cb9fd3e.

OpenRGB binaries, Qt, hidapi and its other backend dependencies are not bundled with EmberRGB. Their notices belong to the separately installed OpenRGB package. Future bundled distributions must preserve the applicable notices and provide corresponding source.

## AmbientLite and SwooshDrop

https://github.com/AlbinoPriest/ambientlite

https://github.com/AlbinoPriest/swooshdrop

The interface follows their visual language, including WPF control styling patterns. Their MIT notices are retained in licenses/ambientlite-LICENSE.txt and licenses/swooshdrop-LICENSE.txt. SwooshDrop is not bundled or modified. EmberRGB 0.5.0 bundles an AmbientLite companion built from its separate feature/local-control branch, commit 97f5b0171fe151ddf84839710b059c226bf9b8a4. AmbientLite/AmbientControlProtocol.cs is copied into the client under its MIT notice. The companion folder contains the AmbientLite MIT LICENSE and retained SwooshDrop-LICENSE.txt. The AmbientLite repository and standalone release remain separate; its main release is not replaced by this preview.

## PawnIO

https://pawnio.eu/ — official installer: https://github.com/namazso/PawnIO.Setup

PawnIO is an independently installed runtime dependency used by OpenRGB for SMBus access. The installer/driver is not bundled in this repository or preview package. Its own license and signing terms apply; no unrestricted/unsigned driver is distributed.

## QMK / VIA keyboard protocol

Source: https://github.com/qmk/qmk_firmware/tree/0.19.0/quantum

The keyboard adapter follows QMK quantum/via.h, quantum/via.c and RGB Matrix definitions. Copyright 2019 Jason Williams (Wilba) and QMK contributors; GPL-2.0-or-later. The license text is included in LICENSE, and adapter source retains attribution. The installed keyboard reports protocol 11; the 0.19.0 source is a matching protocol reference, not an identification of the installed firmware build.

The official VIA keyboard definitions were inspected to distinguish legacy lighting-disabled definitions from the v3 RGB Matrix menu: https://github.com/the-via/keyboards/tree/master/v3/gmmk/pro . No layout/definition JSON or configurator code is bundled. No QMK firmware image is distributed or flashed.

## HWiNFO monitoring interface

https://www.hwinfo.com/ — shared-memory interface only. HWiNFO is separately installed and is not bundled, reconfigured or restarted by EmberRGB. The monitoring adapter is an independent read-only parser of the shared-memory v2 layout; no HWiNFO SDK binaries or Stream Deck plugin source are included. HWiNFO's non-Pro 12-hour shared-memory limit is respected. See https://www.hwinfo.com/licenses/ and docs/MONITORING.md. NZXT CAM is a layout/functionality reference only; its assets and implementation are not distributed.

## LibreHardwareMonitor

The NVIDIA hotspot channel mapping and thermal query are informed by LibreHardwareMonitor, licensed under the Mozilla Public License 2.0. Source and license are available at https://github.com/LibreHardwareMonitor/LibreHardwareMonitor.
