# SixM Launcher

SixM is a multiplayer platform for shared freeroam in a supported game installation. **SixM Online** is its official world. Players join a common marina area, see other connected players and can request shared vehicles through the in-game menu. Each player runs the game on their own PC. A separate dedicated server manages the session and distributes player and vehicle updates.

**The launcher** signs you in, prepares an isolated multiplayer profile and connects you to a compatible server. **This repository** publishes the Windows installer, update verification and rollback source under [MPL-2.0](LICENSE). The desktop application and multiplayer runtime are distributed separately.

**Player release status:** v0.2.31 is the alpha candidate. Its public Windows installer is pending a packaging fix. When an approved installer is available, use the [official SixM website](https://sixm.win/) for the player download. GitHub’s **Code → Download ZIP** contains source code.

## What you need

- A Windows 10 or Windows 11 x64 PC and an internet connection. Setup installs Microsoft Edge WebView2 if needed.
- A compatible local copy of the game. SixM reads the installed game and its build metadata. You supply the game files yourself.
- A working **Larp 1.3.0** installation with a free-roam save, plus the **original full Larp 1.3.0 release ZIP**. Keep both the extracted installation and the ZIP. The launcher uses them for different steps.
- A SixM account. You can create one during sign-in. Kerosene is optional.

## Install and sign in

1. Once the public download is available, download **SixM Setup.exe** and its SHA-256 checksum. Open PowerShell in your download folder and run the command below. Compare the full hash with the published checksum before running Setup.

   ~~~powershell
   Get-FileHash ".\SixM Setup.exe" -Algorithm SHA256
   ~~~

2. Run **SixM Setup.exe**, choose where to install the **launcher**, then launch SixM. This directory holds the launcher application. You select your existing game and host in the next steps.
3. Select **Sign in with your browser**. Sign in on the SixM website or create an account and verify your email. Complete the browser prompt to return to the launcher.

## Select your game files and prepare for multiplayer

Open **Settings → Game installation**. Choose the installation profile you want to use and select **Larp** as its compatibility host. Try **Detect installation** first, then check the paths. If you have multiple Larp installations, choose the one you actually use for offline free roam.

| Launcher field | What to select in Browse | How to recognise it |
| --- | --- | --- |
| **Host folder** | The extracted Larp installation that owns your free-roam save | Open the folder in Explorer. It should contain a `bin` folder with `larp.exe` inside. In the launcher select the parent of `bin`. |
| **Game folder** | The directory containing the installed game executable and its package metadata | In the supported layout you’ll see `game_scarlett_master.exe` beside `MicrosoftGame.config` or `appxmanifest.xml`. Select that directory itself. |
| **Prepare for multiplayer → Browse** | The original full Larp 1.3.0 release **ZIP file** | This picker expects a file. SixM verifies the archive hash before it prepares your profile. A ZIP you made from your extracted folder has a different hash. |

Select **Prepare**. SixM verifies the host, game and archive, copies save data into an isolated launcher-managed profile and stages its multiplayer runtime there. Your original installation and saves stay in place. When preparation finishes, the host field can show **Prepared host**, pointing to SixM’s private copy.

If detection finds nothing, use **Browse** for both directories. If **Game directory** fails, check that the executable and metadata are together in the selected folder. If **Original release** fails, reselect the full archive for the supported host version. If the launcher reports an incompatible build, choosing a different parent folder will not change that build.

## Join and play

Open **Servers**, select **SixM Online** and choose **Join server**. The launcher checks the prepared profile again, starts the game through Larp and connects the client to the server. Allow free roam to finish loading. You may briefly see your save’s original location before moving to the marina.

- **F8** opens the native SixM mod menu. Use **Spawn vehicle** there to request a vehicle visible to other players.
- **Kerosene 0.11.0-alpha** is an optional mod supported with the reviewed Larp setup. Its vehicle spawns are local to your game. Use SixM’s F8 menu for shared spawns.
- **Known issue in v0.2.31:** Opening the pause menu or Settings can pause local gameplay and interrupt connectivity. If you disconnect, return to the launcher and rejoin **SixM Online**.

## Where the project is headed

| Area | Development goal |
| --- | --- |
| Freeroam stability | Make first joins, marina spawning and reconnects reliable, including when players open native menus. Reduce visible delays when another player moves or stops. |
| Shared vehicles | Improve agreement between clients about who owns a vehicle, who is driving, which seats passengers occupy and when a disconnected player’s vehicle is removed. |
| Native Online experience | Build out session navigation, character creation and wardrobe previews using in-game controls. Carry the selected appearance across clients and reconnects. |
| Persistent world | Connect personal vehicles, properties and garages to persistent player state, then expand shared activities and races. |
| Community servers | Simplify hosting and managing a world, and expand support for permissioned resources and approved shared assets. Community operators can find dedicated-server packages on the [hosting downloads page](https://sixm.win/developers/downloads/). |

These are development priorities. The installation and gameplay instructions above describe the current alpha candidate.

## Build and test from source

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
