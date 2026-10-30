# Incremental implementation plan

1. **Discovery and first device flow — implemented.** New repository, native WPF preview, read-only device descriptors, OpenRGB service discovery, signed PawnIO setup, two responding RAM modules and motherboard Polymo/ARGB control. Readback and visual checks are distinguished.
2. **Finish the everyday RGB flow — in progress.** Polish device selection, colour wheel, presets and tray actions; verify save/reload and process costs. Finish readable errors and package a portable preview with full license notices.
3. **Validate recovery.** Exercise actual device disconnect/reconnect, sleep/resume, backend restart and Windows sign-in. Add bounded recovery after backend notifications. Do not call event handlers proof of reliable physical recovery. Keep startup opt-in.
4. **Map motherboard headers.** Identify which zone controls the waterblock and other attached lighting. Replace generic header labels with user-defined names, without assuming LED counts or writing resize/configuration packets.
5. **Resolve the required GMMK Pro.** VIA protocol 11 and rev1-like USB descriptors are established, but firmware build and exact revision are not. Correlate original firmware/PCB information, then independently verify read-only lighting values. Prefer existing VIA capabilities if sufficient; do not assume per-key control or an OpenRGB-enabled firmware. No flashing without explicit approval.
6. **Integrate monitor Aura.** The PG34WCDN three-LED direct adapter needs a completed physical colour/persistence check and clear ownership rules alongside OpenRGB. Avoid broad model claims based only on similar USB packets.
7. **Release readiness.** Measure the complete backend plus interface in visible, tray, effect and reconnect states. Verify a clean Windows installation/build. Decide installer/service packaging and signing using measured costs and licensing requirements.

Phase 2 mouse configuration and Phase 3 AmbientLite integration are deferred. AmbientLite remains independent and unchanged.
