# Modified by Controlled Chaos: compile upstream update logic only for the isolated feed tests.
# Tests the real installers under a unique Installed Apps ID. A fresh launcher/WebView
# profile is used; this script sends no input and never starts the game.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$OldPackage,[Parameter(Mandatory)][string]$NewPackage,
    [Parameter(Mandatory)][string]$Icon,[Parameter(Mandatory)][string]$WebViewBootstrapper,
    [int]$NewHotfix=0)  # build the new installer as a hotfix build (<version>.<NewHotfix>)
$ErrorActionPreference='Stop'
$token=[guid]::NewGuid().ToString('N').Substring(0,12)
$work=Join-Path ([IO.Path]::GetTempPath()) "SixM Setup QA $token"
$install="$work\installed"; $profile="$work\user profile"
$reg="HKCU:/Software/Microsoft/Windows/CurrentVersion/Uninstall/SixM Launcher Test $token"
function Check($ok,[string]$message) {if (!$ok) {throw $message}}
function Exe([string]$file,[string]$line,[int]$expected=0) {
    $proc=Start-Process -FilePath $file -ArgumentList $line -WindowStyle Hidden -PassThru
    if (!$proc.WaitForExit(150000)) {throw "Timed out running $file"}
    Check ($proc.ExitCode -eq $expected) "Expected $expected from $file, got $($proc.ExitCode)"
}
function State {Get-Content "$install/sixm-install.json" -Raw | ConvertFrom-Json}
function Active {[IO.Path]::Combine($install,(State).active)}
$common=@{Icon=$Icon; WebViewBootstrapper=$WebViewBootstrapper; TestRegistration=$token}
foreach ($i in @(@($OldPackage,'old'),@($NewPackage,'new'))) {
    $pkg=$i[0]; $pin=((Get-Content "$pkg.sha256" -Raw).Trim() -split '\s+')[0]
    $hotfix=if ($i[1] -eq 'new') {$NewHotfix} else {0}
    & "$PSScriptRoot/Build-Setup.ps1" @common -Package $pkg -PackageSha256 $pin -Destination "$work/$($i[1])" -Hotfix $hotfix
}
$old="$work\old\SixM Setup.exe"; $new="$work\new\SixM Setup.exe"
Check (!(Test-Path $reg) -and !(Test-Path $profile) -and !(Test-Path $install)) 'QA environment is already in use'
# The QA install's first launch writes the per-user startup entry ("Start with Windows") and its uninstall removes it, so
# keep this PC's own entry and put it back afterwards.
$runKey='HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$runBefore=(Get-ItemProperty $runKey -ErrorAction SilentlyContinue).'SixM Launcher'
try {
    Exe $old "/S /D=$install"
    $oldVersion=(Get-Item $old).VersionInfo.ProductVersion; $newVersion=(Get-Item $new).VersionInfo.ProductVersion
    $visible={param($v) ($v -split '\.')[0..2] -join '.'}  # Installed Apps shows the visible version, not a hotfix build
    Check ((Get-ItemProperty $reg).DisplayVersion -eq (& $visible $oldVersion)) 'Installed Apps missing'
    $desktop=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) "SixM Launcher Test $token.lnk"
    $menu=Join-Path ([Environment]::GetFolderPath('Programs')) "SixM Launcher Test $token/SixM Launcher Test $token.lnk"
    Check ((Test-Path $desktop) -and (Test-Path $menu)) 'Shortcuts missing'
    Exe "$install/SixM.exe" '--verify'
    Exe "$(Active)/sixm_launcher.exe" ('--profile "'+$profile+'" --offscreen --page home --screenshot "'+$work+'\first.bmp"')
    Check ((Get-Item "$work/first.bmp").Length -gt 10000) 'First launch produced no frame'
    [IO.File]::WriteAllText("$profile/preservation.txt",$token)
    $key=[Security.Cryptography.RSA]::Create(2048)
    $req=[Security.Cryptography.X509Certificates.CertificateRequest]::new('CN=SixM disposable update test',$key,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $cert=$req.CreateSelfSigned([DateTimeOffset]::UtcNow.AddHours(-1),[DateTimeOffset]::UtcNow.AddHours(1))
    try {
        Check ((Get-Item $new).VersionInfo.Comments -ceq 'Private candidate') 'Test installer must keep its private audience'
        $refused=$false
        try {
            & "$PSScriptRoot/New-UpdateFeed.ps1" -Installer $new -OutFile "$work/forbidden.p7m" -Certificate $cert -ExpectedFeedPin ('0'*64) -PublisherThumbprint ('0'*40)
        } catch {$refused=$_.Exception.Message.StartsWith('This installer is ineligible for the public feed.')}
        Check ($refused -and !(Test-Path "$work/forbidden.p7m")) 'A private native-content candidate reached public feed signing'
        $password=[guid]::NewGuid().ToString()
        [IO.File]::WriteAllBytes("$work/test.pfx",$cert.Export('Pfx',$password))
        [IO.File]::WriteAllText("$work/Build.cs",'internal static class Build { internal const string Product="SixM Launcher Test"; internal static readonly string FeedPin=""; }')
        $compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
        & $compiler /nologo /warn:0 /optimize+ /define:FEED_TEST /main:FeedTest "/out:$work\test.exe" /r:System.Windows.Forms.dll /r:System.Security.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll "$work\Build.cs" "$PSScriptRoot\SixM.cs" "$PSScriptRoot\InstallStore.cs" "$PSScriptRoot\TestFeed.cs"
        Check ($LASTEXITCODE -eq 0) 'Feed test did not compile'
        & "$work\test.exe" "$work\test.pfx" $password $new $install
        Check ($LASTEXITCODE -eq 0) 'Update verification failed'
    } finally {$key.Dispose(); $cert.Dispose(); if (Test-Path "$work/test.pfx") {Remove-Item -LiteralPath "$work/test.pfx"}}
    Check ((Get-ItemProperty $reg).DisplayVersion -eq (& $visible $newVersion) -and (State).previous -and (State).highest -eq $newVersion) 'Upgrade did not activate and retain previous'
    $victim="$(Active)/launcher_ui/launcher/launcher.css"; [IO.File]::AppendAllText($victim,'tamper')
    Exe "$install/SixM.exe" '--verify' 1
    Exe $new "/S /D=$install"; Exe "$install/SixM.exe" '--verify'
    Exe "$install/SixM.exe" '--rollback'
    $rollbackVersion=(Get-Content "$(Active)/freeroam-version.json" -Raw | ConvertFrom-Json).launcherVersion
    Check ($rollbackVersion -eq (& $visible $oldVersion) -and (Get-ItemProperty $reg).DisplayVersion -eq (& $visible $oldVersion)) 'Rollback failed'
    Exe "$install/SixM.exe" '--rollback'
    Exe "$(Active)/sixm_launcher.exe" ('--profile "'+$profile+'" --offscreen --page home --screenshot "'+$work+'\upgraded.bmp"')
    Check ((Get-Content "$profile/preservation.txt") -eq $token) 'Upgrade lost user data'
    Exe "$install/Uninstall SixM.exe" '/S'
    $deadline=[DateTime]::UtcNow.AddSeconds(45)
    while ((Test-Path $reg) -and [DateTime]::UtcNow -lt $deadline) {Start-Sleep -Milliseconds 200}
    Check (!(Test-Path $reg) -and !(Test-Path $desktop) -and !(Test-Path $menu) -and !(Test-Path "$install/sixm-install.json")) 'Uninstall incomplete'
    Check ((Get-Content "$profile/preservation.txt") -eq $token) 'Uninstall removed profile'
    "PASS clean install, first launch, signed upgrade, repair, rollback, uninstallation and retained settings. Evidence $work"
} finally {
    if ($runBefore) {Set-ItemProperty $runKey 'SixM Launcher' $runBefore}
    else {Remove-ItemProperty $runKey 'SixM Launcher' -ErrorAction SilentlyContinue}
    # Keep first-launch images and logs. If verification failed, leave the isolated install for diagnosis.
    if (!(Test-Path $reg)) {foreach ($f in $old,$new) {Remove-Item -LiteralPath $f -ErrorAction SilentlyContinue}}
}
