param([string]$OutputFile=(Join-Path $PSScriptRoot 'full-stack-comparison.json'),[int]$Intervals=3,[int]$IntervalSeconds=15,
 [ValidateSet('Unspecified','ColdStart','Monitoring','Minimized','TrayIdle','StaticRGB','ScreenSync','Helper','Vendor')][string]$Scenario='Unspecified',
 [string]$BuildId, [string]$Conditions, [string[]]$AdditionalProcessNames=@())
$ErrorActionPreference='Stop'
if($Intervals -lt 1 -or $Intervals -gt 6 -or $IntervalSeconds -lt 5 -or $IntervalSeconds -gt 20){throw 'Use 1–6 intervals of 5–20 seconds.'}
$computer=Get-CimInstance Win32_ComputerSystem
$os=Get-CimInstance Win32_OperatingSystem
$video=@(Get-CimInstance Win32_VideoController -ErrorAction SilentlyContinue | Select-Object Name, DriverVersion)
$all=Get-CimInstance Win32_Process
$services=@(Get-CimInstance Win32_Service | Where-Object {$_.Name -in @('CAMService','OpenRGB','RzActionSvc','Razer Game Manager Service 3','SignalRgb.Service','EmberRGB.HomeAssistant','hass.agent.svc','RustDesk','TeamViewer')})
$camService=@($services | Where-Object Name -eq 'CAMService' | Where-Object ProcessId -gt 0 | ForEach-Object ProcessId)
$hassService=@($services | Where-Object Name -eq 'hass.agent.svc' | Where-Object ProcessId -gt 0 | ForEach-Object ProcessId)
$remoteServices=@($services | Where-Object Name -in @('RustDesk','TeamViewer') | Where-Object ProcessId -gt 0 | ForEach-Object ProcessId)
function StackInventory($processes) {
 foreach($p in $processes){
 $group=switch -Regex ($p.Name){
  '^(EmberRGB(\.(Network|HomeAssistant|CpuSensors|Update))?|AmbientLite|OpenRGB)\.exe$' {'Ember complete core';break}
  '^HWiNFO(32|64)\.exe$' {'HWiNFO';break}
  '^atkexComSvc\.exe$' {'ASUS Com Service';break}
  '^(NZXT CAM|cam_helper)\.exe$' {'CAM';break}
  '^(hwinfo|hwinfo-plugin)\.exe$' {'Stream Deck sensor helpers';break}
  '^StreamDeck\.exe$' {'Shared Stream Deck platform';break}
  '^(GameManagerService3|Razer.*|Synapse.*)\.exe$' {'Razer stack';break}
  '^(SignalRgb.*|Signal-x64|Signal)\.exe$' {'SignalRGB stack';break}
  '^HASS\.Agent.*\.exe$' {'Existing Home Assistant stack';break}
  '^(RustDesk|TeamViewer.*)\.exe$' {'Remote access';break}
  default {if($p.ProcessId -in $camService){'CAM'}elseif($p.ProcessId -in $hassService){'Existing Home Assistant stack'}elseif($p.ProcessId -in $remoteServices){'Remote access'}elseif($p.Name -in $AdditionalProcessNames){'Additional workload components'}}
 }
 if($group){[pscustomobject]@{Name=$p.Name;Id=[uint32]$p.ProcessId;ParentId=$p.ParentProcessId;Created=$p.CreationDate;Group=$group}}
}}
$inventory=@(StackInventory $all)
$incomplete=New-Object 'System.Collections.Generic.List[string]'
function Snapshot {
 $current=@(StackInventory (Get-CimInstance Win32_Process))
 foreach($entry in $current){
  if(!($inventory | Where-Object { $_.Id -eq $entry.Id -and $_.Created -eq $entry.Created })){
   $reason='New workload process during sampling: '+$entry.Name+' PID '+$entry.Id
   if(!$incomplete.Contains($reason)){$incomplete.Add($reason)}
  }
 }
 $process=@(Get-CimInstance Win32_PerfRawData_PerfProc_Process | Where-Object IDProcess -in $inventory.Id)
 $gpu=@(Get-CimInstance Win32_PerfRawData_GPUPerformanceCounters_GPUEngine -ErrorAction SilentlyContinue | Where-Object {$_.Name -match '^pid_(\d+)_' -and [uint32]$Matches[1] -in $inventory.Id})
 [pscustomobject]@{Taken=(Get-Date).ToString('o');Processes=$process;Gpu=$gpu}
}
$snapshots=New-Object 'System.Collections.Generic.List[object]'
$snapshots.Add((Snapshot))
for($i=0;$i -lt $Intervals;$i++){Start-Sleep -Seconds $IntervalSeconds;$snapshots.Add((Snapshot))}
$finalInventory=Get-CimInstance Win32_Process
$rows=@(foreach($entry in $inventory){
 $samples=@(foreach($snapshot in $snapshots){$snapshot.Processes | Where-Object IDProcess -eq $entry.Id | Select-Object -First 1})
 $final=$finalInventory | Where-Object ProcessId -eq $entry.Id | Select-Object -First 1
 if($samples.Count -ne $snapshots.Count -or !$final -or $final.CreationDate -ne $entry.Created){$incomplete.Add('Workload process exited/restarted or lacked counters: '+$entry.Name+' PID '+$entry.Id);continue}
 $first=$samples[0];$last=$samples[-1];$seconds=([double]$last.Timestamp_Sys100NS-[double]$first.Timestamp_Sys100NS)/1e7
 $cpu=([double]$last.PercentProcessorTime-[double]$first.PercentProcessorTime)/1e7
 $intervalCpu=@(for($i=1;$i -lt $samples.Count;$i++){100*([double]$samples[$i].PercentProcessorTime-[double]$samples[$i-1].PercentProcessorTime)/([double]$samples[$i].Timestamp_Sys100NS-[double]$samples[$i-1].Timestamp_Sys100NS)/$computer.NumberOfLogicalProcessors})
 [pscustomobject]@{Process=$entry.Name;PID=$entry.Id;Group=$entry.Group;Seconds=[math]::Round($seconds,3);CpuSeconds=[math]::Round($cpu,5);CpuPercentMachine=[math]::Round(100*$cpu/$seconds/$computer.NumberOfLogicalProcessors,5);IntervalCpuMin=[math]::Round(($intervalCpu | Measure-Object -Minimum).Minimum,5);IntervalCpuMax=[math]::Round(($intervalCpu | Measure-Object -Maximum).Maximum,5);WorkingSetMiB=[math]::Round(($samples | Measure-Object WorkingSet -Average).Average/1MB,2);PrivateWorkingSetMiB=[math]::Round(($samples | Measure-Object WorkingSetPrivate -Average).Average/1MB,2);PrivateCommitMiB=[math]::Round(($samples | Measure-Object PrivateBytes -Average).Average/1MB,2)}
})
$groups=@(foreach($group in $rows | Group-Object Group){
 $engineIntervals=@(for($i=1;$i -lt $snapshots.Count;$i++){
  $engineTotals=@{}
  foreach($end in $snapshots[$i].Gpu){if($end.Name -notmatch '^pid_(\d+)_(.+)$'){continue};$processId=[uint32]$Matches[1];$engine=$Matches[2];if($processId -notin $group.Group.PID){continue};$start=$snapshots[$i-1].Gpu | Where-Object Name -eq $end.Name | Select-Object -First 1;if(!$start){continue};$duration=[double]$end.Timestamp_Sys100NS-[double]$start.Timestamp_Sys100NS;if($duration -le 0){continue};$busy=100*([double]$end.RunningTime-[double]$start.RunningTime)/$duration;if($busy -ge 0){$engineTotals[$engine]+=$busy}}
  if($engineTotals.Count){($engineTotals.Values | Measure-Object -Maximum).Maximum}
 })
 [pscustomobject]@{Group=$group.Name;Processes=$group.Count;CpuPercentMachine=[math]::Round(($group.Group | Measure-Object CpuPercentMachine -Sum).Sum,5);WorkingSetMiB=[math]::Round(($group.Group | Measure-Object WorkingSetMiB -Sum).Sum,2);PrivateWorkingSetMiB=[math]::Round(($group.Group | Measure-Object PrivateWorkingSetMiB -Sum).Sum,2);PrivateCommitMiB=[math]::Round(($group.Group | Measure-Object PrivateCommitMiB -Sum).Sum,2);MeanBusiestGpuEnginePercent=if($engineIntervals.Count){[math]::Round(($engineIntervals | Measure-Object -Average).Average,3)}else{$null}}
})
$drivers=@(Get-CimInstance Win32_SystemDriver | Where-Object {$_.Name -match '^(PawnIO|HWiNFO_\d+|cpuz\d+)$'} | Select-Object Name,State,StartMode)
if(!$rows.Count){$incomplete.Add('No matching workload process had valid counters.')}
foreach($issue in $incomplete){Write-Warning $issue}
$report=[pscustomobject]@{Scenario=$Scenario;BuildId=$BuildId;Conditions=$Conditions;Complete=($incomplete.Count -eq 0);IncompleteReasons=@($incomplete.ToArray());SystemModel=$computer.Model;OperatingSystem=$os.Caption;WindowsBuild=$os.BuildNumber;DisplayAdapters=$video;IntervalSeconds=$IntervalSeconds;Started=$snapshots[0].Taken;Finished=$snapshots[$snapshots.Count-1].Taken;LogicalProcessors=$computer.NumberOfLogicalProcessors;PhysicalMemoryGiB=[math]::Round($computer.TotalPhysicalMemory/1GB,2);SnapshotCount=$snapshots.Count;Method='Simultaneous Windows raw process CPU counters, four memory snapshots by default, and raw GPU engine running-time deltas. Workload and window state unchanged by script. Group GPU is the busiest reported engine per interval, averaged; not total GPU utilization. Working-set sums include shared pages; private commit is not resident RAM. Driver/kernel/DWM attribution is outside per-process totals.';Groups=$groups;Processes=$rows;Drivers=$drivers;Services=@($services | Select-Object Name,State,StartMode,ProcessId)}
$report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $OutputFile -Encoding UTF8
$report.Groups | Format-Table -AutoSize
Write-Output ('Saved '+$OutputFile)
