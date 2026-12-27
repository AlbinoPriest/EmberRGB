[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Build,
    [Parameter(Mandatory)][string]$Scenario,
    [Parameter(Mandatory)][string]$OutputPath,
    [ValidateRange(1, 12)][int]$Windows = 1,
    [ValidateRange(1, 300)][int]$WindowSeconds = 300,
    [ValidateRange(1, 60)][int]$SampleSeconds = 5,
    [string[]]$AdditionalProcessNames = @()
)

$ErrorActionPreference = 'Stop'
if ($WindowSeconds % $SampleSeconds -ne 0) {
    throw 'WindowSeconds must be divisible by SampleSeconds.'
}
$outputFile = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
if (Test-Path -LiteralPath $outputFile) {
    throw 'Choose a new output file.'
}
if (!(Test-Path -LiteralPath (Split-Path -Parent $outputFile) -PathType Container)) {
    throw 'Create the output directory before collecting.'
}

$groups = [ordered]@{
    EmberRGB = '^(EmberRGB(\.(Network|HomeAssistant|CpuSensors|Update))?|OpenRGB|AmbientLite)$'
    HWiNFO = '^HWiNFO(32|64)$'
    AsusComService = '^(atkexComSvc)$'
    CAM = '^(NZXT CAM|cam_helper|CAMService)$'
    SignalRGB = '^(SignalRgb.*|Signal-x64|Signal)$'
    Razer = '^(GameManagerService3|Razer.*|Synapse.*)$'
    HomeAssistant = '^HASS\.Agent.*$'
    StreamDeck = '^(StreamDeck|hwinfo|hwinfo-plugin)$'
    RemoteAccess = '^(RustDesk|TeamViewer.*|sunshine|sunshinesvc)$'
}
if ($AdditionalProcessNames.Count) {
    $escapedNames = $AdditionalProcessNames | ForEach-Object { [regex]::Escape(($_ -replace '\.exe$', '')) }
    $groups.Add('Additional', '^(' + ($escapedNames -join '|') + ')$')
}
$logicalProcessors = (Get-CimInstance Win32_ComputerSystem -Property NumberOfLogicalProcessors).NumberOfLogicalProcessors
$identity = @{}
$engineIds = @{}
$clock = [Diagnostics.Stopwatch]::new()

function Get-Sample {
    $byPid = @{}
    $processRows = @(
        Get-CimInstance Win32_PerfRawData_PerfProc_Process -Property Name, IDProcess, ElapsedTime, Timestamp_Sys100NS, PercentProcessorTime, WorkingSet, WorkingSetPrivate, PrivateBytes |
            ForEach-Object {
                $name = $_.Name -replace '#\d+$', ''
                foreach ($entry in $groups.GetEnumerator()) {
                    if ($name -notmatch $entry.Value) { continue }
                    $key = "$($_.IDProcess)/$($_.ElapsedTime)"
                    if (!$identity.ContainsKey($key)) { $identity[$key] = $identity.Count + 1 }
                    $process = [pscustomobject]@{
                        Id = $identity[$key]
                        Name = $name
                        Group = $entry.Key
                        CounterTicks = [long]$_.Timestamp_Sys100NS
                        CpuTicks = [long]$_.PercentProcessorTime
                        WorkingSetBytes = [long]$_.WorkingSet
                        PrivateWorkingSetBytes = [long]$_.WorkingSetPrivate
                        PrivateCommitBytes = [long]$_.PrivateBytes
                    }
                    $byPid[[long]$_.IDProcess] = $process.Id
                    $process
                    break
                }
            }
    )
    $gpuAvailable = $true
    try {
        $gpuRows = @(
            foreach ($engine in Get-CimInstance Win32_PerfRawData_GPUPerformanceCounters_GPUEngine -Property Name, Timestamp_Sys100NS, RunningTime) {
                if ($engine.Name -notmatch '^pid_(\d+)_(.+)$') { continue }
                $processId = $byPid[[long]$Matches[1]]
                if (!$processId) { continue }
                $engineKey = $Matches[2]
                if (!$engineIds.ContainsKey($engineKey)) { $engineIds[$engineKey] = $engineIds.Count + 1 }
                [pscustomobject]@{
                    Id = $processId
                    Engine = $engineIds[$engineKey]
                    CounterTicks = [long]$engine.Timestamp_Sys100NS
                    RunningTicks = [long]$engine.RunningTime
                }
            }
        )
    } catch {
        $gpuAvailable = $false
        $gpuRows = @()
    }
    [pscustomobject]@{
        Seconds = [math]::Round($clock.Elapsed.TotalSeconds, 3)
        Processes = $processRows
        GpuAvailable = $gpuAvailable
        GpuEngines = $gpuRows
    }
}

$samples = [Collections.Generic.List[object]]::new()
$samplesPerWindow = $WindowSeconds / $SampleSeconds
$clock.Start()
for ($index = 0; $index -le $Windows * $samplesPerWindow; $index++) {
    $delay = $index * $SampleSeconds - $clock.Elapsed.TotalSeconds
    if ($delay -gt 0) { Start-Sleep -Milliseconds ([int][math]::Ceiling(1000 * $delay)) }
    $samples.Add((Get-Sample))
}

