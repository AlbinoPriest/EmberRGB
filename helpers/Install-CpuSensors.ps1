[CmdletBinding()]
param([string]$PayloadDirectory = $PSScriptRoot)

$ErrorActionPreference = 'Stop'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = [Security.Principal.WindowsPrincipal]::new($identity)
if (!$principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
 throw 'Windows administrator approval is required to provision EmberRGB hardware sensors.'
}

$serviceName = 'EmberRGBCpuSensors'
$serviceExe = 'EmberRGB.CpuSensors.exe'
$programFiles = [Environment]::GetFolderPath([Environment+SpecialFolder]::ProgramFiles)
$destination = Join-Path $programFiles 'EmberRGB CPU Sensors'
$binary = Join-Path $destination $serviceExe
$binaryCommand = '"{0}"' -f $binary
$sc = Join-Path $env:SystemRoot 'System32\sc.exe'
$admins = [Security.Principal.SecurityIdentifier]::new([Security.Principal.WellKnownSidType]::BuiltinAdministratorsSid,$null)
$system = [Security.Principal.SecurityIdentifier]::new([Security.Principal.WellKnownSidType]::LocalSystemSid,$null)
$runtime = @('LibreHardwareMonitorLib.dll','BlackSharp.Core.dll','DiskInfoToolkit.dll','HidSharp.dll',
 'RAMSPDToolkit-NDD.dll','System.Buffers.dll','System.Memory.dll','System.Numerics.Vectors.dll',
 'System.Runtime.CompilerServices.Unsafe.dll')
$files = @($serviceExe) + ($runtime | ForEach-Object { 'LibreHardwareMonitor\' + $_ })
$payload = (Resolve-Path -LiteralPath $PayloadDirectory).ProviderPath
$pawnIoKey = 'HKLM:\SYSTEM\CurrentControlSet\Services\PawnIO'
$pawnIoChecksum = '1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032'
$pawnIoPublisher = 'namazso.eu'

function Test-TrustedSid([Security.Principal.SecurityIdentifier]$Sid) {
 return $Sid -eq $admins -or $Sid -eq $system
}

function Assert-ProtectedPath([string]$Path) {
 $item = Get-Item -LiteralPath $Path -Force
 if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected reparse point: $Path" }
 $acl = Get-Acl -LiteralPath $Path
 if (!(Test-TrustedSid $acl.GetOwner([Security.Principal.SecurityIdentifier]))) {
  throw "Unexpected owner for the sensor service path: $Path"
 }
 $writable = [Security.AccessControl.FileSystemRights]'WriteData, AppendData, WriteExtendedAttributes, WriteAttributes, DeleteSubdirectoriesAndFiles, Delete, ChangePermissions, TakeOwnership'
 foreach ($rule in $acl.GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier])) {
  if ($rule.AccessControlType -eq 'Allow' -and ($rule.FileSystemRights -band $writable) -and !(Test-TrustedSid $rule.IdentityReference)) {
   throw "The sensor service path allows writes by an unexpected account: $Path"
  }
 }
}

