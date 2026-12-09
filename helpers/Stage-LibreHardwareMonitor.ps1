param(
 [Parameter(Mandatory)][string]$OutputDirectory,
 [string]$ArchivePath
)
$ErrorActionPreference = 'Stop'
$version = '0.9.6'
$hash = '086D9F1B5A99E643EDC2CFAAAC16051685B551E4C5AC0B32A57C58C0E529C001'
if (!$ArchivePath) {
 $cache = Join-Path (Split-Path $PSScriptRoot) 'bin\downloads'
 $ArchivePath = Join-Path $cache "LibreHardwareMonitor-$version.zip"
 if (!(Test-Path -LiteralPath $ArchivePath -PathType Leaf)) {
  New-Item -ItemType Directory -Force $cache | Out-Null
  $download = Join-Path $cache ([guid]::NewGuid().ToString('N')+'.tmp')
  try {
   $ProgressPreference = 'SilentlyContinue'
   $url = "https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/download/v$version/LibreHardwareMonitor.zip"
   Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $download
   if ((Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash -ne $hash) { throw 'Downloaded LibreHardwareMonitor archive has the wrong SHA-256.' }
   try { [IO.File]::Move($download, $ArchivePath) }
   catch [IO.IOException] {
    if (!(Test-Path -LiteralPath $ArchivePath -PathType Leaf)) { throw }
   }
  } finally {
   if (Test-Path -LiteralPath $download) { Remove-Item -LiteralPath $download }
  }
 }
}

# Keep only the library and the transitive assemblies it loads on .NET Framework.
$files = @(
 'LibreHardwareMonitorLib.dll','BlackSharp.Core.dll','DiskInfoToolkit.dll','HidSharp.dll',
 'RAMSPDToolkit-NDD.dll','System.Buffers.dll','System.Memory.dll','System.Numerics.Vectors.dll',
 'System.Runtime.CompilerServices.Unsafe.dll'
)
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$stream = [IO.File]::OpenRead((Resolve-Path -LiteralPath $ArchivePath).ProviderPath)
try {
 if ((Get-FileHash -InputStream $stream -Algorithm SHA256).Hash -ne $hash) {
  throw "LibreHardwareMonitor archive has the wrong SHA-256: $ArchivePath"
 }
 $stream.Position = 0
 $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Read)
 try {
  $runtime = Join-Path $OutputDirectory 'LibreHardwareMonitor'
  New-Item -ItemType Directory -Force $runtime | Out-Null
  foreach ($file in $files) {
   $entry = $zip.GetEntry($file)
   if (!$entry) { throw "LibreHardwareMonitor archive is missing $file." }
   [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $runtime $file), $true)
  }
 } finally { $zip.Dispose() }
} finally { $stream.Dispose() }
