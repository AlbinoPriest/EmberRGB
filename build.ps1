$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs = @('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Xaml.dll','System.Runtime.Serialization.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll') | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
New-Item -ItemType Directory -Force (Join-Path $PSScriptRoot 'bin') | Out-Null
$source = Get-ChildItem (Join-Path $PSScriptRoot 'src') -Filter '*.cs' | ForEach-Object FullName
& (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe ('/out:' + (Join-Path $PSScriptRoot 'bin\EmberRGB.exe')) ('/resource:' + (Join-Path $PSScriptRoot 'src\MainWindow.xaml') + ',Ember.UI') @refs @source
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
foreach ($test in @('Discover','ProbeAura','ProtocolTests','ProbeVia','ProbeMonitor','SdkProbe','SdkTests','ViaProbe','ViaTests')) {
 $files = @((Join-Path $PSScriptRoot 'src\ViaKeyboard.cs'),(Join-Path $PSScriptRoot 'src\OpenRgb.cs'),(Join-Path $PSScriptRoot 'src\Hid.cs'),(Join-Path $PSScriptRoot 'src\Lighting.cs'),(Join-Path $PSScriptRoot 'src\Aura.cs'),(Join-Path $PSScriptRoot 'src\AuraMonitor.cs'),(Join-Path $PSScriptRoot ('tests\'+$test+'.cs')))
 & (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:exe ('/out:'+(Join-Path $PSScriptRoot ('bin\'+$test+'.exe'))) @files
 if ($LASTEXITCODE -ne 0) { throw "Build failed: $test" }
}
