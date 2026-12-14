# SixM Launcher

This repository contains the Windows installer, update verification and rollback code used by SixM Launcher **v0.2.31**. SixM licenses its original installer and updater source under [MPL-2.0](LICENSE). The desktop application and multiplayer runtime are distributed separately.

### Installing and playing

Open the **SixM Launcher Installation** distribution and run **SixM Setup.exe**. The v0.2.31 installer has SHA-256 `24B9B92707866119AB63FA96034744BDEC7B0E9D1E153108E41E640B55BFD0EA` and is unsigned.

Press **F8** in game to open SixM's native mod menu. For additional modding tools, v0.2.31 also supports the reviewed Kerosene 0.11.0-alpha installation on SixM Online. Use F8 for vehicle spawns intended to be visible to other players. Kerosene vehicle spawns are local.

**Known issue:** Opening Pause or Settings can pause local gameplay and may interrupt connectivity to the online server.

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