function Assert-PawnIoDriver {
 $driver = Get-ItemProperty -LiteralPath $pawnIoKey
 if ($driver.Type -ne 1 -or $driver.Start -eq 4 -or !$driver.ImagePath) {
  throw 'The existing PawnIO registration is disabled or incompatible. It was left in place.'
 }
 $path = [Environment]::ExpandEnvironmentVariables([string]$driver.ImagePath).Trim('"')
 if ($path.StartsWith('\SystemRoot\',[StringComparison]::OrdinalIgnoreCase)) {
  $path = Join-Path $env:SystemRoot $path.Substring('\SystemRoot\'.Length)
 } elseif ($path.StartsWith('\??\',[StringComparison]::Ordinal)) {
  $path = $path.Substring(4)
 }
 if (![IO.Path]::IsPathRooted($path) -or [IO.Path]::GetFileName($path) -ine 'PawnIO.sys' -or
  !(Test-Path -LiteralPath $path -PathType Leaf)) {
  throw 'The existing PawnIO registration does not identify a usable driver. It was left in place.'
 }
 $version = $null
 $rawVersion = (Get-Item -LiteralPath $path).VersionInfo.FileVersion
 if (![Version]::TryParse($rawVersion,[ref]$version) -or $version.Major -ne 2 -or $version -lt [Version]'2.2.0' -or
  (Get-AuthenticodeSignature -LiteralPath $path).Status -ne 'Valid') {
  throw 'The existing PawnIO driver does not meet the signed 2.2-or-later version 2 requirement. It was left in place.'
 }
}

function Set-ProtectedOwner([string]$Path) {
 $acl = Get-Acl -LiteralPath $Path
 $acl.SetOwner($admins)
 Set-Acl -LiteralPath $Path -AclObject $acl
}

function Assert-MatchingService($Registered) {
 if ($Registered.PathName -ine $binaryCommand -or $Registered.StartName -ine 'LocalSystem') {
  throw 'The existing sensor service does not match the EmberRGB service registration.'
 }
 Assert-ProtectedPath $destination
 foreach ($item in (Get-ChildItem -LiteralPath $destination -Force)) {
  Assert-ProtectedPath $item.FullName
  if ($item.PSIsContainer) {
   if ($item.Name -ne 'LibreHardwareMonitor') { throw "Unexpected sensor service folder: $($item.FullName)" }
   foreach ($child in (Get-ChildItem -LiteralPath $item.FullName -Force)) {
    Assert-ProtectedPath $child.FullName
    if ($child.PSIsContainer -or $child.Name -notin $runtime) {
     throw "Unexpected sensor runtime entry: $($child.FullName)"
    }
   }
  } elseif ($item.Name -notin $serviceExe,'EmberRGB.CpuSensors.pre-board') {
   throw "Unexpected sensor service entry: $($item.FullName)"
  }
 }
 foreach ($file in $files) {
  if (!(Test-Path -LiteralPath (Join-Path $destination $file) -PathType Leaf)) {
   throw "Missing installed sensor file: $file"
  }
 }
}

$mutexAcl = [Security.AccessControl.MutexSecurity]::new()
foreach ($sid in $admins,$system) {
 $mutexAcl.AddAccessRule([Security.AccessControl.MutexAccessRule]::new($sid,'FullControl','Allow'))
}
$isNew = $false
$mutex = [Threading.Mutex]::new($false,'Global\EmberRGB.CpuSensors.Setup',[ref]$isNew,$mutexAcl)
$held = $false
$stage = Join-Path $programFiles ('EmberRGB CPU Sensors staging ' + [guid]::NewGuid().ToString('N'))
$backup = Join-Path $programFiles ('EmberRGB CPU Sensors backup ' + [guid]::NewGuid().ToString('N'))
$moved = $false
$registeredNew = $false
$backedUp = $false
$restartOld = $false
$reboot = $false
$completed = $false

try {
 try { $held = $mutex.WaitOne([TimeSpan]::FromSeconds(30)) } catch [Threading.AbandonedMutexException] { $held = $true }
 if (!$held) { throw 'Another EmberRGB sensor setup is already running.' }
 $registered = Get-CimInstance Win32_Service -Filter "Name='$serviceName'"
 if ($registered) { Assert-MatchingService $registered }
 elseif (Test-Path -LiteralPath $destination) { throw "An unregistered sensor service directory already exists: $destination" }

 foreach ($file in $files) {
  $source = Join-Path $payload $file
  if (!(Test-Path -LiteralPath $source -PathType Leaf) -or ((Get-Item -LiteralPath $source -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
   throw "Missing or redirected sensor payload file: $file"
  }
 }

 # The installer extracts the payload from its embedded resources into a protected staging directory.
 # Staging a second copy here preserves a verified service directory during repair and lets setup roll back.
 $acl = [Security.AccessControl.DirectorySecurity]::new()
 $acl.SetAccessRuleProtection($true,$false)
 $acl.SetOwner($admins)
 $inherit = [Security.AccessControl.InheritanceFlags]'ContainerInherit, ObjectInherit'
 foreach ($sid in $admins,$system) {
  $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($sid,'FullControl',$inherit,'None','Allow'))
 }
 [IO.Directory]::CreateDirectory($stage,$acl) | Out-Null
 $library = Join-Path $stage 'LibreHardwareMonitor'
 [IO.Directory]::CreateDirectory($library) | Out-Null
 Set-ProtectedOwner $library
 foreach ($file in $files) {
  $stagedFile = Join-Path $stage $file
  Copy-Item -LiteralPath (Join-Path $payload $file) -Destination $stagedFile
  Set-ProtectedOwner $stagedFile
 }

 if (Test-Path -LiteralPath $pawnIoKey) {
  Assert-PawnIoDriver
 } else {
  $bundledDriver = Join-Path $payload 'PawnIO_setup.exe'
  if (!(Test-Path -LiteralPath $bundledDriver -PathType Leaf)) { throw 'Run EmberRGB Setup to provision the bundled PawnIO driver.' }
  $driverSetup = Join-Path $stage 'PawnIO_setup.exe'
  Copy-Item -LiteralPath $bundledDriver -Destination $driverSetup
  $fileLock = [IO.File]::OpenRead($driverSetup)
  try {
   if ((Get-FileHash -InputStream $fileLock -Algorithm SHA256).Hash -ne $pawnIoChecksum) {
    throw 'The bundled PawnIO setup does not match the pinned SHA-256.'
   }
   $certificate = Get-AuthenticodeSignature -LiteralPath $driverSetup
   if ($certificate.Status -ne 'Valid' -or
     $certificate.SignerCertificate.GetNameInfo([Security.Cryptography.X509Certificates.X509NameType]::SimpleName,$false) -ne $pawnIoPublisher) {
    throw 'The bundled PawnIO setup does not have the expected valid Authenticode signature.'
   }
   $install = Start-Process -FilePath $driverSetup -ArgumentList '-install','-silent' -WindowStyle Hidden -Wait -PassThru
   if ($install.ExitCode -notin 0,3010) { throw "PawnIO setup exited with code $($install.ExitCode)." }
   $reboot = $install.ExitCode -eq 3010
  } finally { $fileLock.Dispose() }
  Remove-Item -LiteralPath $driverSetup -Force
  if (!$reboot) { Assert-PawnIoDriver }
 }

 $different = !$registered
 if ($registered) {
  foreach ($file in $files) {
   if ((Get-FileHash -LiteralPath (Join-Path $stage $file)).Hash -ne
       (Get-FileHash -LiteralPath (Join-Path $destination $file)).Hash) { $different = $true; break }
  }
 }
 if ($different) {
  if ($registered) {
   $restartOld = (Get-Service -Name $serviceName).Status -ne 'Stopped'
   if ($restartOld) { Stop-Service -Name $serviceName }
   [IO.Directory]::Move($destination,$backup)
   $backedUp = $true
  }
  [IO.Directory]::Move($stage,$destination)
  $moved = $true
  if (!$registered) {
   New-Service -Name $serviceName -BinaryPathName $binaryCommand -StartupType Automatic -DisplayName 'EmberRGB CPU Sensors' | Out-Null
   $registeredNew = $true
  }
 }
 if (!$reboot -and (Get-Service -Name $serviceName).Status -ne 'Running') { Start-Service -Name $serviceName }
 $completed = $true
} catch {
 $failure = $_
 if ($moved) {
  if ($registeredNew -or $backedUp) { Stop-Service -Name $serviceName -ErrorAction SilentlyContinue }
  if ($registeredNew) {
   & $sc delete $serviceName | Out-Null
   if ($LASTEXITCODE -ne 0) { throw "Could not roll back the sensor service after setup failed: $failure" }
  }
  # Move out of the service path before restoring the previous protected directory.
  [IO.Directory]::Move($destination,$stage)
 }
 if ($backedUp) { [IO.Directory]::Move($backup,$destination) }
 if ($restartOld) { Start-Service -Name $serviceName }
 throw $failure
} finally {
 $cleanup = @($stage)
 if ($completed) { $cleanup += $backup }
 foreach ($path in $cleanup) {
  if (Test-Path -LiteralPath $path) {
   $item = Get-Item -LiteralPath $path -Force
   if ($item.FullName -eq $path -and $item.Parent.FullName -eq $programFiles -and
       !($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    Remove-Item -LiteralPath $path -Recurse -Force -ErrorAction SilentlyContinue
   }
  }
 }
 if ($held) { $mutex.ReleaseMutex() }
 $mutex.Dispose()
}
if ($reboot) { exit 3010 }
exit 0
