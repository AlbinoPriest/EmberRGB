# Contributing to EmberRGB

Use [GitHub Issues](https://github.com/AlbinoPriest/EmberRGB/issues) to report bugs, request features or document hardware compatibility. Include the EmberRGB version, Windows build, exact device model and firmware or driver versions when relevant. Describe what you expected, what happened, and the shortest way to reproduce it. Remove credentials, tokens and identifying information from logs and screenshots.

## Build and verify

- Use Windows x64 with .NET Framework 4.8. Open `EmberRGB.sln` for IDE navigation. Use `powershell -NoProfile -File .\build.ps1` for the canonical build.
- Run the checks that cover your change. See the [development guide](docs/DEVELOPMENT.md) for build and test commands and the distinction between fixture tests and hardware probes.
- For device changes, record the exact controller and backend versions, observed readback, physical results and recovery behaviour. Identify any checks that still need hardware.

## Open a pull request

- Keep the change focused, follow `.editorconfig` and nearby C# conventions, and link any related issue.
- Describe changes to device ownership, permissions, settings migration or rollback where applicable. Review the [architecture](docs/ARCHITECTURE.md) before changing an adapter or helper.
- List the commands you ran and their results. Include a screenshot for visible changes and update the relevant documentation when behaviour changes.
