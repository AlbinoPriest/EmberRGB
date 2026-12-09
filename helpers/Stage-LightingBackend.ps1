param(
 [Parameter(Mandatory)][string]$OutputDirectory,
 [switch]$IncludeVisualCpp
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$cache = Join-Path $repo 'bin\downloads'
$output = Join-Path $OutputDirectory 'LightingBackend'
New-Item -ItemType Directory -Force $cache, $output | Out-Null

function Stage-VerifiedMedia([string]$Name,[string]$Url,[string]$Hash) {
 $file = Join-Path $cache $Name
 if (!(Test-Path -LiteralPath $file -PathType Leaf)) {
  $temp = Join-Path $cache ([guid]::NewGuid().ToString('N')+'.tmp')
  try {
   $ProgressPreference = 'SilentlyContinue'
   Invoke-WebRequest -UseBasicParsing -Uri $Url -OutFile $temp
   if ((Get-FileHash -LiteralPath $temp).Hash -ne $Hash) { throw "$Name checksum mismatch." }
   try { [IO.File]::Move($temp,$file) }
   catch [IO.IOException] { if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw } }
  } finally {
   if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
  }
 }
 if ((Get-FileHash -LiteralPath $file).Hash -ne $Hash) { throw "Cached $Name checksum mismatch." }
 $target = Join-Path $output $Name
 Copy-Item -LiteralPath $file -Destination $target -Force
 if ((Get-FileHash -LiteralPath $target).Hash -ne $Hash) { throw "Staged $Name checksum mismatch." }
}

Stage-VerifiedMedia 'OpenRGB-portable.zip' 'https://github.com/CalcProgrammer1/OpenRGB/releases/download/release_1.1/OpenRGB_1.1_Windows_64_8e16de2.zip' '63291726C6FC84EB479EF2EE752E97E1187F6CE9C49FD27EEE40DED588A8172A'
if ($IncludeVisualCpp) {
 # Microsoft limits redistribution to users licensed for the redistributable.
 Stage-VerifiedMedia 'VC_redist.x64.exe' 'https://download.visualstudio.microsoft.com/download/pr/78d061c5-9ef3-42ab-98ed-3309d1095dc4/9C02C9ED120F671B900E6B9471D890E3B2414117A7E53F4AE2E855466FA2B7C9/VC_redist.x64.exe' '9C02C9ED120F671B900E6B9471D890E3B2414117A7E53F4AE2E855466FA2B7C9'
}
foreach ($note in 'openrgb-backend-NOTICES.txt','openrgb-GPL-2.0.txt','openrgb-LGPL-2.1.txt','hidapi-BSD.txt','qt-GPL-3.0.txt','qt-LGPL-3.0.txt') {
 Copy-Item -LiteralPath (Join-Path $repo ('licenses\'+$note)) -Destination $output -Force
}
