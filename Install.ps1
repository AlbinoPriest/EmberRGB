param([string]$PackageDirectory)
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($PackageDirectory)) {
 $PackageDirectory = if (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'EmberRGB.exe')) { $PSScriptRoot } else { throw 'Run the complete setup EXE, or supply an extracted package with -PackageDirectory.' }
}
if (Test-Path 'HKCU:\Software\EmberRGB\Installer\Files') {
 throw 'This copy is managed by Windows Installer. Run the complete EmberRGB setup EXE to upgrade.'
}
$source = (Resolve-Path -LiteralPath $PackageDirectory).Path
foreach ($file in @('EmberRGB.exe','EmberRGB.Network.exe','EmberRGB.Update.exe','EmberRGB.HomeAssistant.exe','AmbientLite\AmbientLite.exe','LICENSE','THIRD-PARTY-NOTICES.md')) {
 if (!(Test-Path -LiteralPath (Join-Path $source $file))) { throw "The complete EmberRGB package is required: missing $file" }
}
$destination = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'Programs\EmberRGB'))
if (![string]::Equals($source.TrimEnd('\'),$destination.TrimEnd('\'),[StringComparison]::OrdinalIgnoreCase)) {
 $active = Get-Process EmberRGB,AmbientLite -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($destination+'\',[StringComparison]::OrdinalIgnoreCase) }
 if ($active) { throw 'Close the installed EmberRGB and its companion before updating. Running preview copies will not be stopped automatically.' }
 New-Item -ItemType Directory -Force -Path $destination | Out-Null
 Get-ChildItem -LiteralPath $source -Force | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $destination -Recurse -Force }
}
$executable = Join-Path $destination 'EmberRGB.exe'
$programs = [Environment]::GetFolderPath('Programs')
$shortcutPath = Join-Path $programs 'EmberRGB.lnk'
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $executable
$shortcut.WorkingDirectory = $destination
$shortcut.IconLocation = $executable+',0'
$shortcut.Description = 'Monitoring, lighting, displays and connected PC controls'
$shortcut.Save()
$startupUpdated = $false
$registration = [Reflection.Assembly]::LoadFile($executable).GetType('EmberRGB.StartupRegistration')
if ($registration.GetProperty('Enabled').GetValue($null,$null)) {
  $registration::Set($true,[string]$executable)
 $startupUpdated = $true
}
[pscustomobject]@{Executable=$executable;StartMenuShortcut=$shortcutPath;ExistingStartupEntryUpdated=$startupUpdated}
