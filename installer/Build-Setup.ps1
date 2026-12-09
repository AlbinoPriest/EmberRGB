param(
 [Parameter(Mandatory=$true)][string]$PackageDirectory,
 [Parameter(Mandatory=$true)][string]$OutputFile,
 [Parameter(Mandatory=$true)][string]$HardwareDirectory,
 [string]$SignCertificateSha1
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$source = (Resolve-Path -LiteralPath $PackageDirectory).Path
$hardware = (Resolve-Path -LiteralPath $HardwareDirectory).Path
$output = [IO.Path]::GetFullPath($OutputFile)
$version = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $source 'EmberRGB.exe')).Version.ToString(3)
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$toolsDir = if ($env:WIX) { Join-Path $env:WIX 'bin' } else { Split-Path (Get-Command candle.exe -ErrorAction Stop).Source }
$work = Join-Path (Join-Path $repo 'bin') ('setup-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$signer = Join-Path $PSScriptRoot 'Sign-Artifact.ps1'
Push-Location $work
try {
 $refs = @('System.dll','System.Core.dll','System.Windows.Forms.dll','System.ServiceProcess.dll','Microsoft.CSharp.dll','System.Xml.dll','System.Security.dll','System.Runtime.Serialization.dll') | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
 $sources = @('NetworkDetails.cs','NetworkRegistration.cs','HomeAssistantProtocol.cs','HomeAssistantMqtt.cs','HomeAssistantBridge.cs','HomeAssistantSetup.cs','RemoteAccessControl.cs') | ForEach-Object { Join-Path $repo ('src\'+$_) }
 $common = @('/nologo','/codepage:65001','/platform:x64','/target:winexe','/optimize+',('/win32icon:'+(Join-Path $repo 'assets\EmberRGB.ico')),('/win32manifest:'+(Join-Path $repo 'assets\app.manifest')))
 & $compiler @common @refs /out:Lifecycle.exe @sources (Join-Path $PSScriptRoot 'Lifecycle.cs')
 if ($LASTEXITCODE) { throw 'Could not build installer lifecycle helper.' }
 & $signer -Path (Join-Path $work 'Lifecycle.exe') -Thumbprint $SignCertificateSha1
 & python (Join-Path $PSScriptRoot 'product.py') $source (Join-Path $work 'Lifecycle.exe') $version (Join-Path $work 'product.wxs')
 if ($LASTEXITCODE) { throw 'Could not generate the MSI file list.' }
 & (Join-Path $toolsDir 'candle.exe') -nologo -arch x64 product.wxs
 if ($LASTEXITCODE) { throw 'WiX could not compile the installer source.' }
 # ICE64 demands removal even of shared %LOCALAPPDATA%\Programs. product.py
 # enforces its rule on all owned directories and forbids that one shared removal.
 & (Join-Path $toolsDir 'light.exe') -nologo -sice:ICE64 -out EmberRGB.msi product.wixobj
 if ($LASTEXITCODE) { throw 'WiX could not link the per-user installer.' }
 & $signer -Path (Join-Path $work 'EmberRGB.msi') -Thumbprint $SignCertificateSha1
 $hardwareFiles = @('Install-CpuSensors.ps1','EmberRGB.CpuSensors.exe')
 $hardwareFiles += @(Get-ChildItem -LiteralPath (Join-Path $source 'LibreHardwareMonitor') -File | ForEach-Object { 'LibreHardwareMonitor/' + $_.Name })
 $hardwareResources = @($hardwareFiles | ForEach-Object { '/resource:' + (Join-Path $source $_) + ',Ember.Hardware.' + $_ })
 $mediaFiles = @('PawnIO_setup.exe','LightingBackend/OpenRGB-portable.zip',
  'LightingBackend/openrgb-backend-NOTICES.txt','LightingBackend/qt-GPL-3.0.txt',
  'LightingBackend/qt-LGPL-3.0.txt','LightingBackend/openrgb-GPL-2.0.txt',
  'LightingBackend/openrgb-LGPL-2.1.txt','LightingBackend/hidapi-BSD.txt')
 if (Test-Path -LiteralPath (Join-Path $hardware 'LightingBackend/VC_redist.x64.exe')) { $mediaFiles += 'LightingBackend/VC_redist.x64.exe' }
 $hardwareResources += @($mediaFiles | ForEach-Object {
  '/resource:' + (Join-Path $hardware $_) + ',Ember.Hardware.' + $_
 })
 $hardwareResources += '/resource:' + (Join-Path $repo 'helpers\Provision-Lighting.ps1') + ',Ember.Hardware.Provision-Lighting.ps1'
 & $compiler @common @refs ('/out:'+$output) '/resource:EmberRGB.msi,Ember.Setup.Msi' '/resource:Lifecycle.exe,Ember.Setup.Lifecycle' @hardwareResources (Join-Path $PSScriptRoot 'Setup.cs') (Join-Path $PSScriptRoot 'BundledHardwareSetup.cs')
 if ($LASTEXITCODE) { throw 'Could not embed the validated MSI into setup.' }
 if ([Reflection.AssemblyName]::GetAssemblyName($output).Version.ToString(3) -ne $version) { throw 'Setup and MSI product versions differ.' }
 & $signer -Path $output -Thumbprint $SignCertificateSha1
 Get-FileHash -LiteralPath $output -Algorithm SHA256
} finally {
 Pop-Location
 Remove-Item -LiteralPath $work -Recurse -Force
}
