param([string]$AmbientLiteDirectory)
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
foreach ($test in @('SdkTests','ProtocolTests','ViaTests','MouseTests','TrayQuickTests','ActivationTests','StartupSettingsTests','StartupRegistrationTests','LightingRestoreTests','MonitoringTests','ProcessDetailsTests','SensorMappingTests','MonitoringDetailsTests','ThemeTests','NetworkRegistrationTests','LiveLightingTests','AmbientLiveTests','AmbientRecoveryTests','LiveMouseTests','LightingLayoutTests','UpdaterTests','MonitoringRefinementTests','DisplayTests','DisplayLayoutTests','HomeAssistantTests','IntegrationShellTests')) {
 & (Join-Path $buildOutput ($test+'.exe'))
 if ($LASTEXITCODE -ne 0) { throw "Validation failed: $test" }
}
$destination = Join-Path $PSScriptRoot 'release\EmberRGB-0.13.9-preview'
New-Item -ItemType Directory -Force $destination | Out-Null
Copy-Item -LiteralPath (Join-Path $buildOutput 'EmberRGB.exe'),(Join-Path $buildOutput 'EmberRGB.Network.exe'),(Join-Path $buildOutput 'EmberRGB.Update.exe'),(Join-Path $buildOutput 'EmberRGB.HomeAssistant.exe') -Destination $destination
foreach ($file in @('README.md','LICENSE','THIRD-PARTY-NOTICES.md','Measure-Resources.ps1','Measure-FullStack.ps1','Install.ps1')) {
 Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $destination
}
foreach ($folder in @('docs','licenses')) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $folder) -Destination $destination -Recurse -Force }
$companion = Join-Path $destination 'AmbientLite'
New-Item -ItemType Directory -Force $companion | Out-Null
foreach ($file in @('AmbientLite.exe','LICENSE','SwooshDrop-LICENSE.txt','README.md')) { Copy-Item -LiteralPath (Join-Path $AmbientLiteDirectory $file) -Destination $companion -Force }
Copy-Item -LiteralPath (Join-Path $AmbientLiteDirectory 'docs') -Destination $companion -Recurse -Force
[IO.File]::WriteAllText((Join-Path $companion 'installed.marker'),'')
$archive = Join-Path (Split-Path $PSScriptRoot) 'EmberRGB-0.13.9-preview.zip'
Compress-Archive -LiteralPath $destination -DestinationPath $archive -Force
Get-FileHash -LiteralPath $archive -Algorithm SHA256

& (Join-Path $PSScriptRoot 'Make-UpdateManifest.ps1') -PackageDirectory $destination -Archive $archive -Product EmberRGB
