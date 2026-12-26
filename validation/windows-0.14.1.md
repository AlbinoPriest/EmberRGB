# EmberRGB 0.14.1-rc.1 validation

The tested revision is `8e35d9cea1c2d7cb2fe49e42ee084d3b005e7552`. The unsigned Windows setup has SHA-256 `cf567fe0b7f089d10800462e1b76565ff7d22d628531708bbdad701fdd712ec3`. Extract `EmberRGB-0.14.1-rc.1-Setup.exe` from the private archive. The artifact expires December 2, 2026. Windows installer and evidence (archived run)

The Windows job passed the application suite, WDDM SDK structure checks, compact and laptop-sized dashboard renders, clean standard-user installation, repair, legacy ZIP migration, major upgrade from 0.14.0, rollback and uninstall. A separate standard-account test approved and launched the protected traffic collector, measured loopback traffic for two processes, and exercised cleanup after the helper file was removed. Windows job (archived run)

The GA402RK sensor readings, physical RGB output and individual mouse capabilities require testing on those devices. Temperature, fan and GPU readings depend on the installed Windows, AMD and ASUS drivers. Generic onboard mouse features depend on a verified adapter. OpenRGB devices need an available compatible SDK server. App traffic requires one-time Windows administrator approval. See the [hardware matrix](../docs/archive/RC-HARDWARE.md) and [monitoring guide](../docs/MONITORING.md).

The resource measurements from 0.14.0 remain in the [previous validation record](windows-0.14.md). The new comparison is running in the candidate workflow (archived run). The optional-helper resource workload uses the same-account administrator collector and does not measure the standard-account LocalService filter separately.
