# Architecture decision

## Native WPF interface with one existing OpenRGB backend

The interface follows AmbientLite/SwooshDrop: charcoal surfaces, warm-white text, coral controls, generous spacing and restrained motion. It uses WPF and Windows' .NET Framework. There is no browser engine, capture pipeline, cloud service, account system or analytics client. The colour-wheel bitmap is created once. Normal WPF rendering is the default. An explicit --software-rendering diagnostic option remains for capture compatibility. Live UI inspection/capture materially affected samples in both rendering modes; capture-free measurements are recorded separately in RESOURCES.md.

OpenRGB's already-installed service owns supported hardware. EmberRGB uses its public SDK through a single TCP connection to 127.0.0.1:6742. It negotiates the backward-compatible version 2 wire format with the tested protocol 6 server. This reduces dependency and serializer complexity; newer SDK features such as acknowledgements and fine-grained zone mode APIs are not implemented in this first client.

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

Do not add a second service merely to wrap OpenRGB. Do not let a direct adapter and OpenRGB own the same controller. The monitor adapter can be integrated later only with explicit ownership coordination. AmbientLite's Robobloq strip remains excluded from EmberRGB writes. Optional AmbientLite integration belongs to Phase 3 and must reuse its colour output rather than create another capture pipeline.

References: [SDK](https://openrgb.org/sdk.html), [SMBus setup](https://github.com/CalcProgrammer1/OpenRGB/blob/master/Documentation/SMBusAccess.md), [PawnIO](https://pawnio.eu/).
