param(
    [Parameter(Mandatory)][string]$Assembly,
    [Parameter(Mandatory)][string]$Report
)
$ErrorActionPreference = 'Stop'
$null = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Assembly).Path)
$stage = Join-Path ([IO.Path]::GetTempPath()) ('EmberRGB-verify-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $stage | Out-Null
$results = @()
try {
    foreach ($package in @([EmberRGB.HardwarePackages]::OpenRgb, [EmberRGB.HardwarePackages]::PawnIo, [EmberRGB.HardwarePackages]::VisualCpp)) {
        $manifestUri = 'https://raw.githubusercontent.com/microsoft/winget-pkgs/' + [EmberRGB.HardwarePackages]::ManifestRevision + '/manifests/' + $package.Manifest
        $manifest = (Invoke-WebRequest -UseBasicParsing $manifestUri).Content
        if ($manifest -is [byte[]]) { $manifest = [Text.Encoding]::UTF8.GetString($manifest) }
        if (-not $manifest.Contains('InstallerUrl: ' + $package.Url) -or -not $manifest.Contains('InstallerSha256: ' + $package.Sha256)) {
            throw "$($package.Name) differs from the pinned WinGet manifest."
        }
        $file = Join-Path $stage $package.FileName
        Invoke-WebRequest -UseBasicParsing $package.Url -OutFile $file
        $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
        $signature = Get-AuthenticodeSignature -LiteralPath $file
        $signer = if ($signature.SignerCertificate) { $signature.SignerCertificate.GetNameInfo('SimpleName',$false) }
        $results += [pscustomobject]@{ Name=$package.Name; URL=$package.Url; SHA256=$hash; Signature=[string]$signature.Status; Signer=$signer; Manifest=$manifestUri }
        if ($hash -ne $package.Sha256) { throw "$($package.Name) digest mismatch." }
        if ($package.Publisher -and ($signature.Status -ne 'Valid' -or $signer -ne $package.Publisher)) {
            throw "$($package.Name) publisher verification failed: $($signature.Status) $signer"
        }
        # Exercise the exact application verification routine without launching any installer.
        $verify = [EmberRGB.HardwarePackages].GetMethod('Verify',[Reflection.BindingFlags]'NonPublic, Static')
        $stream = [IO.File]::OpenRead($file)
        try { $arguments = [object[]]::new(3)
            $arguments[0] = $package.PSObject.BaseObject
            $arguments[1] = [string]$file
            $arguments[2] = $stream.PSObject.BaseObject
            $null = $verify.Invoke($null,$arguments) } finally { $stream.Dispose() }
    }
} finally {
    $results | ConvertTo-Json -Depth 3 | Set-Content -Encoding UTF8 -LiteralPath $Report
    Remove-Item -LiteralPath $stage -Recurse -Force
}
