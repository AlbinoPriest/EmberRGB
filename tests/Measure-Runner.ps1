param([Parameter(Mandatory)][string]$BaselineExe,
      [Parameter(Mandatory)][string]$CandidateExe,
      [Parameter(Mandatory)][string]$CandidateRevision,
      [Parameter(Mandatory)][string]$Output,
      [ValidateRange(1,3)][int[]]$Trials = @(1,2,3))
$ErrorActionPreference = 'Stop'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or $env:RUNNER_OS -ne 'Windows') {
    throw 'This comparison uses a disposable GitHub-hosted Windows profile.'
}
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class BenchmarkWindow {
    [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr hwnd, int command);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
}
'@
$measure = Join-Path (Split-Path $PSScriptRoot) 'Measure-FullStack.ps1'
$profile = Join-Path $env:LOCALAPPDATA 'EmberRGB\settings.json'
$previous = if (Test-Path $profile) { [IO.File]::ReadAllBytes($profile) }
[IO.Directory]::CreateDirectory((Split-Path $profile)) | Out-Null
$fixture = '{"Presets":[],"Restore":false,"AmbientLaunchConfigured":true,"AmbientOnLaunch":false,"MonitorSeconds":1,"WindowWidth":1240,"WindowHeight":800}'
$cpuModel = (Get-CimInstance Win32_Processor | Select-Object -First 1 -ExpandProperty Name).Trim()
$startup = @()
$revisions = @{baseline='54084df688a3a5f13abc64b347c1efceaac3d0f4'; candidate=$CandidateRevision}
$executables = @{baseline=$BaselineExe; candidate=$CandidateExe}
function Sample($scenario) {
    $condition = 'GitHub-hosted windows-2022; 1s dashboard; no optional hardware; normal WPF; paired trial ' + $trial
    $report = Join-Path $Output "$label-$scenario-$trial.json"
    & $measure -Scenario $scenario -BuildId $revisions[$label] -Conditions $condition -Intervals 6 -IntervalSeconds 10 -OutputFile $report
    $data = Get-Content $report -Raw | ConvertFrom-Json
    if (!$data.Complete) { throw ("Incomplete stack sample: " + ($data.IncompleteReasons -join ", ")) }
    if ($app.HasExited -or $app.Id -notin $data.Processes.PID) { throw "$scenario lost the application process." }
}
try {
    foreach ($trial in $Trials) {
        $order = if ($trial % 2) { 'baseline','candidate' } else { 'candidate','baseline' }
        foreach ($label in $order) {
            [IO.File]::WriteAllText($profile,$fixture)
            $clock = [Diagnostics.Stopwatch]::StartNew()
            $app = Start-Process -FilePath $executables[$label] -PassThru
            try {
                do {
                    if ($app.HasExited -or $clock.Elapsed.TotalSeconds -gt 45) { throw "$label dashboard did not open." }
                    $app.Refresh()
                    $hwnd = $app.MainWindowHandle
                    if ($hwnd -ne [IntPtr]::Zero -and $app.Responding -and [BenchmarkWindow]::IsWindowVisible($hwnd)) { break }
                    Start-Sleep -Milliseconds 50
                } while ($true)
                $windowMs = $clock.ElapsedMilliseconds
                $ramMs = $modelMs = $null
                $element = [Windows.Automation.AutomationElement]::FromHandle($hwnd)
                do {
                    $names = @($element.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name })
                    if ($null -eq $ramMs -and ($names -match '\d[.,\d]* GiB / \d[.,\d]* GiB')) { $ramMs = $clock.ElapsedMilliseconds }
                    if ($null -eq $modelMs -and ($names -like "*$cpuModel*")) { $modelMs = $clock.ElapsedMilliseconds }
                    if (($null -ne $ramMs -and $null -ne $modelMs) -or $clock.Elapsed.TotalSeconds -gt 15) { break }
                    Start-Sleep -Milliseconds 100
                } while ($true)
                $startup += [pscustomobject]@{Build=$label;Revision=$revisions[$label];Trial=$trial;ResponsiveWindowMs=$windowMs;RamShownMs=$ramMs;CpuModelShownMs=$modelMs;ExpectedCPU=$cpuModel;Kind='Warm filesystem, with UI Automation readiness observation'}
                $startup | ConvertTo-Json | Set-Content (Join-Path $Output 'startup.json')
                $element = $null
                Start-Sleep -Seconds 30
                Sample Monitoring
                [void][BenchmarkWindow]::ShowWindowAsync($hwnd,6)
                Start-Sleep -Seconds 1
                if (![BenchmarkWindow]::IsIconic($hwnd)) { throw 'Window did not minimize.' }
                Sample Minimized
                [void][BenchmarkWindow]::PostMessage($hwnd,0x10,[IntPtr]::Zero,[IntPtr]::Zero)
                Start-Sleep -Seconds 60
                if ([BenchmarkWindow]::IsWindowVisible($hwnd)) { throw 'Window did not hide to tray.' }
                Sample TrayIdle
            } finally {
                if (!$app.HasExited) { $app.Kill(); $app.WaitForExit() }
                $app.Dispose()
            }
        }
    }
    $startup | Format-Table -AutoSize
    Get-ChildItem -LiteralPath $Output -Filter '*.json' | Where-Object Name -Match '^(baseline|candidate)-' | ForEach-Object {
        $run = Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json
        $group = $run.Groups | Where-Object Group -eq 'Ember complete core'
        [pscustomobject]@{File=$_.Name; Processes=$group.Processes; CPU=$group.CpuPercentMachine; PrivateMiB=$group.PrivateWorkingSetMiB; GPU=$group.MeanBusiestGpuEnginePercent}
    } | Format-Table -AutoSize
} finally {
    if ($null -ne $previous) { [IO.File]::WriteAllBytes($profile,$previous) }
    elseif (Test-Path $profile) { Remove-Item -LiteralPath $profile }
}
