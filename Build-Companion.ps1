$ErrorActionPreference = 'Stop'
$revision = '97f5b0171fe151ddf84839710b059c226bf9b8a4'
$source = Join-Path $PSScriptRoot 'bin\ambientlite-source'
if (!(Test-Path -LiteralPath $source)) {
 & git clone --no-checkout https://github.com/AlbinoPriest/ambientlite.git $source
 if ($LASTEXITCODE -ne 0) { throw 'Could not fetch AmbientLite source.' }
}
if (@(& git -C $source status --porcelain).Count -ne 0) { throw 'The companion source contains local changes. Preserve them before rebuilding.' }
& git -C $source checkout --detach $revision
if ($LASTEXITCODE -ne 0) { throw 'Could not select the pinned AmbientLite revision.' }
& (Join-Path $source 'build.ps1')
if ($LASTEXITCODE -ne 0) { throw 'AmbientLite build failed.' }
& (Join-Path $source 'tests\ControlTests.exe')
if ($LASTEXITCODE -ne 0) { throw 'AmbientLite local control checks failed.' }
Write-Output $source
