param([string]$AmbientLiteDirectory, [string]$SignCertificateSha1, [switch]$IncludeVisualCpp)
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($AmbientLiteDirectory)) {
 & (Join-Path $PSScriptRoot 'Build-Companion.ps1') | Out-Host
 $AmbientLiteDirectory = Join-Path $PSScriptRoot 'bin\ambientlite-calibration'
}
$canonical = Join-Path $AmbientLiteDirectory 'AmbientControlProtocol.cs'
if (!(Test-Path -LiteralPath $canonical) -or (Get-FileHash -LiteralPath $canonical).Hash -ne (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'src\AmbientControlProtocol.cs')).Hash) { throw 'The client and companion control protocol source do not match.' }
& (Join-Path $AmbientLiteDirectory 'tests\ControlTests.exe')
if ($LASTEXITCODE -ne 0) { throw 'AmbientLite local control validation failed.' }
$buildOutput = Join-Path $PSScriptRoot 'bin\package'
& (Join-Path $PSScriptRoot 'build.ps1') -OutputDirectory $buildOutput
foreach ($test in @('SdkTests','ProtocolTests','ViaTests','MouseTests','TrayQuickTests','ActivationTests','StartupSettingsTests','StartupRegistrationTests','LightingRestoreTests','MonitoringTests','ProcessDetailsTests','SensorMappingTests','MonitoringDetailsTests','ThemeTests','NetworkRegistrationTests','LiveLightingTests','AmbientLiveTests','AmbientRecoveryTests','LiveMouseTests','LightingLayoutTests','UpdaterTests','MonitoringRefinementTests','DisplayTests','DisplayLayoutTests','HomeAssistantTests','IntegrationShellTests','HardwareInventoryTests','SensorSourcesTests','HardwareCompatibilityTests','FanCurveTests','IndependentSensorSelectionTests','CorsairPsuSourceTests')) {
 & (Join-Path $buildOutput ($test+'.exe'))
 if ($LASTEXITCODE -ne 0) { throw "Validation failed: $test" }
}
# Exercise the compiled service against simulated ports in a separate process.
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'tests\Test-BoardDiscovery.ps1') -PackageDirectory $buildOutput
if ($LASTEXITCODE -ne 0) { throw 'Board discovery fixtures failed.' }
$hostVersion = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $buildOutput 'EmberRGB.exe')).Version
foreach ($helper in @('EmberRGB.Network.exe','EmberRGB.Update.exe','EmberRGB.HomeAssistant.exe','EmberRGB.CpuSensors.exe')) {
 if ([Reflection.AssemblyName]::GetAssemblyName((Join-Path $buildOutput $helper)).Version -ne $hostVersion) { throw "Mismatched package version in $helper" }
}
$packageName = 'EmberRGB-'+$hostVersion.ToString(3)
# A clean stage prevents retired or locally added files entering the installer.
$destination = Join-Path (Join-Path $PSScriptRoot 'release') ('stage-'+[guid]::NewGuid().ToString('N')+'\'+$packageName)
New-Item -ItemType Directory -Force $destination | Out-Null
Copy-Item -LiteralPath (Join-Path $buildOutput 'EmberRGB.exe'),(Join-Path $buildOutput 'EmberRGB.Network.exe'),(Join-Path $buildOutput 'EmberRGB.Update.exe'),(Join-Path $buildOutput 'EmberRGB.HomeAssistant.exe'),(Join-Path $buildOutput 'EmberRGB.CpuSensors.exe') -Destination $destination
& (Join-Path $PSScriptRoot 'helpers\Stage-LibreHardwareMonitor.ps1') -OutputDirectory $destination
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'helpers\Install-CpuSensors.ps1') -Destination $destination
foreach ($file in @('README.md','LICENSE','THIRD-PARTY-NOTICES.md','Measure-Resources.ps1','Measure-FullStack.ps1','Install.ps1')) {
 Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $destination
}
foreach ($folder in @('docs','licenses')) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $folder) -Destination $destination -Recurse -Force }
$companion = Join-Path $destination 'AmbientLite'
New-Item -ItemType Directory -Force $companion | Out-Null
foreach ($file in @('AmbientLite.exe','LICENSE','SwooshDrop-LICENSE.txt','README.md')) { Copy-Item -LiteralPath (Join-Path $AmbientLiteDirectory $file) -Destination $companion -Force }
Copy-Item -LiteralPath (Join-Path $AmbientLiteDirectory 'docs') -Destination $companion -Recurse -Force
[IO.File]::WriteAllText((Join-Path $companion 'installed.marker'),'')
if ($SignCertificateSha1) {
 foreach ($file in (Get-ChildItem -LiteralPath $destination -File -Filter '*.exe' -Recurse)) {
  & (Join-Path $PSScriptRoot 'installer\Sign-Artifact.ps1') -Path $file.FullName -Thumbprint $SignCertificateSha1
 }
}
$archive = Join-Path (Split-Path $PSScriptRoot) ($packageName+'.zip')
# Windows PowerShell Compress-Archive writes backslashes. The updater requires ZIP paths.
Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem
$temporaryArchive = Join-Path $buildOutput ([guid]::NewGuid().ToString('N')+'.zip')
$zip = [IO.Compression.ZipFile]::Open($temporaryArchive, [IO.Compression.ZipArchiveMode]::Create)
try {
 foreach ($file in Get-ChildItem -LiteralPath $destination -File -Recurse) {
  $entry = $packageName + $file.FullName.Substring($destination.Length).Replace('\','/')
  [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, $entry)
 }
} finally { $zip.Dispose() }
Move-Item -LiteralPath $temporaryArchive -Destination $archive -Force
Get-FileHash -LiteralPath $archive -Algorithm SHA256

& (Join-Path $PSScriptRoot 'Make-UpdateManifest.ps1') -PackageDirectory $destination -Archive $archive -Product EmberRGB

& (Join-Path $buildOutput 'UpdaterTests.exe') --verify-package (Join-Path (Split-Path $archive) 'EmberRGB-update.json')
if ($LASTEXITCODE) { throw 'The packaged update failed client validation.' }

$hardwareMedia = Join-Path (Join-Path $PSScriptRoot 'bin') ('hardware-stage-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $hardwareMedia | Out-Null
& (Join-Path $PSScriptRoot 'helpers\Stage-PawnIO.ps1') -OutputDirectory $hardwareMedia
& (Join-Path $PSScriptRoot 'helpers\Stage-LightingBackend.ps1') -OutputDirectory $hardwareMedia -IncludeVisualCpp:$IncludeVisualCpp
$setup = Join-Path (Split-Path $PSScriptRoot) ($packageName+'-Setup.exe')
& (Join-Path $PSScriptRoot 'installer\Build-Setup.ps1') -PackageDirectory $destination -HardwareDirectory $hardwareMedia -OutputFile $setup -SignCertificateSha1 $SignCertificateSha1
# Read from a separate PowerShell process so the loaded setup assembly does not lock the output.
$testHost = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
& $testHost -NoProfile -ExecutionPolicy RemoteSigned -File (Join-Path $PSScriptRoot 'tests\Test-BundledHardwareMedia.ps1') -SetupExe $setup
if ($LASTEXITCODE -ne 0) { throw 'Bundled hardware media validation failed.' }
