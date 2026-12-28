param([string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) { $OutputDirectory = Join-Path $PSScriptRoot 'bin' }
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs = @('System.dll','System.Core.dll','System.Xml.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll','Microsoft.CSharp.dll','System.Management.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Xaml.dll','System.Runtime.Serialization.dll','System.Security.dll','System.ServiceProcess.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll') | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
$source = Get-ChildItem (Join-Path $PSScriptRoot 'src') -Filter '*.cs' | ForEach-Object FullName
$icon = Join-Path $PSScriptRoot 'assets\EmberRGB.ico'
& (Join-Path $PSScriptRoot 'Make-Icon.ps1')
$refs += @(('/resource:' + (Join-Path $PSScriptRoot 'assets\Lantern-small.svg') + ',Ember.Mark'), ('/resource:' + (Join-Path $PSScriptRoot 'assets\EmberRGB.Tray.ico') + ',Ember.TrayIcon'))
& (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe ('/out:' + (Join-Path $OutputDirectory 'EmberRGB.exe')) ('/win32icon:'+$icon) ('/win32manifest:'+(Join-Path $PSScriptRoot 'assets\app.manifest')) ('/resource:'+$icon+',Ember.Icon') ('/resource:' + (Join-Path $PSScriptRoot 'src\MainWindow.xaml') + ',Ember.UI') @refs @source
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
foreach ($test in @('Discover','ProbeAura','ProtocolTests','ProbeVia','ProbeMonitor','SdkProbe','SdkTests','ViaProbe','ViaTests','MouseProbe','MouseTests','MouseHardwareTest')) {
 $files = @((Join-Path $PSScriptRoot 'src\RazerMouse.cs'),(Join-Path $PSScriptRoot 'src\ZoneColour.cs'),(Join-Path $PSScriptRoot 'src\ViaKeyboard.cs'),(Join-Path $PSScriptRoot 'src\OpenRgb.cs'),(Join-Path $PSScriptRoot 'src\Hid.cs'),(Join-Path $PSScriptRoot 'src\Lighting.cs'),(Join-Path $PSScriptRoot 'src\Aura.cs'),(Join-Path $PSScriptRoot 'src\AuraMonitor.cs'),(Join-Path $PSScriptRoot ('tests\'+$test+'.cs')))
 & (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:exe ('/out:'+(Join-Path $OutputDirectory ($test+'.exe'))) @files
 if ($LASTEXITCODE -ne 0) { throw "Build failed: $test" }
}

& (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:exe /main:TrayQuickTests ('/out:'+(Join-Path $OutputDirectory 'TrayQuickTests.exe')) ('/resource:'+(Join-Path $PSScriptRoot 'src\MainWindow.xaml')+',Ember.UI') @refs @source (Join-Path $PSScriptRoot 'tests\TrayQuickTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Tray construction check build failed' }

& (Join-Path $framework 'csc.exe') /nologo /optimize+ /platform:x64 /target:exe ('/out:'+(Join-Path $OutputDirectory 'ActivationTests.exe')) (Join-Path $PSScriptRoot 'src\AppActivation.cs') (Join-Path $PSScriptRoot 'tests\ActivationTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Activation checks could not build' }

& (Join-Path $framework 'csc.exe') /nologo /optimize+ /platform:x64 /target:exe ('/reference:'+(Join-Path $framework 'System.Runtime.Serialization.dll')) ('/out:'+(Join-Path $OutputDirectory 'StartupSettingsTests.exe')) (Join-Path $PSScriptRoot 'src\Settings.cs') (Join-Path $PSScriptRoot 'tests\StartupSettingsTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Startup preference checks could not build' }

& (Join-Path $framework 'csc.exe') /nologo /optimize+ /platform:x64 /target:exe ('/reference:'+(Join-Path $framework 'System.Runtime.Serialization.dll')) ('/out:'+(Join-Path $OutputDirectory 'StartupRegistrationTests.exe')) (Join-Path $PSScriptRoot 'src\StartupRegistration.cs') (Join-Path $PSScriptRoot 'src\Settings.cs') (Join-Path $PSScriptRoot 'tests\StartupRegistrationTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Startup shortcut checks could not build' }

& (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:exe /main:LightingRestoreTests ('/out:'+(Join-Path $OutputDirectory 'LightingRestoreTests.exe')) @refs @source (Join-Path $PSScriptRoot 'tests\LightingRestoreTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Lighting restoration checks could not build' }

& (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:exe /main:MonitoringTests ('/out:'+(Join-Path $OutputDirectory 'MonitoringTests.exe')) ('/resource:'+(Join-Path $PSScriptRoot 'src\MainWindow.xaml')+',Ember.UI') @refs @source (Join-Path $PSScriptRoot 'tests\MonitoringTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Monitoring checks could not build' }

& (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe ('/out:'+(Join-Path $OutputDirectory 'EmberRGB.Network.exe')) ('/win32icon:'+$icon) ('/reference:'+(Join-Path $framework 'System.Core.dll')) ('/reference:'+(Join-Path $framework 'System.Xml.dll')) (Join-Path $PSScriptRoot 'src\NetworkDetails.cs') (Join-Path $PSScriptRoot 'helpers\NetworkEntry.cs') (Join-Path $PSScriptRoot 'src\NetworkRegistration.cs') ('/reference:'+(Join-Path $framework 'Microsoft.CSharp.dll'))
if ($LASTEXITCODE -ne 0) { throw 'Network helper could not build' }
& (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:exe /main:ProcessDetailsTests ('/out:'+(Join-Path $OutputDirectory 'ProcessDetailsTests.exe')) @refs @source (Join-Path $PSScriptRoot 'tests\ProcessDetailsTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Process detail checks could not build' }


& (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:exe /main:SensorMappingTests ('/out:'+(Join-Path $OutputDirectory 'SensorMappingTests.exe')) @refs @source (Join-Path $PSScriptRoot 'tests\SensorMappingTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Sensor mapping checks could not build' }


& (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:exe /main:MonitoringDetailsTests ('/out:'+(Join-Path $OutputDirectory 'MonitoringDetailsTests.exe')) ('/resource:' + (Join-Path $PSScriptRoot 'src\MainWindow.xaml') + ',Ember.UI') @refs @source (Join-Path $PSScriptRoot 'tests\MonitoringDetailsTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Detail/specification checks could not build' }

& (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:exe /main:ThemeTests ('/out:'+(Join-Path $OutputDirectory 'ThemeTests.exe')) ('/resource:' + (Join-Path $PSScriptRoot 'src\MainWindow.xaml') + ',Ember.UI') @refs @source (Join-Path $PSScriptRoot 'tests\ThemeTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Theme interaction checks could not build' }

& (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:exe /main:NetworkRegistrationTests ('/out:'+(Join-Path $OutputDirectory 'NetworkRegistrationTests.exe')) @refs @source (Join-Path $PSScriptRoot 'tests\NetworkRegistrationTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Network registration checks could not build' }

foreach ($test in @('LiveLightingTests','AmbientLiveTests','AmbientRecoveryTests','LiveMouseTests','LightingLayoutTests')) {
 & (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:exe ('/main:'+$test) ('/out:'+(Join-Path $OutputDirectory ($test+'.exe'))) ('/resource:'+(Join-Path $PSScriptRoot 'src\MainWindow.xaml')+',Ember.UI') @refs @source (Join-Path $PSScriptRoot ('tests\'+$test+'.cs'))
 if ($LASTEXITCODE -ne 0) { throw "Live control checks could not build: $test" }
}

& (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe ('/out:'+(Join-Path $OutputDirectory 'EmberRGB.Update.exe')) ('/win32icon:'+$icon) @refs (Join-Path $PSScriptRoot 'src\Updates.cs') (Join-Path $PSScriptRoot 'helpers\UpdateEntry.cs')
if ($LASTEXITCODE -ne 0) { throw 'Update helper could not build' }

& (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:exe /main:UpdaterTests ('/out:'+(Join-Path $OutputDirectory 'UpdaterTests.exe')) @refs @source (Join-Path $PSScriptRoot 'tests\UpdaterTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Updater checks could not build' }

foreach ($test in @('HardwareInventoryTests','HardwareCompatibilityTests','SensorSourcesTests','MonitoringRefinementTests','DisplayTests','DisplayLayoutTests','HomeAssistantTests','IntegrationShellTests','FanCurveTests','IndependentSensorSelectionTests','CorsairPsuSourceTests')) {
 $testSource = Join-Path $PSScriptRoot ('tests\'+$test+'.cs')
 if (!(Test-Path -LiteralPath $testSource)) { continue }
 & (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:exe ('/main:'+$test) ('/out:'+(Join-Path $OutputDirectory ($test+'.exe'))) ('/resource:'+(Join-Path $PSScriptRoot 'src\MainWindow.xaml')+',Ember.UI') @refs @source $testSource
 if ($LASTEXITCODE -ne 0) { throw "Integration checks could not build: $test" }
}
$homeAssistantSources = @('HomeAssistantProtocol.cs','HomeAssistantMqtt.cs','HomeAssistantBridge.cs','HomeAssistantSetup.cs','RemoteAccessControl.cs') | ForEach-Object { Join-Path $PSScriptRoot ('src\'+$_) }
& (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:exe /main:EmberRGB.HomeAssistantService ('/out:'+(Join-Path $OutputDirectory 'EmberRGB.HomeAssistant.exe')) @refs @homeAssistantSources (Join-Path $PSScriptRoot 'src\AssemblyInfo.cs') (Join-Path $PSScriptRoot 'helpers\HomeAssistantEntry.cs')
if ($LASTEXITCODE -ne 0) { throw 'Home Assistant service helper could not build' }
$cpuServiceSources = @('SensorReading.cs','LibreHardwareSensorMapper.cs','LibreCpuSource.cs','CpuSensorBroker.cs','AsusBoardTelemetry.cs','AsusNotebookTelemetry.cs','LibreBoardTelemetry.cs','BoardFanChip.cs','AssemblyInfo.cs') | ForEach-Object { Join-Path $PSScriptRoot ('src\'+$_) }
& (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe ('/out:'+(Join-Path $OutputDirectory 'EmberRGB.CpuSensors.exe')) @refs @cpuServiceSources (Join-Path $PSScriptRoot 'helpers\CpuSensorService.cs') (Join-Path $PSScriptRoot 'helpers\AsusBoardSource.cs') (Join-Path $PSScriptRoot 'helpers\AsusNotebookFirmwareSource.cs') (Join-Path $PSScriptRoot 'helpers\LibreBoardSource.cs')
if ($LASTEXITCODE -ne 0) { throw 'CPU sensor service could not build' }
& (Join-Path $PSScriptRoot 'helpers\Stage-LibreHardwareMonitor.ps1') -OutputDirectory $OutputDirectory
