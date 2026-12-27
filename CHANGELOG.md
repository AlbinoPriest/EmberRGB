# Changelog

## 0.16.0

### Monitoring and devices

- Added a first-launch welcome card and **Hardware diagnostics** in Preferences. Review device inventory, sensor sources and missing readings without a second polling loop.
- The bundled helper reads supported board sensors directly. The optional ASUS compatibility setting is off by default. Refresh the sensor helper during upgrade.
- Lighting recovery groups USB events, pauses during suspend and retries managed connections with backoff.

### Updates

- Manual update checks use the public GitHub release feed without a GitHub account. The desktop app skips preview releases and avoids downloading manifests for older builds.
- Upgrading from 0.15.0 requires the [Windows installer](https://github.com/AlbinoPriest/EmberRGB/releases/latest). Quit EmberRGB first. Your existing preferences and scenes stay in your Windows profile.
- Setup retries interrupted installations without forcing an MSI recache for advertised features. The updater links to the selected release and removes abandoned downloads while preserving backups.

### Development

- Added an x64 Visual Studio solution alongside the PowerShell build and separated dashboard construction into smaller sections.
- Added Windows pull request checks and a release upgrade test against the published 0.15.0 installer.
- Added [paired resource measurement tools](benchmarks/README.md), [architecture diagrams](docs/ARCHITECTURE.md) and [hardware reporting guidance](CONTRIBUTING.md).

## [0.15.0](https://github.com/AlbinoPriest/EmberRGB/releases/tag/v0.15.0)

The first public Windows x64 release includes hardware monitoring, lighting, display profiles, mouse settings and optional Home Assistant integration. See the [compatibility matrix](docs/COMPATIBILITY.md) for device requirements and limitations.

[Earlier validation records](docs/archive/README.md)
