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

## Formatting

CSharpier is optional for building. With the .NET 8 SDK installed, check the pinned format from the repository root.

```powershell
dotnet tool restore
dotnet csharpier --check src helpers installer tests
```

Omit `--check` to apply formatting. The shared AmbientLite control protocol stays byte-identical to the patched companion source. Packaging checks that contract.
