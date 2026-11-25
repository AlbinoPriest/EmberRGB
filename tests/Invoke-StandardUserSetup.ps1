# Intended for an ephemeral, GitHub-hosted Windows runner.
param([Parameter(Mandatory)][string]$SetupExe,
      [Parameter(Mandatory)][string]$LegacyPackageDirectory)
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
    Copy-Item -LiteralPath $LegacyPackageDirectory -Destination (Join-Path $root 'legacy') -Recurse
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Test-Setup.ps1') -Destination $root
    $password = ConvertTo-SecureString ([Guid]::NewGuid().ToString('N') + 'aD!9') -AsPlainText -Force
    $account = New-LocalUser -Name $name -Password $password -Description 'Temporary EmberRGB installer validation'
    $script = Join-Path $root 'run.ps1'
    @'
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
Start-Transcript -Path (Join-Path $PSScriptRoot 'result\setup.log')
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
    & .\Test-Setup.ps1 -SetupExe (Resolve-Path .\EmberRGB-Setup.exe) -LegacyPackageDirectory (Resolve-Path .\legacy)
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
    $start = [Diagnostics.ProcessStartInfo]::new("$PSHOME\powershell.exe", ('-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + $script + '"'))
    $start.UseShellExecute = $false
    $start.UserName = $name
    $start.Domain = $env:COMPUTERNAME
    $start.Password = $password
    $start.LoadUserProfile = $true
    $start.WorkingDirectory = $root
    $worker = [Diagnostics.Process]::Start($start)
    try {
        if (!$worker.WaitForExit(600000)) { throw 'Standard-user setup tests exceeded ten minutes.' }
        if ($worker.ExitCode -ne 0) { throw "Standard-user lifecycle tests failed ($($worker.ExitCode))." }
    } finally { $worker.Dispose() }
} finally {
    $log = Join-Path $root 'result\setup.log'
    if (Test-Path $log) {
        Get-Content -LiteralPath $log
        Copy-Item -LiteralPath $log -Destination (Join-Path $env:GITHUB_WORKSPACE 'evidence\setup.log')
    }
    if ($account) { Remove-LocalUser -SID $account.SID }
    if (Test-Path $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
