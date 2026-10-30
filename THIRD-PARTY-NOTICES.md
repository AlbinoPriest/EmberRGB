# Third-party notices

## OpenRGB

Project: https://openrgb.org/ — source: https://github.com/CalcProgrammer1/OpenRGB

License: GNU GPL version 2 or later, as indicated by the adapted source files. The complete GPL version 2 text is included as LICENSE; source files specify the later-version option.

The SDK wire-format client follows NetworkProtocol.h, NetworkServer.cpp and RGBController serialization code. Direct Aura research adapters follow AsusAuraUSBController/AsusAuraMainboardController (Martin Hartl, inlart, 2020, and contributors) and AsusMonitorController (Morgan Guimard, morg, 2025, and contributors). Copyright notices are retained in those adapters. Research source checkout: ae16848, 2026-10-29. Tested separately installed backend: OpenRGB 1.1, commit 8e16de27858cf2be6af54a33ce003df74cb9fd3e.

OpenRGB binaries, Qt, hidapi and its other backend dependencies are not bundled with EmberRGB. Their notices belong to the separately installed OpenRGB package. Future bundled distributions must preserve the applicable notices and provide corresponding source.

## AmbientLite and SwooshDrop

https://github.com/AlbinoPriest/ambientlite

https://github.com/AlbinoPriest/swooshdrop

The interface follows their visual language, including WPF control styling patterns. Their MIT notices are retained in licenses/ambientlite-LICENSE.txt and licenses/swooshdrop-LICENSE.txt. Neither app is bundled or modified.

## PawnIO

https://pawnio.eu/ — official installer: https://github.com/namazso/PawnIO.Setup

PawnIO is an independently installed runtime dependency used by OpenRGB for SMBus access. The installer/driver is not bundled in this repository or preview package. Its own license and signing terms apply; no unrestricted/unsigned driver is distributed.