function Get-GpuMean($window, $processIds) {
    if ($window.GpuAvailable -contains $false) { return }
    $percentages = @(
        for ($i = 1; $i -lt $window.Count; $i++) {
            $previous = @{}
            foreach ($engine in $window[$i - 1].GpuEngines) {
                $previous["$($engine.Id)/$($engine.Engine)"] = $engine
            }
            $totals = @{}
            foreach ($engine in $window[$i].GpuEngines) {
                if ($engine.Id -notin $processIds) { continue }
                $start = $previous["$($engine.Id)/$($engine.Engine)"]
                if (!$start) { continue }
                $elapsed = $engine.CounterTicks - $start.CounterTicks
                $busy = $engine.RunningTicks - $start.RunningTicks
                if ($elapsed -le 0 -or $busy -lt 0) { continue }
                $totals[$engine.Engine] += 100 * $busy / $elapsed
            }
            if ($totals.Count) { ($totals.Values | Measure-Object -Maximum).Maximum }
        }
    )
    [pscustomobject]@{
        MeanBusiestEnginePct = if ($percentages.Count) {
            [math]::Round(($percentages | Measure-Object -Average).Average, 4)
        }
        PairedIntervals = $percentages.Count
    }
}

$summary = @(
    for ($index = 0; $index -lt $Windows; $index++) {
        $firstIndex = $index * $samplesPerWindow
        $window = $samples[$firstIndex..($firstIndex + $samplesPerWindow)]
        $first = $window[0]
        $last = $window[-1]
        $summaryGroups = @(
            foreach ($group in $groups.Keys) {
                $identities = @($window.Processes | Where-Object Group -eq $group | Group-Object Id)
                $unstable = @($identities | Where-Object Count -ne $window.Count)
                $rows = @(
                    foreach ($instance in $identities) {
                        if ($instance.Count -ne $window.Count) { continue }
                        $start = $instance.Group[0]
                        $end = $instance.Group[-1]
                        $duration = ($end.CounterTicks - $start.CounterTicks) / 1e7
                        $cpuSeconds = ($end.CpuTicks - $start.CpuTicks) / 1e7
                        if ($duration -le 0 -or $cpuSeconds -lt 0) {
                            $unstable += $instance
                            continue
                        }
                        [pscustomobject]@{
                            Id = $start.Id
                            Name = $start.Name
                            CpuSeconds = $cpuSeconds
                            CpuPercentMachine = 100 * $cpuSeconds / $duration / $logicalProcessors
                            WorkingSetMiB = ($instance.Group | Measure-Object WorkingSetBytes -Average).Average / 1MB
                            PrivateWorkingSetMiB = ($instance.Group | Measure-Object PrivateWorkingSetBytes -Average).Average / 1MB
                            PrivateCommitMiB = ($instance.Group | Measure-Object PrivateCommitBytes -Average).Average / 1MB
                        }
                    }
                )
                $totals = [ordered]@{}
                foreach ($metric in 'CpuSeconds', 'CpuPercentMachine', 'WorkingSetMiB', 'PrivateWorkingSetMiB', 'PrivateCommitMiB') {
                    $totals[$metric] = if ($rows.Count -and !$unstable.Count) {
                        [math]::Round(($rows | Measure-Object $metric -Sum).Sum, 4)
                    }
                }
                $status = if ($unstable.Count) { 'Incomplete' } elseif ($rows.Count) { 'Complete' } else { 'Absent' }
                [pscustomobject]@{
                    Group = $group
                    Status = $status
                    Totals = [pscustomobject]$totals
                    Gpu = if ($status -eq 'Complete') { Get-GpuMean $window $rows.Id }
                    Processes = $rows
                    IncompleteProcesses = @($unstable | ForEach-Object { $_.Group[0] | Select-Object Id, Name })
                }
            }
        )
        [pscustomobject]@{
            Window = $index + 1
            MeasuredSeconds = [math]::Round($last.Seconds - $first.Seconds, 3)
            Groups = $summaryGroups
        }
    }
)

# Remove absolute provider timestamps before writing the raw sample data.
$processEpoch = $samples.Processes | Select-Object -First 1 -ExpandProperty CounterTicks
$gpuEpoch = $samples.GpuEngines | Select-Object -First 1 -ExpandProperty CounterTicks
foreach ($sample in $samples) {
    foreach ($process in $sample.Processes) { $process.CounterTicks -= [long]$processEpoch }
    foreach ($engine in $sample.GpuEngines) { $engine.CounterTicks -= [long]$gpuEpoch }
}
$report = [pscustomobject]@{
    Schema = 1
    Build = $Build
    Scenario = $Scenario
    WindowsBuild = [Environment]::OSVersion.Version.Build
    LogicalProcessors = $logicalProcessors
    WindowSeconds = $WindowSeconds
    SampleSeconds = $SampleSeconds
    GroupPatterns = [pscustomobject]$groups
    Windows = $summary
    Samples = @($samples.ToArray())
}
$json = $report | ConvertTo-Json -Depth 10
$stream = [IO.File]::Open($outputFile, [IO.FileMode]::CreateNew)
try {
    $writer = [IO.StreamWriter]::new($stream)
    try { $writer.WriteLine($json) } finally { $writer.Dispose() }
} finally {
    $stream.Dispose()
}
Write-Output "Saved $outputFile"
