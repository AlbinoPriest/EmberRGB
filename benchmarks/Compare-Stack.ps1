[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Baseline,
    [Parameter(Mandatory)][string]$Candidate
)

$ErrorActionPreference = 'Stop'
$before = Get-Content -Raw -LiteralPath $Baseline | ConvertFrom-Json
$after = Get-Content -Raw -LiteralPath $Candidate | ConvertFrom-Json
if ($before.Schema -ne 1 -or $after.Schema -ne 1) {
    throw 'Both input files must use benchmark schema 1.'
}

foreach ($field in 'Scenario', 'WindowsBuild', 'LogicalProcessors', 'WindowSeconds', 'SampleSeconds') {
    if ($before.$field -cne $after.$field) { throw "Incompatible benchmark field $field." }
}
if ($before.Windows.Count -ne $after.Windows.Count) { throw 'Use the same number of windows.' }
if (($before.GroupPatterns | ConvertTo-Json -Compress) -cne ($after.GroupPatterns | ConvertTo-Json -Compress)) {
    throw 'Use identical process group patterns.'
}

for ($index = 0; $index -lt $before.Windows.Count; $index++) {
    $oldWindow = $before.Windows[$index]
    $newWindow = $after.Windows[$index]
    foreach ($old in $oldWindow.Groups) {
        $new = $newWindow.Groups | Where-Object Group -eq $old.Group
        if (!$new) { throw "Missing group $($old.Group) in candidate." }
        $oldProcesses = ($old.Processes.Name | Sort-Object) -join ', '
        $newProcesses = ($new.Processes.Name | Sort-Object) -join ', '
        foreach ($metric in 'CpuSeconds', 'CpuPercentMachine', 'WorkingSetMiB', 'PrivateWorkingSetMiB', 'PrivateCommitMiB', 'MeanBusiestEnginePct') {
            if ($metric -eq 'MeanBusiestEnginePct') {
                $oldValue = $old.Gpu.MeanBusiestEnginePct
                $newValue = $new.Gpu.MeanBusiestEnginePct
                $intervals = $before.WindowSeconds / $before.SampleSeconds
                $comparable = $old.Gpu.PairedIntervals -eq $intervals -and $new.Gpu.PairedIntervals -eq $intervals
            } else {
                $oldValue = $old.Totals.$metric
                $newValue = $new.Totals.$metric
                $comparable = $true
            }
            $delta = if ($comparable -and $null -ne $oldValue -and $null -ne $newValue) {
                [math]::Round($newValue - $oldValue, 4)
            }
            [pscustomobject]@{
                Window = $oldWindow.Window
                Group = $old.Group
                Metric = $metric
                Baseline = $oldValue
                Candidate = $newValue
                Delta = $delta
                BaselineStatus = $old.Status
                CandidateStatus = $new.Status
                BaselineProcesses = $oldProcesses
                CandidateProcesses = $newProcesses
            }
        }
    }
}
