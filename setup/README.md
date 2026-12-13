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

Use a publicly trusted organisational Authenticode code-signing identity, or its managed signing-service equivalent. Protect the private key in the provider or signing hardware. Sign `sixm_launcher.exe` **before** the archive and its inventory are created. Provide `-PublisherThumbprint`, `-SignTool`, an HTTPS `-TimestampUrl` for the chosen certificate provider and `-FeedCertificateSha256` when building a public installer. The feed pin is the SHA-256 of the DER-encoded release signing certificate. It can be a different identity from the Authenticode publisher. Both pinned signing identities have to be provisioned by the release owner. An unsigned private build with an empty feed pin ignores internet update manifests. Windows security and signing trust stores require no changes. Publisher verification and SmartScreen reputation are separate. [Microsoft SignTool reference](https://learn.microsoft.com/en-us/windows/win32/seccrypto/signtool)

The separately controlled release pipeline must verify the gameplay acceptance record, package audience and trusted Windows publisher before signing an update feed. Its manifest is an attached SHA-256 CMS signature over the schema, version, canonical installer URL, size and digest. The updater accepts only one signer matching its embedded pin, refuses redirects, stale versions, altered or incomplete downloads, and verifies the downloaded file again under a read lock before starting it. The active launcher continues to work while the update downloads. Installation switches generations only after extraction and package verification succeed. A manual rollback retains the highest accepted version to prevent unsolicited reinstallation of the reverted release. Rotate a feed signer by shipping an installer containing the new pin via the old signed channel before changing the feed. Secure release process and current backups are required to recover from signing-key loss.

For approved publication upload the installer bytes first, the feed second and the website release metadata last. The canonical large-file path is `https://downloads.sixm.win/releases/<version>/SixM%20Setup.exe`. The feed lives at `https://sixm.win/releases/windows-x64/latest.p7m`. Publishing a website build and upgrading the live dedicated server remain separate actions. This repository never contains signing keys.

## Verification

Run `Test-Setup.ps1` with the two reviewed release ZIPs (and their sidecars), launcher icon and bootstrapper. It runs both real installers with a unique Installed Apps registration, captures both real launcher first-run frames without driving the game, and tests the production verification and installation functions using a temporary test signing key and a file-backed transport. It exercises malicious or truncated feeds, corruption repair, rollback, uninstall and settings retention. Repeat on an independent clean Windows account or VM with no existing WebView2 installation for the missing-runtime path. The validation script prints the location of the retained evidence. Installation errors are logged to `%TEMP%\SixM-setup.log`.
