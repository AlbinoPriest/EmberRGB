param(
 [Parameter(Mandatory=$true)][string]$SetupExe,
 [string]$LegacyPackageDirectory
)
$ErrorActionPreference = 'Stop'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
if ((New-Object Security.Principal.WindowsPrincipal $identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
 throw 'Run the setup lifecycle test in a fresh standard-user Windows session.'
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
 $process = Start-Process -PassThru -FilePath $File -ArgumentList $Arguments
 if (!$process.WaitForExit(120000)) { throw "Timed out waiting for $File" }
 Check ($process.ExitCode -eq $Expected) "$File returned $($process.ExitCode), expected $Expected"
}
function Invoke-Sql($Db,[string]$Sql) {
 $view = $Db.OpenView($Sql)
 try { $view.Execute() } finally { $view.Close(); [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($view) }
}
$msi = Join-Path $work 'rollback-fixture.msi'
$assembly = [Reflection.Assembly]::LoadFile($setup)
$embedded = $assembly.GetManifestResourceStream('Ember.Setup.Msi')
$file = [IO.File]::Create($msi)
try { $embedded.CopyTo($file) } finally { $file.Dispose(); $embedded.Dispose() }
$windowsInstaller = New-Object -ComObject WindowsInstaller.Installer
$db = $windowsInstaller.OpenDatabase($msi,1)
try {
 $view = $db.OpenView("SELECT ``Value`` FROM ``Property`` WHERE ``Property`` = 'ProductCode'")
 $view.Execute()
 $record = $view.Fetch()
 $product = $record.StringData(1)
 $view.Close()
 [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($record)
 [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($view)
 # Execute the MSI script, then fail before InstallFinalize commits. The shipped MSI has no fault hook.
 Invoke-Sql $db "INSERT INTO ``InstallExecuteSequence`` (``Action``, ``Sequence``) VALUES ('InstallExecute', 6500)"
 Invoke-Sql $db "INSERT INTO ``CustomAction`` (``Action``, ``Type``, ``Target``) VALUES ('FixtureFailure', 19, 'Intentional rollback fixture')"
 Invoke-Sql $db "INSERT INTO ``InstallExecuteSequence`` (``Action``, ``Sequence``) VALUES ('FixtureFailure', 6501)"
 $db.Commit()
} finally { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($db); [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($windowsInstaller) }
$msiexec = Join-Path ([Environment]::SystemDirectory) 'msiexec.exe'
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
$installedHash = (Get-FileHash $exe).Hash
New-Item -ItemType Directory -Path $data -Force | Out-Null
$settings = Join-Path $data 'settings.json'
[IO.File]::WriteAllText($settings,'{"StartMinimized":true,"Fixture":"preserve existing preferences"}')
$settingsHash = (Get-FileHash $settings).Hash
Run $msiexec "/x $product /qn /norestart"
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
$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut($startup)
$link.TargetPath = $exe
$link.Arguments = '--startup'
$link.Save()
$startupHash = (Get-FileHash $startup).Hash
$rollbackLog = Join-Path $work 'rollback.log'
Run $msiexec ('/i "'+$msi+'" /qn /norestart /l*v "'+$rollbackLog+'"') 1603
Check ((Get-Content $rollbackLog -Raw).Contains('Intentional rollback fixture')) 'MSI failed before the rollback fixture'
Check ((Get-FileHash $exe).Hash -eq $oldHash -and (Get-FileHash $settings).Hash -eq $settingsHash -and (Get-FileHash $startup).Hash -eq $startupHash) 'Rollback lost previous files, preferences or startup'
# A real older versioned file should be upgraded. whoami.exe has a higher
# Windows version and is only a rollback sentinel, so remove it for this path.
if (!$LegacyPackageDirectory) { Remove-Item -LiteralPath $exe }
Run $setup '/quiet'
Check ((Get-FileHash $exe).Hash -eq $installedHash -and (Get-FileHash $settings).Hash -eq $settingsHash -and (Get-FileHash $startup).Hash -eq $startupHash) 'Upgrade changed preferences/startup or did not install the expected binary'
Run $msiexec "/x $product /qn /norestart EMBER_REMOVE_SETTINGS=1"
Check (!(Test-Path $startup) -and !(Test-Path $menu) -and !(Test-Path $data) -and (Test-Path $foreign)) 'Explicit uninstall cleanup did not preserve ownership boundaries'
Write-Output "PASS clean install, standard-user scope, optional components absent, settings retention and removal, interrupted installation rollback, upgrade and uninstall. Logs: $work"
