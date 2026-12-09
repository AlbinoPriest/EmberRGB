[CmdletBinding()]
param([Parameter(Mandatory)][string]$SetupExe)
$ErrorActionPreference = 'Stop'
$setup = (Resolve-Path -LiteralPath $SetupExe).Path
$assembly = [Reflection.Assembly]::LoadFile($setup)
$prefix = 'Ember.Hardware.'
$expect = @(
 'Install-CpuSensors.ps1', 'PawnIO_setup.exe', 'EmberRGB.CpuSensors.exe',
  'Provision-Lighting.ps1', 'LightingBackend/OpenRGB-portable.zip',
 'LightingBackend/openrgb-backend-NOTICES.txt', 'LightingBackend/qt-GPL-3.0.txt',
 'LightingBackend/qt-LGPL-3.0.txt', 'LightingBackend/openrgb-GPL-2.0.txt',
 'LightingBackend/openrgb-LGPL-2.1.txt', 'LightingBackend/hidapi-BSD.txt',
 'LibreHardwareMonitor/LibreHardwareMonitorLib.dll', 'LibreHardwareMonitor/BlackSharp.Core.dll',
 'LibreHardwareMonitor/DiskInfoToolkit.dll', 'LibreHardwareMonitor/HidSharp.dll',
 'LibreHardwareMonitor/RAMSPDToolkit-NDD.dll', 'LibreHardwareMonitor/System.Buffers.dll',
 'LibreHardwareMonitor/System.Memory.dll', 'LibreHardwareMonitor/System.Numerics.Vectors.dll',
 'LibreHardwareMonitor/System.Runtime.CompilerServices.Unsafe.dll'
)
$actual = @($assembly.GetManifestResourceNames() | Where-Object { $_.StartsWith($prefix) } | ForEach-Object { $_.Substring($prefix.Length) })
if ($actual -ccontains 'LightingBackend/VC_redist.x64.exe') { $expect += 'LightingBackend/VC_redist.x64.exe' }
if (Compare-Object -ReferenceObject $expect -DifferenceObject $actual -CaseSensitive) {
 throw 'EmberRGB Setup has an incomplete or unexpected embedded hardware payload.'
}
$pins = @{
 'LightingBackend/OpenRGB-portable.zip' = '63291726C6FC84EB479EF2EE752E97E1187F6CE9C49FD27EEE40DED588A8172A'
 'PawnIO_setup.exe' = '1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032'
 'LightingBackend/VC_redist.x64.exe' = '9C02C9ED120F671B900E6B9471D890E3B2414117A7E53F4AE2E855466FA2B7C9'
}
foreach ($name in $expect) {
 $stream = $assembly.GetManifestResourceStream($prefix + $name)
 try {
  if (!$stream -or $stream.Length -le 0) { throw "Missing or empty hardware resource $name" }
  if ($pins.ContainsKey($name) -and (Get-FileHash -InputStream $stream).Hash -ne $pins[$name]) {
   throw "Unexpected checksum for $name"
  }
 } finally {
  if ($stream) { $stream.Dispose() }
 }
}
Write-Output 'PASS: installer contains the complete hardware payload and verified pinned binaries.'
