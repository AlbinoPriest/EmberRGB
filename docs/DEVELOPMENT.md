# Develop EmberRGB on Windows

Install Visual Studio 2022 with the **.NET desktop development** workload and the **.NET Framework 4.8 targeting pack**.

1. Open `EmberRGB.sln` and select **Debug | x64**.
2. Build the solution. The desktop executable and its four process helpers are in `bin\vs\Debug\`.
3. Set **EmberRGB** as the startup project if needed. Press **F5** to debug the desktop app. The helpers build alongside it and the app starts them when their features require them.

From Developer PowerShell for Visual Studio, build the same projects with:

```powershell
msbuild .\EmberRGB.sln /m /p:Configuration=Debug /p:Platform=x64
```

Use `/p:Configuration=Release` for optimized binaries in `bin\vs\Release\`. The solution builds from the checked-in source and icons. The desktop loads `src\MainWindow.xaml` at runtime as the `Ember.UI` embedded resource.

For local work that uses LibreHardwareMonitor, stage the pinned runtime into the configuration you are debugging:

```powershell
.\helpers\Stage-LibreHardwareMonitor.ps1 -OutputDirectory .\bin\vs\Debug
```

The staging script downloads and verifies the archive on first use, then reuses the archive in `bin\downloads\`. It also accepts a local archive with `-ArchivePath`.

## Tests and packaging

Run `powershell.exe -NoProfile -File .\build.ps1` for the established Windows PowerShell build. It regenerates the icons, compiles the desktop, helpers, and test executables, and stages the sensor runtime under `bin\`. See [Verification](VERIFICATION.md) for running the tests. Use `Package.ps1` for installer and release artifacts.

## Quick Panel designs

The Quick Panel reuses the same WPF controls and application handlers across Halo, Folio and Trace. Theme resources supply button, dropdown and slider states. The device and ambient actions still use their existing backend paths. Scene shortcuts run saved scenes, and the picker exposes the full list when there are more than three. The check mark and accessible status identify the active scene.

Trace dedicates a column to the desk when scenes and another section are visible and the monitor work area can fit the 696-DIP panel plus edge clearance. The desk sits on the left when Scenes is first and on the right otherwise. The other column keeps the saved relative order of the controls. At narrower widths the sections follow the full saved order in one column. This keeps the workspace balanced and supports a predictable fallback. Revisit the two-column rule if mixed-DPI testing shows clipped controls or users need exact placement of Scenes within the control column. Trace reads the latest available Monitoring sample and shows a fallback when readings are stale.

Run `bin\TrayQuickTests.exe` to check all nine dashboard and tray combinations, section placement and independent preferences. To render a populated fixture at 96 DPI, pass a PNG path and a design name, for example `bin\TrayQuickTests.exe .\quick-trace.png Trace`. The fixture runs without opening windows, loading user settings or accessing hardware. On a test installation, also check Tab and Escape, dropdown interaction, long scene/device names, Windows scaling, reduced motion and hardware actions. Compact Halo and Folio can scroll when populated.

## Formatting

CSharpier is optional for building. With the .NET 8 SDK installed, check the pinned format from the repository root.

```powershell
dotnet tool restore
dotnet csharpier --check src helpers installer tests
```

Omit `--check` to apply formatting. The shared AmbientLite control protocol stays byte-identical to the patched companion source. Packaging checks that contract.
