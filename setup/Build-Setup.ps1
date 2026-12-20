[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Package,
    [Parameter(Mandatory)][ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$PackageSha256,
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][string]$Icon,
    [Parameter(Mandatory)][string]$WebViewBootstrapper,
    [ValidatePattern('^$|^[a-fA-F0-9]{64}$')][string]$FeedCertificateSha256='',
    [ValidatePattern('^$|^[a-fA-F0-9]{40}$')][string]$PublisherThumbprint='',
    [string]$SignTool,
    [uri]$TimestampUrl,
    [ValidatePattern('^$|^[0-9a-f]{12}$')][string]$TestRegistration='',
    # A silent hotfix of the package's launcher version: Setup becomes build <version>.<Hotfix> (0.2.41.1). Players keep
    # seeing <version>; installed agents from 0.2.41 install it without a notice. 0 = a normal (visible) release.
    [switch]$PublicBeta,
    [ValidateRange(0,65535)][int]$Hotfix=0
)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$packagePath = (Resolve-Path -LiteralPath $Package).Path
if ((Get-FileHash -LiteralPath $packagePath).Hash -ne $PackageSha256) {throw 'Launcher archive does not match approved build input'}
if ((Get-FileHash -LiteralPath $WebViewBootstrapper).Hash -ne 'AA0D34BC63AE42C4F6164C2EE6ECFDF573004A2D073234EF23394A8D8ADA2577') {throw 'Unreviewed WebView2 bootstrapper. Review and update its release pin first.'}
$webview = Get-AuthenticodeSignature -LiteralPath $WebViewBootstrapper
if ($webview.Status -ne 'Valid' -or $webview.SignerCertificate.Subject -notmatch '(?:^|, )O=Microsoft Corporation(?:,|$)') {throw 'Expected verified Microsoft WebView2 bootstrapper'}
$stage=Join-Path ([IO.Path]::GetTempPath()) ('SixMSetupBuild-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($stage)
function Sign([string]$File) {
    if (!$PublisherThumbprint) {return}
    if (!$SignTool -or !$TimestampUrl -or $TimestampUrl.Scheme -ne 'https' -or !$FeedCertificateSha256) {throw 'Signed release requires SignTool, HTTPS timestamping and an update certificate pin'}
    & $SignTool sign /sha1 $PublisherThumbprint /fd SHA256 /tr $TimestampUrl.AbsoluteUri /td SHA256 $File
    if ($LASTEXITCODE -ne 0 -or (Get-AuthenticodeSignature $File).Status -ne 'Valid') {throw "Could not verify publisher signature on $File"}
}
try {
    $zip=[IO.Compression.ZipFile]::OpenRead($packagePath)
    try {
        $reader=[IO.StreamReader]::new($zip.GetEntry('freeroam-version.json').Open())
        try {$release=$reader.ReadToEnd() | ConvertFrom-Json} finally {$reader.Dispose()}
        $version=$release.launcherVersion
        if ($version -notmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$') {throw 'Invalid launcher version'}
        $build=if ($Hotfix) {"$version.$Hotfix"} else {$version}
        if ($PublisherThumbprint) {
            $launcher=Join-Path $stage 'checked-launcher.exe'
            [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('sixm_launcher.exe'),$launcher)
            $s=Get-AuthenticodeSignature $launcher
            if ($s.Status -ne 'Valid' -or $s.SignerCertificate.Thumbprint -ne $PublisherThumbprint) {throw 'Sign the launcher and rebuild its inventory before generating a public installer'}
        }
    } finally {$zip.Dispose()}
    $product='SixM Launcher'
    if ($TestRegistration) {$product+=" Test $TestRegistration"}
    # The authenticated archive describes its tested delivery path. Signing a
    # private QA package must not make it eligible for the public update feed.
    if ($PublicBeta -and ($TestRegistration -or $Hotfix -or $PublisherThumbprint -or !$FeedCertificateSha256 -or $release.launcherAccountChannel -cne 'production')) {
        throw 'Public beta requires a production package, a pinned feed and a visible release.'
    }
    $audience='Private candidate'
    if (!$TestRegistration -and $PublisherThumbprint -and $FeedCertificateSha256 -and
        $release.channel -ceq 'public-alpha' -and $release.launcherAccountChannel -ceq 'production' -and
        $release.nativeMenu -ceq 'clean-profile-verified') {
        $audience='Public alpha with verified clean Online profile'
    } elseif (!$TestRegistration -and !$PublisherThumbprint -and $FeedCertificateSha256) {
        # Updates enabled without a paid Authenticode identity: the feed signature (pinned above) is what the
        # updater trusts. Whether this build goes on the feed is the owner's call after testing it (New-UpdateFeed -OwnerTested).
        $audience=if ($PublicBeta) {'Public beta, incomplete in-game testing'} else {'Public alpha, owner tested'}
    }
    $config='internal static class Build { internal const string Product = "'+$product+'"; internal static readonly string FeedPin = "'+$FeedCertificateSha256+'"; }'
    [IO.File]::WriteAllText("$stage/Build.cs",$config)
    Copy-Item -LiteralPath $Icon -Destination "$stage/sixm.ico"
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $source=@('Build.cs','InstallStore.cs','SixM.cs') | ForEach-Object {
        $base=if ($_ -eq 'Build.cs') {$stage} else {$PSScriptRoot}
        [IO.Path]::Combine($base,$_)
    }
    & $compiler /nologo /warn:0 /optimize+ /target:winexe /platform:x64 "/win32icon:$stage\sixm.ico" "/out:$stage\SixM.exe" /r:System.Windows.Forms.dll /r:System.Security.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll @source
    if ($LASTEXITCODE -ne 0) {throw 'Installation manager compilation failed'}
    Sign "$stage/SixM.exe"
    $scheme=if($TestRegistration) {"sixm-test-$TestRegistration"} else {'sixm'}
    $defines=@(
        "!define SCHEME ""$scheme"""
        "!define PRODUCT ""$product"""
        "!define KEY ""Software\Microsoft\Windows\CurrentVersion\Uninstall\$product"""
        "!define VERSION ""$version"""
        "!define BUILD_VERSION ""$build"""
        "!define VI_VERSION ""$version.$Hotfix"""
        "!define RELEASE_AUDIENCE ""$audience"""
        "!define PAYLOAD_HASH ""$PackageSha256"""
    )
    [IO.File]::WriteAllLines("$stage/build.nsh",$defines)
    Copy-Item -LiteralPath "$PSScriptRoot/SixM.nsi" -Destination $stage
    Copy-Item -LiteralPath $packagePath -Destination "$stage/package.zip"
    Copy-Item -LiteralPath $WebViewBootstrapper -Destination "$stage/MicrosoftEdgeWebview2Setup.exe"
    $nsis=Get-Command makensis.exe -ErrorAction SilentlyContinue
    if ($nsis) {& $nsis.Source /V2 "$stage/SixM.nsi"}
    else {
        $posix=(& wsl -d Ubuntu-24.04 -- wslpath -a ($stage.Replace('\','/'))).Trim()
        & wsl -d Ubuntu-24.04 -- makensis -V2 "$posix/SixM.nsi"
    }
    if ($LASTEXITCODE -ne 0 -or !(Test-Path "$stage/SixM Setup.exe")) {throw 'NSIS compilation failed'}
    Sign "$stage/SixM Setup.exe"
    [void][IO.Directory]::CreateDirectory($Destination)
    $out=Join-Path $Destination 'SixM Setup.exe'
    [IO.File]::Copy("$stage/SixM Setup.exe",$out,$false)
    $hash=(Get-FileHash -LiteralPath $out).Hash
    [IO.File]::WriteAllText("$out.sha256","$hash  SixM Setup.exe"+[Environment]::NewLine)
    Write-Output "$build $hash $out"
} finally {
    $resolved=[IO.Path]::GetFullPath($stage)
    if ([IO.Path]::GetDirectoryName($resolved) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and
        [IO.Path]::GetFileName($resolved) -match '^SixMSetupBuild-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
