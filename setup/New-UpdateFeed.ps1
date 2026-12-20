[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Installer,
    [Parameter(Mandatory)][string]$OutFile,
    [ValidatePattern('^$|^[0-9a-fA-F]{40}$')][string]$PublisherThumbprint='',
    [switch]$OwnerApprovedBeta,
    [switch]$OwnerTested,   # no Authenticode identity yet: the owner tested this exact installer in game and approved it
    [Parameter(Mandatory)][System.Security.Cryptography.X509Certificates.X509Certificate2]$Certificate,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ExpectedFeedPin
)
$ErrorActionPreference='Stop'
$item=Get-Item -LiteralPath $Installer
if ($OwnerApprovedBeta) {
    if ($OwnerTested -or $PublisherThumbprint -or $item.VersionInfo.Comments -cne 'Public beta, incomplete in-game testing' -or
        $item.VersionInfo.ProductVersion -cnotmatch '^\d+\.\d+\.\d+$') {
        throw 'Owner approval for incomplete gameplay testing applies only to a visible public beta installer.'
    }
} elseif ($PublisherThumbprint) {
    if ($item.VersionInfo.Comments -cne 'Public alpha with verified clean Online profile') {
        throw 'This installer is ineligible for the public feed. Require a production release qualified on a clean native Online profile.'
    }
    & "$PSScriptRoot/../qualification/Test-GameplayEvidence.ps1" -ForOnlineRelease | Out-Null
} elseif (!$OwnerTested -or $item.VersionInfo.Comments -cne 'Public alpha, owner tested') {
    throw 'Without a publisher signature, only an installer built for updates (Build-Setup -FeedCertificateSha256) and marked -OwnerTested can go on the feed.'
}
Add-Type -AssemblyName System.Security
$sha=[Security.Cryptography.SHA256]::Create()
try {$pin=[BitConverter]::ToString($sha.ComputeHash($Certificate.RawData)).Replace('-','')} finally {$sha.Dispose()}
if ($pin -ne $ExpectedFeedPin -or !$Certificate.HasPrivateKey) {throw 'Wrong update-signing identity'}
$version=$item.VersionInfo.ProductVersion
# A visible release (0.2.41) or a hotfix build (0.2.41.1, never .0). Publish-Installer decides which feed carries it.
if ($item.Name -cne 'SixM Setup.exe' -or $version -cnotmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(\.[1-9][0-9]*)?$') {throw 'Unexpected installer filename or version'}
if ($PublisherThumbprint) {
    $sig=Get-AuthenticodeSignature -LiteralPath $item.FullName
    if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Thumbprint -ne $PublisherThumbprint) {throw 'A public feed can only advertise a trusted Authenticode-signed installer'}
}
$release=[ordered]@{schema=1; version=$version; url="https://downloads.sixm.win/releases/$version/SixM%20Setup.exe"; size=$item.Length; sha256=(Get-FileHash $item.FullName).Hash}
$bytes=[Text.Encoding]::UTF8.GetBytes(($release | ConvertTo-Json -Compress))
$content=[Security.Cryptography.Pkcs.ContentInfo]::new($bytes)
$cms=[Security.Cryptography.Pkcs.SignedCms]::new($content,$false)
$signer=[Security.Cryptography.Pkcs.CmsSigner]::new($Certificate)
$signer.DigestAlgorithm=[Security.Cryptography.Oid]::new('2.16.840.1.101.3.4.2.1')
$cms.ComputeSignature($signer)
$cms.CheckSignature($true)
$f=[IO.File]::Open($OutFile,'CreateNew')
try {$out=$cms.Encode(); $f.Write($out,0,$out.Length)} finally {$f.Dispose()}
