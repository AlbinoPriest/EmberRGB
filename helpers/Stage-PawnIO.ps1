[CmdletBinding()]
param([Parameter(Mandatory)][string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot
$declarations = Get-Content -LiteralPath (Join-Path $repository 'src\HardwarePackages.cs') -Raw
$pin = [regex]::Match($declarations, 'PawnIo\s*=\s*new HardwarePackage\(\s*"[^"]+",\s*"(?<file>[^"]+)",\s*"(?<url>https://[^"]+)",\s*"(?<sha>[A-F0-9]{64})",\s*"[^"]+",\s*"(?<publisher>[^"]+)"\s*\)')
if (!$pin.Success) { throw 'Could not locate the PawnIO package pin.' }
$value = @{}
foreach ($part in 'file','url','sha','publisher') { $value[$part] = $pin.Groups[$part].Value }
if ($value.file -ne 'PawnIO_setup.exe') { throw 'Unexpected PawnIO setup file name.' }
$provisioner = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Install-CpuSensors.ps1') -Raw
if (!$provisioner.Contains($value.sha) -or !$provisioner.Contains($value.publisher)) {
 throw 'PawnIO provisioning and download pins differ.'
}
$cache = Join-Path $repository 'bin\downloads'
New-Item -ItemType Directory -Force -Path $cache,$OutputDirectory | Out-Null
$cached = Join-Path $cache ('PawnIO_setup-' + $value.sha + '.exe')
if (!(Test-Path -LiteralPath $cached -PathType Leaf)) {
 $temporary = Join-Path $cache ([guid]::NewGuid().ToString('N') + '.tmp')
 try {
  $ProgressPreference = 'SilentlyContinue'
  Invoke-WebRequest -UseBasicParsing -Uri $value.url -OutFile $temporary
  if ((Get-FileHash -LiteralPath $temporary -Algorithm SHA256).Hash -ne $value.sha) {
   throw 'The downloaded PawnIO setup does not match the pinned SHA-256.'
  }
  try { [IO.File]::Move($temporary,$cached) }
  catch [IO.IOException] {
   if (!(Test-Path -LiteralPath $cached -PathType Leaf)) { throw }
  }
 } finally {
  if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary -Force }
 }
}
$locked = [IO.File]::OpenRead($cached)
try {
 if ((Get-FileHash -InputStream $locked -Algorithm SHA256).Hash -ne $value.sha) {
  throw 'The cached PawnIO setup does not match the pinned SHA-256.'
 }
 $signature = Get-AuthenticodeSignature -LiteralPath $cached
 if ($signature.Status -ne 'Valid' -or
  $signature.SignerCertificate.GetNameInfo([Security.Cryptography.X509Certificates.X509NameType]::SimpleName,$false) -ne $value.publisher) {
  throw 'The cached PawnIO setup does not have the expected valid Authenticode signature.'
 }
 Copy-Item -LiteralPath $cached -Destination (Join-Path $OutputDirectory $value.file) -Force
} finally {
 $locked.Dispose()
}
