param(
 [Parameter(Mandatory=$true)][string]$SetupExe,
 [string]$LegacyPackageDirectory,
 [string]$PreviousSetupExe,
 [switch]$ProtectedIntegrations,
 [switch]$ExpectServerPolicyRefusal
)
$ErrorActionPreference = 'Stop'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$isAdmin = (New-Object Security.Principal.WindowsPrincipal $identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if ($isAdmin -ne [bool]$ProtectedIntegrations) {
 throw 'Use a fresh standard user for basic lifecycle tests, or a disposable elevated runner account for -ProtectedIntegrations.'
}
$app = Join-Path $env:LOCALAPPDATA 'Programs\EmberRGB'
$data = Join-Path $env:LOCALAPPDATA 'EmberRGB'
$startup = Join-Path ([Environment]::GetFolderPath('Startup')) 'EmberRGB.lnk'
$menu = Join-Path ([Environment]::GetFolderPath('Programs')) 'EmberRGB.lnk'
foreach ($path in @($app,$data,$startup,$menu)) {
 if (Test-Path -LiteralPath $path) { throw "The disposable user already has EmberRGB state at $path" }
}
$setup = (Resolve-Path -LiteralPath $SetupExe).Path
$work = Join-Path $env:TEMP ('EmberRGB.SetupTests.'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $work | Out-Null
function Check([bool]$Pass,[string]$Reason) { if (!$Pass) { throw $Reason } }
function Run([string]$File,[string]$Arguments,[int]$Expected=0) {
 $began = [DateTime]::UtcNow.AddSeconds(-1)
 $operationLog = $null
 if ([IO.Path]::GetFileName($File) -eq 'msiexec.exe' -and $Arguments -notmatch '(?i)/l') {
  $operationLog = Join-Path $work ('msi-'+[guid]::NewGuid().ToString('N')+'.log')
  $Arguments += ' /l*v "'+$operationLog+'"'
 }
 $start = New-Object Diagnostics.ProcessStartInfo $File,$Arguments
 $start.UseShellExecute = $false
 $process = [Diagnostics.Process]::Start($start)
 try {
  # Keep a process handle through the bounded wait, including very short Win32 actions.
  [void]$process.Handle
  if (!$process.WaitForExit(120000)) { throw "Timed out waiting for $File" }
  $exitCode = $process.ExitCode
  if ($exitCode -ne $Expected) {
   if (!$operationLog) {
    $recent = Get-ChildItem -LiteralPath $env:TEMP -File -Filter 'EmberRGB-Setup-*.log' |
      Where-Object { $_.LastWriteTimeUtc -ge $began } | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
    if ($recent) { $operationLog = $recent.FullName }
   }
   if ($operationLog -and (Test-Path $operationLog)) {
    if ($env:EMBER_SETUP_EVIDENCE) { Copy-Item -LiteralPath $operationLog -Destination (Join-Path $env:EMBER_SETUP_EVIDENCE 'failed-msi.log') -Force }
    $failure = Select-String -LiteralPath $operationLog -Pattern 'Return value 3' -Context 16,2 | Select-Object -First 1
    if ($failure) { $failure.Context.PreContext; $failure.Line; $failure.Context.PostContext }
    else {
     Select-String -LiteralPath $operationLog -Pattern 'SECUREREPAIR|Rejecting product|forbidden|disallowed|untrusted|not permitted|not allowed' | Select-Object -Last 8 | ForEach-Object { $_.Line }
     Get-Content -LiteralPath $operationLog -Tail 20
    }
   }
   throw "$File returned $exitCode, expected $Expected"
  }
 } finally { $process.Dispose() }
}
function Save-MsiEvidence([string]$Phase) {
 $log = Get-ChildItem -LiteralPath $env:TEMP -File -Filter 'EmberRGB-Setup-*.log' | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
 if (!$log) { return }
 if ($env:EMBER_SETUP_EVIDENCE) { Copy-Item -LiteralPath $log.FullName -Destination (Join-Path $env:EMBER_SETUP_EVIDENCE ($Phase+'-msi.log')) -Force }
 Write-Output "$Phase product state: $(Read-Registration)"
 Select-String -LiteralPath $log.FullName -Pattern 'Feature: Complete','Property\(S\): (REINSTALL|ADDLOCAL|AppDir|LocalPrograms)','Component: IdC337929AA8FD56F0A3BD8D5924BCDAE6','File: .*EmberRGB\.Network\.exe' | Select-Object -Last 12 | ForEach-Object { $_.Line }
}
function Invoke-Sql($Db,[string]$Sql) {
 $view = $Db.OpenView($Sql)
 try { $view.Execute() } finally { $view.Close(); [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($view) }
}
$msi = Join-Path $work 'EmberRGB.msi'
$assembly = [Reflection.Assembly]::LoadFile($setup)
$embedded = $assembly.GetManifestResourceStream('Ember.Setup.Msi')
$file = [IO.File]::Create($msi)
try { $embedded.CopyTo($file) } finally { $file.Dispose(); $embedded.Dispose() }
if ($ExpectServerPolicyRefusal) {
 $controlLog = Join-Path $work 'server-default.log'
 $installer = Join-Path ([Environment]::SystemDirectory) 'msiexec.exe'
 Run $installer ('/i "'+$msi+'" /qn /norestart /l*v "'+$controlLog+'"') 1625
 $reason = Select-String -LiteralPath $controlLog -SimpleMatch 'Non-assigned apps are disabled for non-admin users.' | Select-Object -First 1
 Check ($null -ne $reason -and !(Test-Path $app) -and !(Test-Path $menu)) 'Expected the stock Server policy to reject the unmanaged product before installation'
 Write-Output ("PASS stock Server policy refused the untouched MSI under the standard token. "+$reason.Line)
 return
}
$windowsInstaller = New-Object -ComObject WindowsInstaller.Installer
# Exercise both file rollback and the advertised-product state after publication.
$interruptions = if ($ProtectedIntegrations) { 6500 } else { 4050,6500 }
foreach ($executeAt in $interruptions) {
 $authoring = Join-Path $work "transform-$executeAt.msi"
 $transform = Join-Path $work "rollback-$executeAt.mst"
 Copy-Item -LiteralPath $msi -Destination $authoring
 $reference = $windowsInstaller.OpenDatabase($msi,0)
 $db = $windowsInstaller.OpenDatabase($authoring,1)
 try {
  $view = $db.OpenView("SELECT ``Value`` FROM ``Property`` WHERE ``Property`` = 'ProductCode'")
  $view.Execute()
  $record = $view.Fetch()
  $product = $record.StringData(1)
  $view.Close()
  [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($record)
  [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($view)
  $failAt = $executeAt + 1
  Invoke-Sql $db "INSERT INTO ``InstallExecuteSequence`` (``Action``, ``Sequence``) VALUES ('InstallExecute', $executeAt)"
  Invoke-Sql $db "INSERT INTO ``CustomAction`` (``Action``, ``Type``, ``Target``) VALUES ('FixtureFailure', 19, 'Intentional rollback fixture')"
  Invoke-Sql $db "INSERT INTO ``InstallExecuteSequence`` (``Action``, ``Condition``, ``Sequence``) VALUES ('FixtureFailure', 'EMBER_FIXTURE_FAIL=1', $failAt)"
  $db.Commit()
  [void]$db.GenerateTransform($reference,$transform)
  Check (Test-Path -LiteralPath $transform -PathType Leaf) 'Could not generate the fault-injection transform'
  $db.CreateTransformSummaryInfo($reference,$transform,0,0)
 } finally {
  [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($db)
  [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($reference)
 }
}
# Only the original immutable media is installed. Faults are test-only MST actions.
function Read-Registration {
 $productState = $windowsInstaller.ProductState($product)
 $featureState = if ($productState -eq -1) { 'unregistered' } else {
  try { $windowsInstaller.FeatureState($product,'Complete') } catch { 'unpublished' }
 }
 return "product=$productState Complete=$featureState"
}
$msiexec = Join-Path ([Environment]::SystemDirectory) 'msiexec.exe'
if ($ProtectedIntegrations) {
 # On a disposable admin CI account exercise real demand-task and service ownership.
 # No MQTT credentials, RustDesk, hardware, remote commands or app activation.
 $protectedRoot = Join-Path $env:ProgramFiles 'EmberRGB'
 $protectedData = Join-Path $env:ProgramData 'EmberRGB'
 if ((Test-Path $protectedRoot) -or (Test-Path $protectedData) -or (Get-Service EmberRGB.HomeAssistant,RustDesk -ErrorAction SilentlyContinue) -or (Get-ScheduledTask -TaskName 'EmberRGB.Network.*' -ErrorAction SilentlyContinue)) { throw 'Protected lifecycle tests require a clean, disposable Windows runner.' }
 Run $msiexec ('/i "'+$msi+'" TRANSFORMS="'+$transform+'" /qn /norestart')
 $sid = $identity.User.Value
 Run (Join-Path $app 'EmberRGB.Network.exe') ("--install "+$sid)
 Run (Join-Path $app 'EmberRGB.HomeAssistant.exe') ("--install "+$sid)
 $taskName = 'EmberRGB.Network.'+$sid
 $beforeTask = Export-ScheduledTask -TaskName $taskName
 $credentialPath = Join-Path $protectedData 'HomeAssistant\configuration.dpapi'
 # A disabled synthetic configuration for checking byte-for-byte preservation.
 Add-Type -AssemblyName System.Security
 $disabled = [Text.Encoding]::UTF8.GetBytes('{"Enabled":false}')
 [IO.File]::WriteAllBytes($credentialPath,[Security.Cryptography.ProtectedData]::Protect($disabled,$null,[Security.Cryptography.DataProtectionScope]::LocalMachine))
 $credentialAcl = Get-Acl -LiteralPath $credentialPath
 $credentialAcl.SetOwner((New-Object Security.Principal.SecurityIdentifier 'S-1-5-32-544'))
 Set-Acl -LiteralPath $credentialPath -AclObject $credentialAcl
 $beforeCredential = (Get-FileHash $credentialPath).Hash
 $failureLog = Join-Path $work 'protected-rollback.log'
 Run $msiexec ('/x '+$product+' /qn /norestart EMBER_FIXTURE_FAIL=1 /l*v "'+$failureLog+'"') 1603
 Check ((Get-Content $failureLog -Raw).Contains('Intentional rollback fixture')) 'Uninstall stopped before the injected rollback'
 Check ((Export-ScheduledTask -TaskName $taskName) -eq $beforeTask) 'Failed uninstall removed or changed the network task'
 Check ((Get-Service EmberRGB.HomeAssistant).Status -eq 'Running' -and (Get-FileHash $credentialPath).Hash -eq $beforeCredential) 'Failed uninstall changed the bridge registration or saved data'
 Run $msiexec ("/x "+$product+" /qn /norestart")
 Check (!(Get-Service EmberRGB.HomeAssistant -ErrorAction SilentlyContinue) -and !(Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue) -and !(Test-Path $credentialPath)) 'Committed uninstall did not finish owned protected cleanup'
 Write-Output "PASS failed uninstall preserved both enabled registrations and protected configuration; committed uninstall cleaned the owned task and service. Log: $failureLog"
 return
}
Run $setup '/quiet'
$exe = Join-Path $app 'EmberRGB.exe'
$companion = Join-Path $app 'AmbientLite\AmbientLite.exe'
Check ((Test-Path $exe) -and (Test-Path $companion) -and (Test-Path $menu)) 'Installed payload/shortcut missing'
Check (!(Test-Path $startup)) 'Clean install enabled startup'
Check (!(Get-Service 'EmberRGB.HomeAssistant' -ErrorAction SilentlyContinue)) 'Basic install registered a service'
Check (!(Get-ScheduledTask -TaskName ('EmberRGB.Network.'+$identity.User.Value) -ErrorAction SilentlyContinue)) 'Basic install registered an elevated task'
# First launch exercises the installed entry point under the same standard token.
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$cpuName = ([string](Get-CimInstance Win32_Processor | Select-Object -First 1 -ExpandProperty Name)).Trim()
Check ($cpuName.Length -gt 0) 'The VM did not report a Windows CPU model'
$gui = Start-Process $exe -WorkingDirectory $app -PassThru
try {
 $deadline = [DateTime]::UtcNow.AddSeconds(75)
 $identified = $false
 do {
  Start-Sleep -Milliseconds 500
  $gui.Refresh()
  Check (!$gui.HasExited) 'Installed EmberRGB exited during first launch'
  if ($gui.MainWindowHandle -eq [IntPtr]::Zero) { continue }
  $window = [Windows.Automation.AutomationElement]::FromHandle($gui.MainWindowHandle)
  $visible = @($window.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition) |
    Where-Object { !$_.Current.IsOffscreen } | ForEach-Object { $_.Current.Name })
  $identified = (@($visible | Where-Object { $_ -and $_.IndexOf($cpuName,[StringComparison]::OrdinalIgnoreCase) -ge 0 }).Count -gt 0)
 } while (!$identified -and [DateTime]::UtcNow -lt $deadline)
 Check ($identified -and $gui.Responding) 'First launch did not show a responsive Monitoring page with the Windows CPU model'
 foreach ($name in @('AmbientLite','OpenRGB','HWiNFO64','EmberRGB.Network','EmberRGB.HomeAssistant')) {
  Check (!(Get-Process -Name $name -ErrorAction SilentlyContinue)) "First launch found optional process $name on the clean VM"
 }
 Run $setup '/quiet' 1603
 $gui.Refresh()
 Check (!$gui.HasExited -and $gui.Responding) 'Setup closed the running installation'
} finally {
 # This disposable fixture launched and owns this exact PID. A normal window close sends it to tray.
 if (!$gui.HasExited) { $gui.Kill(); $gui.WaitForExit() }
 $gui.Dispose()
}
# Old update helpers wait outside the update mutex until their parent has exited.
# Reproduce that migration window without downloading or replacing an app.
$stage = Join-Path $data ('Updates\'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stage -Force | Out-Null
$oldHelper = Join-Path $stage 'Updater.exe'
$fixtureCode = 'public static class WaitingUpdater { public static void Main(){System.Threading.Thread.Sleep(120000);} }'
Add-Type -TypeDefinition $fixtureCode -OutputAssembly $oldHelper -OutputType ConsoleApplication
[IO.File]::WriteAllText((Join-Path $stage 'plan.json'),'{"Product":"EmberRGB","Schema":1,"ControlProtocol":1}')
$waiting = Start-Process $oldHelper -PassThru -WindowStyle Hidden
try {
 Run $setup '/quiet' 1603
 Check (!$waiting.HasExited) 'Setup interfered with a running staged updater'
} finally {
 if (!$waiting.HasExited) { $waiting.Kill(); $waiting.WaitForExit() }
 $waiting.Dispose()
}
$installedHash = (Get-FileHash $exe).Hash
$installedVersion = (Get-Item -LiteralPath $exe).VersionInfo.FileVersion
$installedCompanion = (Get-FileHash $companion).Hash
Check ((Get-Item $companion).VersionInfo.FileVersion -eq '0.4.1.1') 'The protected capture companion is missing its patch revision'
New-Item -ItemType Directory -Path $data -Force | Out-Null
$settings = Join-Path $data 'settings.json'
[IO.File]::WriteAllText($settings,'{"StartMinimized":true,"Fixture":"preserve existing preferences"}')
$settingsHash = (Get-FileHash $settings).Hash
$networkHelper = Join-Path $app 'EmberRGB.Network.exe'
$updateHelper = Join-Path $app 'EmberRGB.Update.exe'
$networkHash = (Get-FileHash $networkHelper).Hash
$updateHash = (Get-FileHash $updateHelper).Hash
Remove-Item -LiteralPath $networkHelper
[IO.File]::WriteAllText($updateHelper,'damaged fixture')
Write-Output "Current-account product state before repair: $(Read-Registration)"
Run $setup '/quiet'
Save-MsiEvidence 'repair'
Check ((Test-Path $networkHelper) -and (Get-FileHash $networkHelper).Hash -eq $networkHash -and (Get-FileHash $updateHelper).Hash -eq $updateHash -and (Get-FileHash $settings).Hash -eq $settingsHash) 'Re-running the same setup did not repair the missing/corrupt files while keeping settings'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
New-Item -Path $runKey -Force | Out-Null
$foreignCommand = '"C:\SomeOtherInstallation\External.exe" --startup'
Set-ItemProperty -Path $runKey -Name 'EmberRGB' -Value $foreignCommand
Set-ItemProperty -Path $runKey -Name 'AmbientLite' -Value $foreignCommand
$cachedMsi = @(Get-ChildItem -LiteralPath (Join-Path $data 'SetupCache') -File -Filter '*.msi')
Check ($cachedMsi.Count -eq 1) 'Expected one cache-owned MSI before normal uninstall'
$lockedMedia = [IO.File]::Open($cachedMsi[0].FullName,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
try {
 Run $msiexec "/x $product /qn /norestart"
 Check (!(Test-Path $exe) -and (Test-Path $cachedMsi[0].FullName) -and (Test-Path 'HKCU:\Software\EmberRGB\PendingRemoval')) 'Keep-settings uninstall lost its pending locked-media cleanup'
} finally { $lockedMedia.Dispose() }
Run $setup '/quiet /cleanup'
Check (!(Test-Path $cachedMsi[0].FullName) -and !(Test-Path 'HKCU:\Software\EmberRGB\PendingRemoval') -and (Get-FileHash $settings).Hash -eq $settingsHash) 'Cache retry left setup media or removed retained settings'
Check ((Get-ItemPropertyValue $runKey 'EmberRGB') -eq $foreignCommand -and (Get-ItemPropertyValue $runKey 'AmbientLite') -eq $foreignCommand) 'Uninstall changed a startup value belonging to a different installation'
Check (!(Test-Path $exe) -and !(Test-Path $menu) -and (Get-FileHash $settings).Hash -eq $settingsHash) 'Uninstall removed settings or left managed app files'
New-Item -ItemType Directory -Path $app -Force | Out-Null
if ($LegacyPackageDirectory) {
 Get-ChildItem -LiteralPath $LegacyPackageDirectory -Force | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $app -Recurse }
 Check (Test-Path $exe) 'Legacy package fixture is incomplete'
} else {
 Copy-Item (Join-Path ([Environment]::SystemDirectory) 'whoami.exe') $exe
}
# An unowned file alongside the old payload must survive setup, rollback and uninstall.
$foreign = Join-Path $app 'user-note.txt'
[IO.File]::WriteAllText($foreign,'preserve')
$oldHash = (Get-FileHash $exe).Hash
$oldCompanion = if (Test-Path $companion) { (Get-FileHash $companion).Hash }
if ($LegacyPackageDirectory) { Check ($oldCompanion -and $oldCompanion -ne $installedCompanion) 'Supply a real older companion for migration coverage' }
$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut($startup)
$link.TargetPath = $exe
$link.Arguments = '--startup'
$link.Save()
$startupHash = (Get-FileHash $startup).Hash
$approvalKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder'
New-Item -Path $approvalKey -Force | Out-Null
$approval = [byte[]]@(3,0,0,0,0,0,0,0,0,0,0,0)
New-ItemProperty -Path $approvalKey -Name 'EmberRGB.lnk' -Value $approval -PropertyType Binary -Force | Out-Null
if ($LegacyPackageDirectory) {
 $savedStartup = [IO.File]::ReadAllBytes($startup)
 Run $setup '/quiet'
 Save-MsiEvidence 'legacy-upgrade'
 Check ((Get-FileHash $exe).Hash -eq $installedHash -and (Get-FileHash $companion).Hash -eq $installedCompanion) 'Ordinary legacy upgrade did not replace the application and companion'
 Check ((Get-FileHash $settings).Hash -eq $settingsHash -and $shell.CreateShortcut($startup).TargetPath -eq $exe) 'Ordinary legacy upgrade lost settings or startup'
 Run $msiexec "/x $product /qn /norestart"
 Get-ChildItem -LiteralPath $LegacyPackageDirectory -Force | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $app -Recurse -Force }
 [IO.File]::WriteAllBytes($startup,$savedStartup)
}
$rollbackLog = Join-Path $work 'rollback.log'
# SecureRepair retains the precise source MSI filename across rollback. Exercise
# the same verified bytes, source directory and digest filename as EmberRGB Setup.
$cache = Join-Path $data 'SetupCache'
[void][IO.Directory]::CreateDirectory($cache)
$repairMedia = Join-Path $cache ((Get-FileHash $msi -Algorithm SHA256).Hash+'.msi')
if (!(Test-Path -LiteralPath $repairMedia)) { Copy-Item -LiteralPath $msi -Destination $repairMedia }
Check ((Get-FileHash $repairMedia).Hash -eq (Get-FileHash $msi).Hash) 'Rollback fixture differs from shipped setup media'
foreach ($executeAt in $interruptions) {
 $transform = Join-Path $work "rollback-$executeAt.mst"
 Write-Output "Interrupting migration at sequence $executeAt"
 Write-Output "Product state before interrupted legacy migration: $(Read-Registration)"
 Run $msiexec ('/i "'+$repairMedia+'" TRANSFORMS="'+$transform+'" /qn /norestart EMBER_FIXTURE_FAIL=1 /l*v "'+$rollbackLog+'"') 1603
 Write-Output "Product state after interrupted legacy migration: $(Read-Registration)"
 $interrupted = Get-Content $rollbackLog -Raw
 Check ($interrupted -match 'FileCopy\([^\r\n]*DestName=EmberRGB\.exe[,)]') 'Fault fired before replacing the legacy executable'
 Check ($interrupted.Contains('Intentional rollback fixture')) 'MSI failed before the rollback fixture'
 Check ((Get-FileHash $exe).Hash -eq $oldHash -and (Get-FileHash $settings).Hash -eq $settingsHash -and (Get-FileHash $startup).Hash -eq $startupHash) 'Rollback lost previous files, preferences or startup'
 if ($oldCompanion) { Check ((Get-FileHash $companion).Hash -eq $oldCompanion) 'Rollback lost the older companion' }
}
# A real older versioned file should be upgraded. whoami.exe has a higher
# Windows version and is only a rollback sentinel, so remove it for this path.
if (!$LegacyPackageDirectory) { Remove-Item -LiteralPath $exe }
Run $setup '/quiet'
Save-MsiEvidence 'rollback-retry'
$actualHash = (Get-FileHash $exe).Hash
$afterSettings = (Get-FileHash $settings).Hash
$afterStartup = $shell.CreateShortcut($startup)
Write-Output "Migration executable old=$oldHash expected=$installedHash actual=$actualHash version=$((Get-Item $exe).VersionInfo.FileVersion)"
Write-Output "Migration settings expected=$settingsHash actual=$afterSettings. Startup target=$($afterStartup.TargetPath) arguments=$($afterStartup.Arguments)"
if ($actualHash -ne $installedHash) {
 $migrationLog = Get-ChildItem -LiteralPath $env:TEMP -Filter 'EmberRGB-Setup-*.log' | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
 if ($migrationLog) { Select-String -LiteralPath $migrationLog.FullName -Pattern 'EmberRGB\.exe','Id6C3BFF5F22665CE99BE4353BEA24BBFC','RemoveExistingProducts','ReinstallMode' | Select-Object -Last 45 | ForEach-Object { $_.Line } }
 throw 'Legacy migration did not install the expected application binary'
}
Check ($afterSettings -eq $settingsHash) 'Legacy migration changed the settings file'
# Shell link tracking may refresh target metadata when the executable changes.
# Verify the actual startup command and its approval, including disabled entries.
Check ($afterStartup.TargetPath -eq $exe -and $afterStartup.Arguments -eq '--startup') 'Legacy migration changed the startup command'
$afterApproval = Get-ItemPropertyValue -LiteralPath $approvalKey -Name 'EmberRGB.lnk'
Check ([Convert]::ToBase64String($afterApproval) -eq [Convert]::ToBase64String($approval)) 'Legacy migration changed the disabled startup preference'
Check ((Get-FileHash $companion).Hash -eq $installedCompanion) 'Upgrade retained an old companion or mismatched its capture protocol'
Set-ItemProperty -Path $runKey -Name 'EmberRGB' -Value ('"'+$exe+'" --tray')
Set-ItemProperty -Path $runKey -Name 'AmbientLite' -Value ('"'+$companion+'" --startup')
# A locked setting is a postcommit cleanup failure. Windows Installer still
# removes the product. Setup resumes exactly the purge the user already selected.
$locked = [IO.File]::Open($settings,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::None)
try {
 Run $msiexec "/x $product /qn /norestart EMBER_REMOVE_SETTINGS=1"
 Check (!(Test-Path $exe) -and (Test-Path $settings) -and (Test-Path 'HKCU:\Software\EmberRGB\PendingRemoval')) 'Locked content lost its recoverable cleanup state'
} finally { $locked.Dispose() }
Run $setup '/quiet /cleanup'
Check (!(Test-Path 'HKCU:\Software\EmberRGB\PendingRemoval')) 'Successful retry did not clear its pending cleanup record'
$remainingStartupNames = if (Test-Path -LiteralPath $runKey) { (Get-Item -LiteralPath $runKey).GetValueNames() }
Check ($remainingStartupNames -notcontains 'EmberRGB' -and $remainingStartupNames -notcontains 'AmbientLite') 'Uninstall left an owned legacy startup registration'
Check (!(Test-Path $startup) -and !(Test-Path $menu) -and !(Test-Path $data) -and (Test-Path $foreign)) 'Explicit uninstall cleanup did not preserve ownership boundaries'
Write-Output "PASS clean install, standard-user scope, optional components absent, settings retention and removal, interrupted installation rollback, upgrade and uninstall. Logs: $work"

if ($PreviousSetupExe) {
 # Test the MSI major upgrade from the previous stable release, independent of the
 # older ZIP migration above. The GUID is the shipped 0.16.0 ProductCode.
 $previousProduct = '{D3C5AA48-FB67-5310-B6B8-DDB8CBAAA385}'
 Check ($product -ne $previousProduct) 'The follow-up requires a distinct Windows Installer ProductCode'
 Run (Resolve-Path -LiteralPath $PreviousSetupExe).Path '/quiet'
 Check ($windowsInstaller.ProductState($previousProduct) -eq 5 -and (Get-Item $exe).VersionInfo.FileVersion -eq '0.16.0.0') 'Failed to install the pinned previous stable release'
 $priorSettings = '{"Appearance":"Dark","Restore":true,"ShowDashboardOnStartup":false,"AmbientLaunchConfigured":true,"AmbientOnLaunch":false,"Scenes":[{"Name":"Desk","DpiX":1200,"DpiY":1200}]}'
 [IO.File]::WriteAllText($settings,$priorSettings)
 $previousSettingsHash = (Get-FileHash $settings).Hash
 $profile = Join-Path $data 'display-profiles.xml'
 [IO.File]::WriteAllText($profile,'<profiles />')
 $previousProfileHash = (Get-FileHash $profile).Hash
 $link = $shell.CreateShortcut($startup)
 $link.TargetPath = $exe
 $link.Arguments = '--startup'
 $link.Save()
 New-Item -Path $approvalKey -Force | Out-Null
 New-ItemProperty -Path $approvalKey -Name 'EmberRGB.lnk' -Value $approval -PropertyType Binary -Force | Out-Null
 Run $setup '/quiet'
 Save-MsiEvidence 'previous-rc-upgrade'
 Check ($windowsInstaller.ProductState($product) -eq 5 -and @(-1,2) -contains $windowsInstaller.ProductState($previousProduct)) 'Major upgrade left the old MSI registered or failed to register the successor'
 Check ((Get-FileHash $exe).Hash -eq $installedHash -and (Get-Item $exe).VersionInfo.FileVersion -eq $installedVersion) 'Major upgrade did not install the current host'
 foreach ($helper in @('EmberRGB.Network.exe','EmberRGB.Update.exe','EmberRGB.HomeAssistant.exe','EmberRGB.CpuSensors.exe')) {
  Check ((Get-Item (Join-Path $app $helper)).VersionInfo.FileVersion -eq $installedVersion) "Major upgrade did not install the current $helper"
 }
 Check ((Get-Item $companion).VersionInfo.FileVersion -eq '0.4.1.1') 'Major upgrade lost the pinned companion revision'
 Check ((Get-FileHash $settings).Hash -eq $previousSettingsHash -and (Get-FileHash $profile).Hash -eq $previousProfileHash -and (Test-Path $foreign)) 'Major upgrade lost user settings, display profiles or an unowned file'
 $upgradedLink = $shell.CreateShortcut($startup)
 Check ((Test-Path $menu) -and $upgradedLink.TargetPath -eq $exe -and $upgradedLink.Arguments -eq '--startup') 'Major upgrade lost a shortcut or changed startup behavior'
 $upgradedApproval = Get-ItemPropertyValue -LiteralPath $approvalKey -Name 'EmberRGB.lnk'
 Check ([Convert]::ToBase64String($upgradedApproval) -eq [Convert]::ToBase64String($approval)) 'Major upgrade changed the disabled startup preference'
 Run $msiexec "/x $product /qn /norestart"
 Check (!(Test-Path $exe) -and !(Test-Path $startup) -and (Get-FileHash $settings).Hash -eq $previousSettingsHash) 'Uninstall after major upgrade lost settings or left the app registered for startup'
 Write-Output "PASS genuine 0.16.0 MSI to $installedVersion MSI upgrade, registration replacement, settings preservation and uninstall."
}
