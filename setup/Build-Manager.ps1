[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Tag
)
$ErrorActionPreference = 'Stop'
if ($Tag -cnotmatch '\Av0\.2\.47(?:-rc[1-9][0-9]{0,5}(?:-build\.[1-9][0-9]{0,5})?)?\z') {
    throw 'Expected v0.2.47 or a pinned candidate such as v0.2.47-rc2.'
}
$root = Split-Path $PSScriptRoot -Parent
$commit = git -C $root rev-parse HEAD
if ($LASTEXITCODE -or $commit -cnotmatch '^[a-f0-9]{40}$') { throw 'Cannot resolve build commit.' }
if ($env:GITHUB_ACTIONS -eq 'true' -and $commit -ne $env:GITHUB_SHA) { throw 'Checkout does not match the dispatch commit.' }
$out = Join-Path $root "dist\$Tag"
$null = New-Item -ItemType Directory -Path $out -Force
$name = "ControlledChaos-Manager-$Tag-win-x64.exe"
$exe = Join-Path $out $name
if ((Test-Path $exe) -or (Test-Path "$exe.sha256")) { throw "Refusing to overwrite $Tag." }
$config = @"
using System.Reflection;
[assembly: AssemblyTitle("Controlled Chaos Manager")]
[assembly: AssemblyProduct("Controlled Chaos Manager")]
[assembly: AssemblyDescription("Unofficial Windows x64 installation manager for SixM, not the desktop client")]
[assembly: AssemblyCopyright("Copyright 2026 the SixM project (PlaySixM). Modified by Controlled Chaos.")]
[assembly: AssemblyVersion("0.2.47.0")]
[assembly: AssemblyFileVersion("0.2.47.0")]
[assembly: AssemblyInformationalVersion("$($Tag.Substring(1))+$commit")]
internal static class Build {
    internal const string Product = "Controlled Chaos Manager";
    internal static readonly string FeedPin = "";
}
"@
[IO.File]::WriteAllText("$out\Build.cs", $config)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$refs = @('/r:System.Windows.Forms.dll','/r:System.Security.dll','/r:System.Web.Extensions.dll','/r:System.IO.Compression.dll')
$notices = 'LICENSE','THIRD_PARTY_NOTICES.md','TRADEMARK.md'
$resources = $notices | ForEach-Object { "/resource:$root\$_,$_" }
& $compiler /nologo /optimize+ /target:winexe /platform:x64 "/out:$exe" @refs @resources `
    "$out\Build.cs" "$PSScriptRoot\InstallStore.cs" "$PSScriptRoot\SixM.cs"
if ($LASTEXITCODE) { throw 'Manager compilation failed.' }
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe))
$methods = $assembly.GetType('SixM',$true).GetMethods([Reflection.BindingFlags]'Static,Public,NonPublic').Name
if ('RunManual' -notin $methods -or ($methods -match '^(Fetch|DownloadVerified|InstallKept|ApplyUpdate|Repair)$')) {
    throw 'Release binary failed the manual-update policy check.'
}
if (Compare-Object $notices $assembly.GetManifestResourceNames()) { throw 'Incorrect embedded notices.' }
if ((Get-Item $exe).VersionInfo.ProductVersion -ne "$($Tag.Substring(1))+$commit") { throw 'Incorrect version metadata.' }
$hash = (Get-FileHash $exe -Algorithm SHA256).Hash
[IO.File]::WriteAllText("$exe.sha256", "$hash  $name`n", [Text.Encoding]::ASCII)
Write-Host "$hash  $name"
