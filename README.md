# SixM Launcher

This source candidate contains the Windows installation manager, versioned package store, update verification, rollback and the branded NSIS wizard definition used by the SixM Launcher. The game, server and desktop multiplayer runtime are separate products. Product downloads are awaiting release approval.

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
