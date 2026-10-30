$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'build.ps1')
foreach ($test in @('SdkTests','ProtocolTests','ViaTests')) {
 & (Join-Path $PSScriptRoot ('bin\'+$test+'.exe'))
 if ($LASTEXITCODE -ne 0) { throw "Validation failed: $test" }
}
$destination = Join-Path $PSScriptRoot 'release\EmberRGB-0.2.0-preview'
New-Item -ItemType Directory -Force $destination | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'bin\EmberRGB.exe') -Destination $destination
foreach ($file in @('README.md','LICENSE','THIRD-PARTY-NOTICES.md','Measure-Resources.ps1')) {
 Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $destination
}
foreach ($folder in @('docs','licenses')) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $folder) -Destination $destination -Recurse -Force }
$archive = Join-Path (Split-Path $PSScriptRoot) 'EmberRGB-0.2.0-preview.zip'
Compress-Archive -LiteralPath $destination -DestinationPath $archive -Force
Get-FileHash -LiteralPath $archive -Algorithm SHA256
