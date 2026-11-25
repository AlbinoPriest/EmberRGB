param([Parameter(Mandatory)][string]$PackageDirectory,
      [Parameter(Mandatory)][string]$SetupExe,
      [Parameter(Mandatory)][string]$Evidence)
$ErrorActionPreference = 'Stop'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or $env:RUNNER_OS -ne 'Windows') {
    throw 'This fixture creates a temporary standard account on a disposable Windows CI runner.'
}
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
if (!([Security.Principal.WindowsPrincipal]::new($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'An administrator runner must approve the fixture setup.'
}
if ((Get-ScheduledTask -TaskName 'EmberRGB.Network.*' -ErrorAction SilentlyContinue) -or
    (Test-Path (Join-Path $env:ProgramFiles 'EmberRGB\Network'))) { throw 'App traffic fixture requires an unused protected registration.' }

$name = 'EmberNet'+[Guid]::NewGuid().ToString('N').Substring(0,9)
$staging = Join-Path $env:ProgramFiles $name
$result = Join-Path $staging 'results'
$client = $account = $null
try {
    [void](New-Item -ItemType Directory $staging)
    [void](New-Item -ItemType Directory $result)
    $approvals=New-Item -ItemType Directory (Join-Path $staging 'approvals')
    foreach ($file in 'NetworkRegistrationTests.exe','EmberRGB.Network.exe') {
        Copy-Item -LiteralPath (Join-Path $PackageDirectory $file) -Destination $staging
    }
    $setup = [Reflection.Assembly]::LoadFile((Resolve-Path -LiteralPath $SetupExe).Path)
    $media = $setup.GetManifestResourceStream('Ember.Setup.Lifecycle')
    try {
        $output = [IO.File]::Create((Join-Path $staging 'Lifecycle.exe'))
        try { $media.CopyTo($output) } finally { $output.Dispose() }
    } finally { $media.Dispose() }
    $password = ConvertTo-SecureString ([Guid]::NewGuid().ToString('N')+'9Dx!') -AsPlainText -Force
    $account = New-LocalUser -Name $name -Password $password
    & icacls $result /grant ('*'+$account.SID.Value+':(OI)(CI)M') | Out-Null
    if ($LASTEXITCODE) {throw 'Cannot stage the isolated test result directory.'}
    $psi = [Diagnostics.ProcessStartInfo]::new((Join-Path $staging 'NetworkRegistrationTests.exe'),('--account-traffic "'+$result+'" '+$PID))
    $psi.UseShellExecute=$false
    $psi.UserName=$name
    $psi.Password=$password
    $psi.Domain=$env:COMPUTERNAME
    $psi.LoadUserProfile=$true
    $psi.WorkingDirectory=$staging
    $client=[Diagnostics.Process]::Start($psi)
    [void]$client.Handle
    foreach ($action in 'install','remove') {
        $request = Join-Path $result ($action+'.request')
        $timer = [Diagnostics.Stopwatch]::StartNew()
        while (!(Test-Path -LiteralPath $request)) {
            if ($client.HasExited -or $timer.Elapsed.TotalSeconds -gt 75) {throw "Standard-account $action request did not arrive."}
            Start-Sleep -Milliseconds 150
        }
        $pipe=[IO.File]::ReadAllText($request)
        if ($pipe -cnotmatch '\AEmberRGB\.Network\.[0-9a-f]{32}\z') {throw 'Rejected invalid consent pipe.'}
        # Trust only the random pipe name from the unprivileged process. The
        # privileged image, action, exact SID and PID all come from this harness.
        $image = if ($action -eq 'install') {'EmberRGB.Network.exe'} else {'Lifecycle.exe'}
        if ($action -eq 'remove') {
            # A partial uninstall can leave an exactly identified task after
            # its protected executable disappeared. The packaged cleanup must
            # still verify and remove that registration for its owner SID.
            $closing=[Diagnostics.Stopwatch]::StartNew()
            while ((Get-ScheduledTask -TaskName ('EmberRGB.Network.'+$account.SID.Value)).State -eq 'Running') {
                if ($closing.Elapsed.TotalSeconds -gt 15) {throw 'Protected app traffic helper did not exit after disconnect.'}
                Start-Sleep -Milliseconds 150
            }
            Remove-Item -LiteralPath (Join-Path $env:ProgramFiles 'EmberRGB\Network\EmberRGB.Network.exe')
        }
        $arguments='--approved-'+$action+' '+$account.SID.Value+' '+$client.Id+' '+$pipe
        $supervisor=[Diagnostics.ProcessStartInfo]::new((Join-Path $staging $image),$arguments)
        $supervisor.UseShellExecute=$false
        $supervisor.WorkingDirectory=$staging
        $approved=[Diagnostics.Process]::Start($supervisor)
        try {
            [void]$approved.Handle
            $reply=Join-Path $approvals.FullName ($action+'.approved')
            [IO.File]::WriteAllText(($reply+'.tmp'),[string]$approved.Id)
            [IO.File]::Move(($reply+'.tmp'),$reply)
            if (!$approved.WaitForExit(60000) -or $approved.ExitCode -ne 0) {throw "Protected $action failed (exit $($approved.ExitCode))."}
        } finally { $approved.Dispose() }
    }
    if (!$client.WaitForExit(30000) -or $client.ExitCode -ne 0) {throw 'Real per-PID network attribution fixture failed.'}
    if (Get-ScheduledTask -TaskName ('EmberRGB.Network.'+$account.SID.Value) -ErrorAction SilentlyContinue) {throw 'The protected task survived cleanup.'}
    if (Test-Path (Join-Path $env:ProgramFiles 'EmberRGB\Network\EmberRGB.Network.exe')) {throw 'The unshared protected helper survived cleanup.'}
} finally {
    $trace=Get-Item -LiteralPath (Join-Path $result 'traffic.log') -ErrorAction SilentlyContinue
    if ($trace -and $account -and $trace.Length -lt 65536 -and !($trace.Attributes -band [IO.FileAttributes]::ReparsePoint) -and
        (Get-Acl -LiteralPath $trace.FullName).GetOwner([Security.Principal.SecurityIdentifier]).Value -eq $account.SID.Value) {
        [void][IO.Directory]::CreateDirectory((Split-Path ([IO.Path]::GetFullPath($Evidence))))
        Copy-Item -LiteralPath (Join-Path $result 'traffic.log') -Destination $Evidence
        Get-Content -LiteralPath $Evidence
    }
    if ($client) { $client.Dispose() }
    if ($account) { Remove-LocalUser -SID $account.SID }
    if (Test-Path -LiteralPath $staging) {Remove-Item -LiteralPath $staging -Recurse -Force}
}
