param([Parameter(Mandatory)][string]$PayloadDirectory)
$ErrorActionPreference = 'Stop'

$principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if (!$principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
 throw 'Lighting provisioning requires the EmberRGB installer administrator approval.'
}
if (![Environment]::Is64BitProcess) { throw 'Lighting provisioning requires 64-bit Windows PowerShell.' }

$payload = Join-Path (Resolve-Path -LiteralPath $PayloadDirectory).ProviderPath 'LightingBackend'
$programFiles = [Environment]::GetFolderPath([Environment+SpecialFolder]::ProgramFiles)
$folder = Join-Path $programFiles 'EmberRGB OpenRGB'
$image = Join-Path $folder 'OpenRGB.exe'
$imageHash = 'E26AE71162795A8ABCFB90C05C1572A00BA06CA63B886ACA57392A0138963B1E'
$zipHash = '63291726C6FC84EB479EF2EE752E97E1187F6CE9C49FD27EEE40DED588A8172A'
$vcHash = '9C02C9ED120F671B900E6B9471D890E3B2414117A7E53F4AE2E855466FA2B7C9'

$registered = Get-Service -Name 'OpenRGB' -ErrorAction SilentlyContinue
if ($registered) {
 if ($registered.Status -eq [ServiceProcess.ServiceControllerStatus]::Stopped -and
     (Test-Path -LiteralPath $image -PathType Leaf) -and
     (Get-ItemPropertyValue 'HKLM:\SYSTEM\CurrentControlSet\Services\OpenRGB' 'ImagePath') -eq ('"{0}"' -f $image) -and
     (Get-FileHash -LiteralPath $image).Hash -eq $imageHash) {
  Write-Output 'Bundled lighting service is already registered for on-demand use.'
 } else {
  Write-Output 'Existing OpenRGB service detected. EmberRGB will use its local SDK connection when available.'
 }
 return
}

$installedOpenRgb = Get-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*',
 'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*',
 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue |
 Where-Object { $_.DisplayName -eq 'OpenRGB' } | Select-Object -First 1
if ($installedOpenRgb -or (Test-Path -LiteralPath (Join-Path $programFiles 'OpenRGB\OpenRGB.exe')) -or
    (Get-Process -Name 'OpenRGB' -ErrorAction SilentlyContinue)) {
 Write-Output 'Existing OpenRGB detected. EmberRGB will use its local SDK connection when available.'
 return
}
if (Test-Path -LiteralPath $folder) { throw 'The bundled lighting directory exists without a registered service. Repair it before retrying setup.' }
if ((Get-Item -LiteralPath $programFiles).Attributes -band [IO.FileAttributes]::ReparsePoint) {
 throw 'The bundled lighting service requires a non-redirected Program Files directory.'
}

function Grant-InteractiveStart {
 $sc = Join-Path $env:SystemRoot 'System32\sc.exe'
 $output = & $sc sdshow OpenRGB
 if ($LASTEXITCODE -ne 0) { throw 'Unable to read the bundled lighting service permissions.' }
 $sddl = $output | Where-Object { $_ -match '^[OGDS]:' } | Select-Object -First 1
 if (!$sddl) { throw 'Bundled lighting service permissions were unavailable.' }
 $acl = [Security.AccessControl.RawSecurityDescriptor]::new($sddl.Trim())
 $interactive = [Security.Principal.SecurityIdentifier]::new([Security.Principal.WellKnownSidType]::InteractiveSid,$null)
 # Query configuration, query status, and start. Configuration changes stay administrative.
 $ace = [Security.AccessControl.CommonAce]::new('None','AccessAllowed',0x15,$interactive,$false,$null)
 $acl.DiscretionaryAcl.InsertAce($acl.DiscretionaryAcl.Count,$ace)
 $updated = $acl.GetSddlForm([Security.AccessControl.AccessControlSections]::All)
 $result = & $sc sdset OpenRGB $updated
 if ($LASTEXITCODE -ne 0) { throw "Unable to grant on-demand lighting access: $result" }
}

function Install-VisualCpp([string]$ProtectedStage) {
 $needed = 'vcruntime140.dll','vcruntime140_1.dll','msvcp140.dll' | Where-Object {
  $dll = Join-Path ([Environment]::SystemDirectory) $_
  !(Test-Path -LiteralPath $dll -PathType Leaf) -or
   ([Diagnostics.FileVersionInfo]::GetVersionInfo($dll).FileMajorPart -lt 14) -or
   ([Diagnostics.FileVersionInfo]::GetVersionInfo($dll).FilePrivatePart -eq 0 -and
    [Diagnostics.FileVersionInfo]::GetVersionInfo($dll).FileBuildPart -eq 0)
 }
 if (!$needed) { return 0 }
 $vc = Join-Path $ProtectedStage 'VC_redist.x64.exe'
 $bundled = Join-Path $payload 'VC_redist.x64.exe'
 if (Test-Path -LiteralPath $bundled -PathType Leaf) { Copy-Item -LiteralPath $bundled -Destination $vc }
 else {
  try {
   $ProgressPreference = 'SilentlyContinue'
   $uri = 'https://download.visualstudio.microsoft.com/download/pr/78d061c5-9ef3-42ab-98ed-3309d1095dc4/9C02C9ED120F671B900E6B9471D890E3B2414117A7E53F4AE2E855466FA2B7C9/VC_redist.x64.exe'
   Invoke-WebRequest -UseBasicParsing -Uri $uri -OutFile $vc -TimeoutSec 30
  } catch { throw 'Device lighting needs the Microsoft Visual C++ x64 runtime. This installer has no runtime payload and the official Microsoft download was unavailable. Re-run EmberRGB Setup with internet access or a build that includes the runtime.' }
 }
 try {
  if ((Get-FileHash -LiteralPath $vc).Hash -ne $vcHash) { throw 'The Microsoft runtime checksum is invalid.' }
  $signature = Get-AuthenticodeSignature -LiteralPath $vc
  if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.GetNameInfo('SimpleName',$false) -ne 'Microsoft Corporation') {
   throw 'Windows could not verify the Microsoft runtime publisher.'
  }
  $process = Start-Process -FilePath $vc -ArgumentList '/install','/quiet','/norestart' -WindowStyle Hidden -Wait -PassThru
  if ($process.ExitCode -notin 0,3010) { throw "The Microsoft runtime installer returned $($process.ExitCode)." }
  return $process.ExitCode
 } finally { Remove-Item -LiteralPath $vc -Force -ErrorAction SilentlyContinue }
}

