# Intended for an ephemeral, GitHub-hosted Windows runner.
param([Parameter(Mandatory)][string]$SetupExe,
      [Parameter(Mandatory)][string]$LegacyPackageDirectory,
      [string]$PreviousSetupExe)
$ErrorActionPreference = 'Stop'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or $env:RUNNER_OS -ne 'Windows') {
    throw 'Run this account-creation harness on a disposable GitHub-hosted Windows runner.'
}
$suffix = [Guid]::NewGuid().ToString('N').Substring(0,10)
$name = 'EmberRC' + $suffix
$root = Join-Path $env:PUBLIC $name
$account = $null
try {
    New-Item -Type Directory $root | Out-Null
    $setup = Join-Path $root 'EmberRGB-Setup.exe'
    Copy-Item -LiteralPath $SetupExe -Destination $setup
    if ($PreviousSetupExe) { Copy-Item -LiteralPath $PreviousSetupExe -Destination (Join-Path $root 'Previous-Setup.exe') }
    Copy-Item -LiteralPath $LegacyPackageDirectory -Destination (Join-Path $root 'legacy') -Recurse
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Test-Setup.ps1') -Destination $root
    $password = ConvertTo-SecureString ([Guid]::NewGuid().ToString('N') + 'aD!9') -AsPlainText -Force
    $account = New-LocalUser -Name $name -Password $password -Description 'Temporary EmberRGB installer validation'
    $script = Join-Path $root 'run.ps1'
    @'
param([switch]$ServerDefaultControl)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$logName = if ($ServerDefaultControl) { 'result\server-default.log' } else { 'result\setup.log' }
Start-Transcript -Path (Join-Path $PSScriptRoot $logName)
try {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    if ([Security.Principal.WindowsPrincipal]::new($identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Expected an unelevated standard account.'
    }
    # A secondary logon loads HKCU but Explorer has never initialized this new profile.
    # Resolve paths for the actual test SID and materialize its standard shell folders.
    $folder = [Environment+SpecialFolder]
    $create = [Environment+SpecialFolderOption]::Create
    $env:USERPROFILE = [Environment]::GetFolderPath($folder::UserProfile,$create)
    $env:APPDATA = [Environment]::GetFolderPath($folder::ApplicationData,$create)
    $env:LOCALAPPDATA = [Environment]::GetFolderPath($folder::LocalApplicationData,$create)
    foreach ($kind in @($folder::Programs,$folder::Startup)) {
        $path = [Environment]::GetFolderPath($kind,$create)
        if ([string]::IsNullOrWhiteSpace($path)) { throw "Uninitialized shell folder $kind for $($identity.User.Value)" }
    }
    $env:TEMP = $env:TMP = Join-Path $env:LOCALAPPDATA 'Temp'
    [void][IO.Directory]::CreateDirectory($env:TEMP)
    $userElevation = Get-ItemPropertyValue -LiteralPath 'HKCU:\Software\Policies\Microsoft\Windows\Installer' -Name AlwaysInstallElevated -ErrorAction SilentlyContinue
    if ($null -ne $userElevation -and $userElevation -ne 0) { throw 'The test profile must not enable AlwaysInstallElevated.' }
    $env:EMBER_SETUP_EVIDENCE = Join-Path $PSScriptRoot 'result'
    $previous = @{}
    if (Test-Path -LiteralPath '.\Previous-Setup.exe') { $previous.PreviousSetupExe = (Resolve-Path -LiteralPath '.\Previous-Setup.exe').Path }
    & .\Test-Setup.ps1 @previous -ExpectServerPolicyRefusal:$ServerDefaultControl -SetupExe (Resolve-Path .\EmberRGB-Setup.exe) -LegacyPackageDirectory (Resolve-Path .\legacy)
} catch {
    Write-Output $_.Exception
    Write-Output $_.ScriptStackTrace
    exit 1
} finally {
    Stop-Transcript
}
'@ | Set-Content -LiteralPath $script
    $result = New-Item -Type Directory -Path (Join-Path $root 'result')
    & icacls $root /grant ("*"+$account.SID.Value+':(OI)(CI)RX') | Out-Null
    if ($LASTEXITCODE) { throw 'Could not grant read access to the staged setup.' }
    & icacls $result.FullName /grant ("*"+$account.SID.Value+':(OI)(CI)M') | Out-Null
    if ($LASTEXITCODE) { throw 'Could not grant write access to lifecycle logs.' }
    function Run-StandardUser([bool]$ServerDefaultControl) {
        $arguments = '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$script+'"'
        if ($ServerDefaultControl) { $arguments += ' -ServerDefaultControl' }
        $start = [Diagnostics.ProcessStartInfo]::new("$PSHOME\powershell.exe", $arguments)
        $start.UseShellExecute = $false
        $start.UserName = $name
        $start.Domain = $env:COMPUTERNAME
        $start.Password = $password
        $start.LoadUserProfile = $true
        $start.WorkingDirectory = $root
        $worker = [Diagnostics.Process]::Start($start)
        try {
            [void]$worker.Handle
            if (!$worker.WaitForExit(600000)) { throw 'Standard-user setup tests exceeded ten minutes.' }
            if ($worker.ExitCode -ne 0) { throw "Standard-user lifecycle tests failed ($($worker.ExitCode))." }
        } finally { $worker.Dispose() }
    }
    $policyPath = 'SOFTWARE\Policies\Microsoft\Windows\Installer'
    $machine = [Microsoft.Win32.Registry]::LocalMachine
    $key = $machine.OpenSubKey($policyPath)
    $keyExisted = $null -ne $key
    try {
        $disableMsi = if ($key) { $key.GetValue('DisableMSI') }
        $alwaysElevated = if ($key) { $key.GetValue('AlwaysInstallElevated') }
        $disableUserInstalls = if ($key) { $key.GetValue('DisableUserInstalls') }
    } finally { if ($key) { $key.Dispose() } }
    $os = Get-CimInstance Win32_OperatingSystem
    Write-Output ("Hosted MSI test baseline " + (@{OperatingSystem=$os.Caption;ProductType=$os.ProductType;DisableMSI=$disableMsi;AlwaysInstallElevated=$alwaysElevated;DisableUserInstalls=$disableUserInstalls} | ConvertTo-Json -Compress))
    if (($null -ne $disableMsi -and $disableMsi -ne 0) -or $alwaysElevated -gt 0 -or $disableUserInstalls -gt 0) {
        throw 'The runner has an explicit Windows Installer restriction or elevation policy. Its configured policy is preserved.'
    }
    $changedDefault = $false
    try {
        if ($os.ProductType -eq 3 -and $null -eq $disableMsi) {
            # Test and record the documented Server unmanaged-MSI refusal first.
            # Model the client Windows default only on this disposable hosted Server.
            Run-StandardUser $true
            $key = $machine.CreateSubKey($policyPath)
            try {
                if ($null -ne $key.GetValue('DisableMSI')) { throw 'An explicit policy appeared during the control run.' }
                $key.SetValue('DisableMSI',0,[Microsoft.Win32.RegistryValueKind]::DWord)
                $changedDefault = $true
            } finally { $key.Dispose() }
            Write-Output 'Testing client-style per-user MSI installs as the same standard account. AlwaysInstallElevated stays disabled.'
        }
        Run-StandardUser $false
    } finally {
        if ($changedDefault) {
            $key = $machine.OpenSubKey($policyPath,$true)
            try {
                if ($key.GetValue('DisableMSI') -ne 0) { throw 'The policy changed independently. Its current value is preserved.' }
                $key.DeleteValue('DisableMSI')
                $empty = $key.ValueCount -eq 0 -and $key.SubKeyCount -eq 0
            } finally { $key.Dispose() }
            if (!$keyExisted -and $empty) { $machine.DeleteSubKey($policyPath,$false) }
            Write-Output 'Restored the hosted Server MSI default.'
        }
    }
} finally {
    foreach ($logName in @('server-default.log','setup.log','repair-msi.log','legacy-upgrade-msi.log','rollback-retry-msi.log','previous-rc-upgrade-msi.log','failed-msi.log')) {
        $log = Join-Path $root ('result\'+$logName)
        if (Test-Path -LiteralPath $log) {
            if ($logName -notlike '*-msi.log') { Get-Content -LiteralPath $log }
            Copy-Item -LiteralPath $log -Destination (Join-Path $env:GITHUB_WORKSPACE ('evidence\'+$logName))
        }
    }
    if ($account) { Remove-LocalUser -SID $account.SID }
    if (Test-Path $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
