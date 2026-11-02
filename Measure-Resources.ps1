param([int]$Seconds = 30)
$ErrorActionPreference = 'Stop'
if ($Seconds -lt 5 -or $Seconds -gt 60) { throw 'Use a measurement window between 5 and 60 seconds.' }
$entries = foreach ($process in Get-Process EmberRGB,EmberRGB.Network,EmberRGB.HomeAssistant,OpenRGB,AmbientLite,HWiNFO64 -ErrorAction SilentlyContinue) {
 try { [pscustomobject]@{ Id=$process.Id; Name=$process.ProcessName; Cpu=$process.TotalProcessorTime.TotalSeconds } } catch { Write-Warning "Cannot measure process $($process.Id)." }
}
$watch = [Diagnostics.Stopwatch]::StartNew()
Start-Sleep -Seconds $Seconds
$rows = foreach ($entry in $entries) {
 try {
  $process = Get-Process -Id $entry.Id -ErrorAction Stop
  $delta = $process.TotalProcessorTime.TotalSeconds - $entry.Cpu
  [pscustomobject]@{Process=$entry.Name;ProcessId=$entry.Id;ElapsedSeconds=[math]::Round($watch.Elapsed.TotalSeconds,2);CpuSeconds=[math]::Round($delta,4);CpuPercentOfMachine=[math]::Round(100*$delta/$watch.Elapsed.TotalSeconds/[Environment]::ProcessorCount,4);WorkingSetMiB=[math]::Round($process.WorkingSet64/1MB,2);PrivateMiB=[math]::Round($process.PrivateMemorySize64/1MB,2)}
 } catch { Write-Warning "Process $($entry.Id) exited or could not be measured." }
}
$rows | ConvertTo-Json
