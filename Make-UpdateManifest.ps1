param([Parameter(Mandatory=$true)][string]$PackageDirectory,[Parameter(Mandatory=$true)][string]$Archive,[ValidateSet('EmberRGB','AmbientLite')][string]$Product='EmberRGB',[string]$OutputFile)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $PackageDirectory).Path.TrimEnd('\')
$archivePath=(Resolve-Path -LiteralPath $Archive).Path
$executable=Join-Path $root ($Product+'.exe')
$version=[Reflection.AssemblyName]::GetAssemblyName($executable).Version.ToString(3)
$files=[ordered]@{}
Get-ChildItem -LiteralPath $root -Recurse -File | Sort-Object FullName | ForEach-Object {
 if (($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Update packages cannot contain redirected files.' }
 $relative=$_.FullName.Substring($root.Length+1).Replace('\','/')
 $files[$relative]=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
}
$minimumHost = if ($Product -eq 'EmberRGB') { '0.13.0' } else { '0.12.0' }
$manifest=[ordered]@{Schema=1;Product=$Product;Version=$version;MinimumHost=$minimumHost;ControlProtocol=1;Archive=[IO.Path]::GetFileName($archivePath);Sha256=(Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash.ToLowerInvariant();Files=$files}
if ([string]::IsNullOrWhiteSpace($OutputFile)) { $OutputFile=Join-Path (Split-Path $archivePath) ($Product+'-update.json') }
[IO.File]::WriteAllText([IO.Path]::GetFullPath($OutputFile),($manifest|ConvertTo-Json -Depth 5),(New-Object Text.UTF8Encoding($false)))
Get-Item -LiteralPath $OutputFile
