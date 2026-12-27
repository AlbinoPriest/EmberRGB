param([Parameter(Mandatory)][string]$BaselineExe,
      [Parameter(Mandatory)][string]$CandidateExe,
      [Parameter(Mandatory)][string]$CandidateRevision,
      [Parameter(Mandatory)][string]$BrokerFixtureExe,
      [Parameter(Mandatory)][string]$Output)
$ErrorActionPreference = 'Stop'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or $env:RUNNER_OS -ne 'Windows') {
    throw 'Optional-helper measurements require a disposable GitHub-hosted Windows runner.'
}
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
if (![Security.Principal.WindowsPrincipal]::new($identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'The disposable runner needs its administrator token to register the fixture service and ETW task.'
}
$sid = $identity.User.Value
$measure = Join-Path (Split-Path $PSScriptRoot) 'Measure-FullStack.ps1'
$profile = Join-Path $env:LOCALAPPDATA 'EmberRGB\settings.json'
$savedProfile = if (Test-Path $profile) { [IO.File]::ReadAllBytes($profile) }
$fixture = [ordered]@{Presets=@();Restore=$false;AmbientLaunchConfigured=$true;AmbientOnLaunch=$false;MonitorSeconds=1;WindowWidth=1240;WindowHeight=800;AppNetworkEnabled=$false}
$revisions = @{baseline='6a20f99f814757f2f11521beda675ce9d988a7d8';candidate=$CandidateRevision}
$executables = @{baseline=$BaselineExe;candidate=$CandidateExe}
$service = 'EmberRGB.HomeAssistant'
$helpers = @{Etw='EmberRGB.Network.exe';HomeAssistant='EmberRGB.HomeAssistant.exe'}

function Get-NetworkTrace {
    $rows = & "$env:SystemRoot\System32\logman.exe" query -ets
    if ($LASTEXITCODE -ne 0) {throw 'Could not enumerate runner ETW sessions.'}
    $rows | Where-Object {$_ -match 'EmberRGB\.Network\.'}
}
function Invoke-Program([string]$path,[string[]]$arguments) {
    # These switches, SIDs and integer ports contain no whitespace. The
    # executable path is separate so a package directory may contain spaces.
    $start = [Diagnostics.ProcessStartInfo]::new($path, ($arguments -join ' '))
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $process = [Diagnostics.Process]::Start($start)
    try {
        # Retain the kernel handle even when registration finishes before the
        # PowerShell caller starts waiting.
        $null = $process.Handle
        if (!$process.WaitForExit(60000)) {throw "Timed out waiting for $path."}
        $code = $process.ExitCode
        if ($null -eq $code) {throw "$path exited without an available process exit code."}
        if ($code -ne 0) {throw "$path exited with code $code."}
    } finally {$process.Dispose()}
}
function Confirm-Workload($kind,$app,$peer) {
    $app.Refresh()
    if ($app.HasExited -or $app.MainWindowHandle -eq [IntPtr]::Zero -or !$app.Responding) {throw 'Monitoring is unavailable.'}
    if ($kind -eq 'Etw') {
        if (!(Get-NetworkTrace)) {throw 'The Windows event trace is inactive.'}
    } else {
        if ($peer.HasExited) {throw 'The loopback MQTT fixture exited.'}
        Invoke-Program $BrokerFixtureExe '--check-resource-broker'
    }
}

# Do not overwrite registrations, broker configurations or workload processes left
# by an earlier task. Every registration below belongs to this disposable run.
if ((Get-Process -Name 'EmberRGB*','HomeAssistantTests' -ErrorAction SilentlyContinue) -or
    (Get-Service -Name $service,'RustDesk' -ErrorAction SilentlyContinue) -or
    (Get-ScheduledTask -TaskName 'EmberRGB.Network.*' -ErrorAction SilentlyContinue) -or
    (Test-Path (Join-Path $env:ProgramFiles 'EmberRGB\HomeAssistant')) -or
    (Test-Path (Join-Path $env:ProgramFiles 'EmberRGB\Network')) -or
    (Test-Path (Join-Path $env:ProgramData 'EmberRGB\HomeAssistant')) -or (Get-NetworkTrace)) {
    throw 'Optional-helper workloads require a clean runner service, task, data and process state.'
}
[IO.Directory]::CreateDirectory((Split-Path $profile)) | Out-Null
try {
    foreach ($kind in 'Etw','HomeAssistant') {
        for ($trial=1; $trial -le 3; $trial++) {
            $order = if ($trial % 2) {'baseline','candidate'} else {'candidate','baseline'}
            foreach ($label in $order) {
                $app = $peer = $helperProcess = $null
                $registered = $false
                $portFile = Join-Path $env:RUNNER_TEMP ('ember-broker-'+[Guid]::NewGuid().ToString('N')+'.port')
                $file = $helpers[$kind]
                $helper = Join-Path (Split-Path $executables[$label]) $file
                # Candidate removal also releases old registrations, service rights and known files.
                $remove = Join-Path (Split-Path $CandidateExe) $file
                try {
                    Invoke-Program $helper @('--install',$sid)
                    $registered = $true
                    if ($kind -eq 'HomeAssistant') {
                        $peer = Start-Process -FilePath $BrokerFixtureExe -ArgumentList ('--resource-broker "'+$portFile+'"') -PassThru -NoNewWindow
                        $timer = [Diagnostics.Stopwatch]::StartNew()
                        do {
                            if ($peer.HasExited -or $timer.Elapsed.TotalSeconds -gt 15) {throw 'Loopback broker did not start.'}
                            Start-Sleep -Milliseconds 100
                            $port = if (Test-Path $portFile) {Get-Content -Raw $portFile}
                        } while (!$port)
                        Invoke-Program $BrokerFixtureExe @('--configure-resource-broker',([int]$port))
                    }
                    $fixture.AppNetworkEnabled = $kind -eq 'Etw'
                    [IO.File]::WriteAllText($profile,($fixture | ConvertTo-Json -Compress))
                    $app = Start-Process -FilePath $executables[$label] -PassThru
                    Start-Sleep -Seconds 30
                    Confirm-Workload $kind $app $peer
                    $workers = @(Get-Process -Name ([IO.Path]::GetFileNameWithoutExtension($file)) -ErrorAction Stop)
                    if ($workers.Count -ne 1) {throw 'Expected a single enabled helper process.'}
                    $helperProcess = $workers[0]
                    $condition = "$kind enabled; Monitoring 1240x800; 1s dashboard; 3s per-app counters; paired trial $trial."
                    if ($kind -eq 'HomeAssistant') {$condition += ' Real service connected to a loopback-only idle MQTT peer; actions disabled.'}
                    $report = Join-Path $Output "$label-$kind-$trial.json"
                    & $measure -Scenario Helper -BuildId $revisions[$label] -Conditions $condition -Intervals 6 -IntervalSeconds 10 -AdditionalProcessNames @('HomeAssistantTests.exe') -OutputFile $report
                    $data = Get-Content -Raw $report | ConvertFrom-Json
                    $ids = $data.Processes.PID
                    if (!$data.Complete -or $app.Id -notin $ids -or $helperProcess.Id -notin $ids -or ($peer -and $peer.Id -notin $ids)) {
                        throw "Incomplete $kind workload: $($data.IncompleteReasons -join ', ')"
                    }
                    Confirm-Workload $kind $app $peer
                } finally {
                    if ($app) {if (!$app.HasExited) {$app.Kill();$app.WaitForExit()};$app.Dispose()}
                    try {
                        if ($kind -eq 'Etw' -and $registered -and !$helperProcess) {
                            $helperProcess = Get-Process -Name 'EmberRGB.Network' -ErrorAction SilentlyContinue | Select-Object -First 1
                        }
                        if ($helperProcess -and $kind -eq 'Etw') {
                            if (!$helperProcess.WaitForExit(10000)) {Write-Warning 'ETW helper is still closing.'}
                        }
                        if ($registered) {Invoke-Program $remove @('--remove',$sid)}
                    } finally {
                        if ($helperProcess) {$helperProcess.Dispose()}
                        if ($peer) {if (!$peer.HasExited) {$peer.Kill();$peer.WaitForExit()};$peer.Dispose()}
                        if (Test-Path -LiteralPath $portFile) {Remove-Item -LiteralPath $portFile}
                    }
                }
            }
        }
    }
} finally {
    if ($null -ne $savedProfile) {[IO.File]::WriteAllBytes($profile,$savedProfile)}
    elseif (Test-Path $profile) {Remove-Item -LiteralPath $profile}
}
