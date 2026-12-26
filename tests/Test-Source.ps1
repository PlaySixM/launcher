# Modified by Controlled Chaos: check the production manager separately from the feed harness.
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$selector=Join-Path $root 'setup\Get-ManagerTag.ps1'
if ((& $selector -Mode 'Build only' -Tags @()) -ne 'v0.2.47-rc2') { throw 'Reserved RC1 was reused.' }
$tags=@('v0.2.47-rc9','v0.2.47-rc10-build.1','v0.2.48-rc20')
if ((& $selector -Mode Prerelease -Tags $tags) -ne 'v0.2.47-rc11') { throw 'Incorrect candidate sequence.' }
if ((& $selector -Mode 'Stable release' -Tags $tags) -ne 'v0.2.47') { throw 'Incorrect stable version.' }
$rejected=$false
try { & $selector -Mode 'Stable release' -Tags @('v0.2.47') } catch { $rejected=$true }
if (!$rejected) { throw 'Existing stable tag was reused.' }
$scratch=Join-Path ([IO.Path]::GetTempPath()) ('SixM-source-test-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($scratch)
try {
    $config='internal static class Build { internal const string Product="SixM isolated source test"; internal static readonly string FeedPin=""; }'
    [IO.File]::WriteAllText("$scratch\Build.cs",$config)
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $refs=@('/r:System.Windows.Forms.dll','/r:System.Security.dll','/r:System.Web.Extensions.dll','/r:System.IO.Compression.dll')
    $sources=@("$scratch\Build.cs","$root\setup\InstallStore.cs","$root\setup\SixM.cs")
    & $compiler /nologo /warn:0 /target:winexe /platform:x64 "/out:$scratch\SixM.exe" @refs @sources
    if ($LASTEXITCODE) {throw 'Installation manager build failed.'}
    $assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$scratch\SixM.exe"))
    $methods=$assembly.GetType('SixM',$true).GetMethods([Reflection.BindingFlags]'Static,Public,NonPublic')
    foreach ($method in $methods) {
        if ($method.Name -in 'Fetch','DownloadVerified','InstallKept','ApplyUpdate','Repair') {
            throw "Production manager includes an update path: $($method.Name)"
        }
    }
    & $compiler /nologo /warn:0 /define:FEED_TEST /target:exe /platform:x64 /main:FeedTest "/out:$scratch\FeedTest.exe" @refs @sources "$root\setup\TestFeed.cs"
    if ($LASTEXITCODE) {throw 'Isolated signed-feed harness build failed.'}
    & $compiler /nologo /warn:0 /target:exe /platform:x64 /main:StoreTests "/out:$scratch\StoreTests.exe" @refs @sources "$PSScriptRoot\StoreTests.cs"
    if ($LASTEXITCODE) {throw 'Store test build failed.'}
    & "$scratch\StoreTests.exe" $scratch
    if ($LASTEXITCODE) {throw 'Store tests failed.'}
} finally {
    $resolved=[IO.Path]::GetFullPath($scratch)
    if ([IO.Path]::GetDirectoryName($resolved) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and
        [IO.Path]::GetFileName($resolved) -match '^SixM-source-test-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
