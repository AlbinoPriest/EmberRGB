$ErrorActionPreference = 'Stop'
$revision = '34fd8ad27a0b3f971ff2b3321788999ab90edfec'
$source = Join-Path $PSScriptRoot 'bin\ambientlite-source'
if (!(Test-Path -LiteralPath $source)) {
 & git clone https://github.com/AlbinoPriest/ambientlite.git $source
 if ($LASTEXITCODE -ne 0) { throw 'Could not fetch AmbientLite source.' }
}
if (@(& git -C $source status --porcelain).Count -ne 0) { throw 'The companion source contains local changes. Preserve them before rebuilding.' }
& git -C $source fetch origin $revision
if ($LASTEXITCODE -ne 0) { throw 'Could not fetch the pinned AmbientLite revision.' }
& git -C $source checkout --detach $revision
if ($LASTEXITCODE -ne 0) { throw 'Could not select the pinned AmbientLite revision.' }
$target = Join-Path $PSScriptRoot 'bin\ambientlite-calibration'
$archive = Join-Path $PSScriptRoot 'bin\ambientlite-source.tar'
New-Item -ItemType Directory -Force $target | Out-Null
& git -C $source archive --format=tar ('--output='+$archive) $revision
if ($LASTEXITCODE -ne 0) { throw 'Could not stage the pinned AmbientLite source.' }
& tar -xf $archive -C $target
if ($LASTEXITCODE -ne 0) { throw 'Could not extract the AmbientLite source.' }
$patch = Join-Path $PSScriptRoot 'helpers\AmbientLite-CaptureCalibration.patch'
$addition = Join-Path $target 'CaptureCalibration.cs'
if (Test-Path -LiteralPath $addition) { Remove-Item -LiteralPath $addition }
& git -C $PSScriptRoot apply --directory=bin/ambientlite-calibration --whitespace=nowarn $patch
if ($LASTEXITCODE -ne 0) { throw 'Could not apply the capture calibration patch.' }
& (Join-Path $target 'build.ps1')
if ($LASTEXITCODE -ne 0) { throw 'AmbientLite build failed.' }
& (Join-Path $target 'tests\ControlTests.exe')
if ($LASTEXITCODE -ne 0) { throw 'AmbientLite local control checks failed.' }
Write-Output $target
