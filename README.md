# SixM Launcher

This repository contains the Windows installer, update verification and rollback code used by SixM Launcher **v0.2.31**. SixM licenses its original installer and updater source under [MPL-2.0](LICENSE). The desktop application and multiplayer runtime are distributed separately.

## Install SixM on Windows

Start at the [official SixM website](https://sixm.win/) for player downloads. The public installer for v0.2.31 is pending a packaging fix.

You need Windows 10 or 11 on an x64 PC, an internet connection, a SixM account, a compatible game installation and Larp 1.3.0. Setup installs Microsoft Edge WebView2 if needed.

1. When the installer is available, download **SixM Setup.exe** and its checksum. In PowerShell, open the download folder and run `Get-FileHash ".\SixM Setup.exe" -Algorithm SHA256`. Compare the full hash with the published checksum before running Setup.
2. Run **SixM Setup.exe**, choose the installation folder and launch SixM when Setup finishes. Setup installs for your Windows user.
3. Select **Sign in with your browser**. Create and verify an account if needed, then return to the launcher after signing in.
4. In **Settings**, check the detected game and Larp folders. Use **Browse** to select either folder if detection missed it, then follow the preparation prompts.
5. Select **SixM Online** in the launcher and choose **Join server**.

## In-game controls and compatibility

- Press **F8** during gameplay to open the native SixM mod menu. Choose **Spawn vehicle** there to request a vehicle other players can see.
- **Kerosene 0.11.0-alpha** is optional. SixM supports the reviewed installation in your Larp folder. Vehicles spawned through Kerosene are visible only to you.
- **Known issue:** Opening the pause menu or Settings can pause local gameplay and interrupt the server connection. If disconnected, return to the launcher and rejoin **SixM Online**.

### Build and test from source

On an x64 Windows machine with the .NET Framework 4.8 compiler, run from this repository:

```powershell
.\tests\Test-Source.ps1
```

This compiles the real installation manager into a temporary directory. It checks that a damaged upgrade leaves the current release active, restores corrupted files, rolls back to the original release, and removes only installer-owned files. Tests need no account, game, signing key or internet connection.

Building the distributable **SixM Setup.exe** additionally requires NSIS 3, an approved launcher payload with its verified SHA-256, authorised branding and Microsoft's signed WebView2 bootstrapper. The desktop UI and native account client are separately licensed dependencies; they have not been cleared for distribution with this tree. The wizard installs the supplied release without elevating or extracting user saves. See [build and signing instructions](setup/README.md) and the [desktop client interface](docs/client-interface.md).

### Release and repair

Each installer identifies an immutable launcher version. Full package verification occurs before the active release changes. Rerunning Setup repairs installed content. The Start Menu rollback command restores the preceding verified version. Windows Installed Apps removes the launcher and leaves user settings in their profile. Feed signing and Windows publisher signing are separately provisioned by the release owner. The public distribution configuration should only reference signed, approved releases.

### Source status

The installer has been exercised with signed test manifests and the privately reviewed launcher packages. These tests do not certify a clean native Online session or extend rights to distribute the desktop app, game files, branding or other dependencies. See [licensing status](LICENSE) and [dependency notices](THIRD_PARTY_NOTICES.md).
