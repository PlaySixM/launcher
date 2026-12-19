# SixM Setup for Windows x64

Build from a verified internal release ZIP. The script checks its supplied SHA-256, reads the release version, verifies the official Microsoft WebView2 bootstrapper against the recorded digest and its Windows signature, and compiles the bundled installer and installation manager. Dependencies are the .NET Framework 4.8 compiler and NSIS 3 on Windows or Ubuntu 24.04 under WSL. The build copies the existing SixM launcher icon. The NSIS user-level wizard uses Windows' normal installation directory selection and finish page.

```powershell
$common = @{
    Icon = '.\approved\sixm.ico'
    WebViewBootstrapper = '.\approved\MicrosoftEdgeWebview2Setup.exe'
}
.\Build-Setup.ps1 @common -Package $archive -PackageSha256 $approvedArchiveHash -Destination $output
```

The build creates `SixM Setup.exe` and a SHA-256 sidecar. The current Microsoft bootstrapper is available from the [official Evergreen link](https://go.microsoft.com/fwlink/p/?LinkId=2124703). A changed bootstrapper requires a new provenance and hash review.

## Signed releases and updates

Setup records its release audience in its Authenticode-covered version information. A public feed requires a signed public-alpha archive configured for production accounts and a native Online menu qualified on a clean profile. After actual gameplay acceptance, the release packager can declare `channel=public-alpha` and `nativeMenu=clean-profile-verified`. Private candidates, installers carrying a test registration and earlier installers without an audience are ineligible. These labels record the release team's decision and require supporting gameplay evidence.

Use a publicly trusted organisational Authenticode code-signing identity, or its managed signing-service equivalent. Protect the private key in the provider or signing hardware. Sign `sixm_launcher.exe` **before** the archive and its inventory are created. Provide `-PublisherThumbprint`, `-SignTool`, an HTTPS `-TimestampUrl` for the chosen certificate provider and `-FeedCertificateSha256` when building a public installer. The feed pin is the SHA-256 of the DER-encoded release signing certificate. It can be a different identity from the Authenticode publisher. Both pinned signing identities have to be provisioned by the release owner. An unsigned private build with an empty feed pin ignores internet update manifests. Windows security and signing trust stores require no changes. Publisher verification and SmartScreen reputation are separate. [Microsoft SignTool reference](https://learn.microsoft.com/en-us/windows/win32/seccrypto/signtool)

The release owner signs the feed with [New-UpdateFeed.ps1](New-UpdateFeed.ps1), passing the release certificate from their own certificate store. It writes an attached, SHA-256 CMS signature over the schema, version, canonical installer URL, size and digest. The updater accepts only one signer matching its embedded pin, refuses redirects, stale versions, altered or incomplete downloads, and verifies the downloaded file again under a read lock before starting it. The active launcher continues to work while the update downloads. Installation switches generations only after extraction and package verification succeed. A manual rollback suppresses the reverted build for three days. A newer build can still be offered during that window. Rotate a feed signer by shipping an installer containing the new pin via the old signed channel before changing the feed. Secure release process and current backups are required to recover from signing-key loss.

For approved publication upload the installer bytes first, the feed second and the website release metadata last. The canonical large-file path is `https://downloads.sixm.win/releases/<version>/SixM%20Setup.exe`. The feed lives at `https://downloads.sixm.win/releases/windows-x64/latest.p7m` (see `SixM.cs`). Publishing a website build and upgrading the live dedicated server remain separate actions. This repository never contains signing keys.

`New-UpdateFeed.ps1` accepts only an installer built with a feed pin and marked as owner-tested, or a publisher-signed installer that passes the release qualification step kept in the private release tree. Publication runs from the release owner's private pipeline. It signs the feed, uploads the installer, checks that the published installer downloads over HTTPS with the expected digest, and only then publishes the feed and the website release values. Existing versioned installers are never overwritten.

On 2026-12-13 the MSix owner authorized public-alpha distribution of the included compiled MSix launcher and runtime. That authorization covers MSix binaries. Continue checking the distribution terms for each third-party dependency independently. The Windows publisher identity and clean native Online acceptance are tracked separately.

## Hotfix builds

For example, passing `-Hotfix 4` with a 0.2.43 package produces build 0.2.43.4. Windows Installed Apps keeps the three-part display version. The signed `latest-build.p7m` feed advertises hotfixes. The separate `latest.p7m` feed remains available for older launchers that only understand three-part versions. Setup compares all four parts when checking for a downgrade.

## Verification

Run `Test-Setup.ps1` with the two reviewed release ZIPs (and their sidecars), launcher icon and bootstrapper. It runs both real installers with a unique Installed Apps registration, captures both real launcher first-run frames without driving the game, and tests the production verification and installation functions using a temporary test signing key and a file-backed transport. It exercises malicious or truncated feeds, corruption repair, rollback, uninstall and settings retention. Repeat on an independent clean Windows account or VM with no existing WebView2 installation for the missing-runtime path. The validation script prints the location of the retained evidence. Installation errors are logged to `%TEMP%\SixM-setup.log`.
