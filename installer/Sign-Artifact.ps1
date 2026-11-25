param([Parameter(Mandatory=$true)][string]$Path, [string]$Thumbprint)
$ErrorActionPreference = 'Stop'
if (!$Thumbprint) { return }
if ($Thumbprint -notmatch '^[a-fA-F0-9]{40}$') { throw 'Provide the explicitly provisioned code-signing certificate thumbprint.' }
$certificate = Get-Item -LiteralPath ('Cert:\CurrentUser\My\'+$Thumbprint)
$signed = Set-AuthenticodeSignature -FilePath $Path -Certificate $certificate -HashAlgorithm SHA256 -TimestampServer 'http://timestamp.digicert.com'
if ($signed.Status -ne 'Valid') { throw "Authenticode verification failed for $Path" }