$stage = Join-Path $programFiles ('EmberRGB OpenRGB stage ' + [guid]::NewGuid().ToString('N'))
$secure = [Security.AccessControl.DirectorySecurity]::new()
$secure.SetAccessRuleProtection($true,$false)
$admins = [Security.Principal.SecurityIdentifier]::new([Security.Principal.WellKnownSidType]::BuiltinAdministratorsSid,$null)
$system = [Security.Principal.SecurityIdentifier]::new([Security.Principal.WellKnownSidType]::LocalSystemSid,$null)
$users = [Security.Principal.SecurityIdentifier]::new([Security.Principal.WellKnownSidType]::BuiltinUsersSid,$null)
$secure.SetOwner($admins)
$inherit = [Security.AccessControl.InheritanceFlags]'ContainerInherit, ObjectInherit'
foreach ($sid in $admins,$system,$users) {
 $rights = if ($sid -eq $users) { 'ReadAndExecute' } else { 'FullControl' }
 $secure.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($sid,$rights,$inherit,'None','Allow'))
}

$moved = $false
$created = $false
try {
 [IO.Directory]::CreateDirectory($stage,$secure) | Out-Null
 Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
 $stream = [IO.File]::OpenRead((Join-Path $payload 'OpenRGB-portable.zip'))
 try {
  if ((Get-FileHash -InputStream $stream).Hash -ne $zipHash) { throw 'The bundled OpenRGB archive checksum is invalid.' }
  $stream.Position = 0
  $zip = [IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Read,$true)
  try {
   $prefix = 'OpenRGB Windows 64-bit/'
   foreach ($entry in $zip.Entries) {
    if (!$entry.FullName.StartsWith($prefix,[StringComparison]::Ordinal)) { throw 'Unexpected OpenRGB archive entry.' }
    if (!$entry.Name) { continue }
    $name = $entry.FullName.Substring($prefix.Length)
    if ($name -notmatch '^(?:[A-Za-z0-9-]+/)?[A-Za-z0-9][A-Za-z0-9_.-]*$' -or $entry.Length -gt 48MB) {
     throw 'Unexpected OpenRGB archive path or size.'
    }
    $target = Join-Path $stage $name
    [IO.Directory]::CreateDirectory((Split-Path $target)) | Out-Null
    [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$target)
   }
  } finally { $zip.Dispose() }
 } finally { $stream.Dispose() }
 if ((Get-FileHash -LiteralPath (Join-Path $stage 'OpenRGB.exe')).Hash -ne $imageHash) {
  throw 'The extracted lighting executable checksum is invalid.'
 }
 foreach ($note in 'openrgb-backend-NOTICES.txt','openrgb-GPL-2.0.txt','openrgb-LGPL-2.1.txt','hidapi-BSD.txt','qt-GPL-3.0.txt','qt-LGPL-3.0.txt') {
  Copy-Item -LiteralPath (Join-Path $payload $note) -Destination $stage
 }
 $config = Join-Path $stage 'service_config'
 [IO.Directory]::CreateDirectory($config) | Out-Null
 [IO.File]::WriteAllText((Join-Path $config 'OpenRGB.json'),'{"Server":{"default_host":"127.0.0.1","default_port":6742,"all_controllers":false}}')
 $runtime = Install-VisualCpp $stage
 foreach ($item in (Get-ChildItem -LiteralPath $stage -Recurse -Force)) {
  $acl = Get-Acl -LiteralPath $item.FullName
  $acl.SetOwner($admins)
  Set-Acl -LiteralPath $item.FullName -AclObject $acl
 }
 [IO.Directory]::Move($stage,$folder)
 $moved = $true
 New-Service -Name 'OpenRGB' -BinaryPathName ('"{0}"' -f $image) -StartupType Manual -DisplayName 'EmberRGB Lighting Backend' | Out-Null
 $created = $true
 Grant-InteractiveStart
 if ($runtime -eq 3010) {
  Write-Output 'Restart Windows to finish the lighting runtime setup.'
  exit 3010
 }
 Write-Output 'Bundled lighting service is ready to start when used.'
} catch {
 if ($created) {
  $result = & (Join-Path $env:SystemRoot 'System32\sc.exe') delete OpenRGB
  if ($LASTEXITCODE -ne 0) { throw "Lighting setup failed and could not roll back its service registration: $result" }
 }
 $cleanup = if ($moved) { $folder } else { $stage }
 if (Test-Path -LiteralPath $cleanup) {
  $resolved = (Get-Item -LiteralPath $cleanup).FullName
  if ($resolved -eq $cleanup -and [IO.Path]::GetDirectoryName($resolved) -eq $programFiles) {
   Remove-Item -LiteralPath $resolved -Recurse -Force
  }
 }
 throw
}
