param([switch]$Coral,[switch]$PauseArmoury)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$log = Join-Path $root 'bin\hardware-test.txt'
$service = Get-Service -Name 'SignalRgb.Service' -ErrorAction SilentlyContinue
$resume = $service -and $service.Status -eq 'Running'
$armoury = Get-Service -Name 'ArmouryCrateService' -ErrorAction SilentlyContinue
$resumeArmoury = $PauseArmoury -and $armoury -and $armoury.Status -eq 'Running'
try {
 if ($resume) { Stop-Service -Name 'SignalRgb.Service' -ErrorAction Stop }
 if ($resumeArmoury) { Stop-Service -Name 'ArmouryCrateService' -ErrorAction Stop }
 $arguments = @()
 if ($Coral) { $arguments += '--coral' }
 $ErrorActionPreference = 'Continue'
 & (Join-Path $root 'bin\ProbeAura.exe') @arguments 2>&1 | Out-File $log -Encoding utf8
 $result = $LASTEXITCODE
 Add-Content $log "Probe exit code: $result"
} catch {
 $_ | Out-String | Out-File $log -Encoding utf8
} finally {
 if ($resume) { Start-Service -Name 'SignalRgb.Service' -ErrorAction Continue }
 if ($resumeArmoury) { Start-Service -Name 'ArmouryCrateService' -ErrorAction Continue }
 Add-Content $log 'Paused services restored; AsusFanControlService was not changed.'
}
