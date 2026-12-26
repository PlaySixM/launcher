# Controlled Chaos - unofficial installation manager for SixM

**Modified by Controlled Chaos from v0.2.47.** The production manager does not poll
update feeds, download packages, apply cached hotfixes, or install on exit. Tray,
restart-to-update and online repair requests cannot replace packages. Setup stops
if WebView2 is missing. The upstream signed-feed harness is test-only.

For a change or repair, close the launcher and game, obtain approval for the exact
package and hashes, then use a separately verified installer built from this fork.
The upstream installer restores automatic updates. If a newer client is mandatory,
stop rather than bypass the requirement. Manual rollback still verifies the previous
generation.

The standalone manager is not an installer. It does not change existing installations, the binary-only
desktop application, runtime, or third-party updaters. Their behavior is not covered
by this policy. No manual-only desktop release has been certified.

### Building or publishing the manager

In **Actions → Release Controlled Chaos Manager → Run workflow**, select `main`
and choose **Build only** (default) for a downloadable EXE and checksum without
a tag, **Prerelease** for the next numbered candidate starting at `v0.2.47-rc2`,
or **Stable release** to publish `v0.2.47` as Latest once. Both publication modes
stage and verify the files before tagging the build commit. No installer or
proprietary binaries are bundled.

## Upstream documentation (stock launcher, not this fork)

SixM is a multiplayer platform for shared freeroam in a supported game installation. **SixM Online** is its official world. Players can meet at the marina, see one another on the map and request shared vehicles through the in-game menu. Each player runs the game on their own PC. A separate dedicated server manages the session and distributes player and vehicle updates.

> **Public beta · Windows x64** — [Download 0.2.47 and its SHA-256 checksum](https://github.com/PlaySixM/launcher/releases/tag/v0.2.47).

**The launcher** signs you in, prepares an isolated multiplayer profile and connects you to a compatible server. **This repository** holds the source of the Windows installer, the updater and rollback under the [SixM Community License](LICENSE) (versions published before the change stay under MPL-2.0), and hosts the installer on its [Releases](https://github.com/PlaySixM/launcher/releases) page. The desktop application and multiplayer runtime inside Setup are distributed as binaries only.

## Playing the beta

Exit SixM from the system tray and reopen it to update. To join, select SixM Online and load your game. After loading, allow about 20–30 seconds to reach the marina, the shared starting area. Your home settings can change where you start. Press **F8** to open the SixM menu.

Some features still need in-game testing. See the [0.2.47 release](https://github.com/PlaySixM/launcher/releases/tag/v0.2.47) before updating.

## Download

- **Official download page:** [sixm.win/download](https://sixm.win/download/) lists the current public version and its SHA-256 checksum. The installer itself is served from `downloads.sixm.win`.
- **GitHub Releases:** each [release](https://github.com/PlaySixM/launcher/releases) attaches the same installer, named `SixM-Setup-v<version>.exe` on GitHub, with a `.sha256` file and release notes.
- **Updates:** exit SixM from the system tray and reopen it to check the signed update feed. If an older launcher gets stuck on **Update required**, close it and run the latest installer from GitHub Releases.

Setup is not yet Authenticode-signed, so Windows may show an unknown publisher warning. Check the SHA-256 before you run it (step 1 below).

## What you need

- A Windows 10 or Windows 11 x64 PC and an internet connection. Setup installs Microsoft Edge WebView2 if needed.
- A compatible local copy of the game. SixM reads the installed game and its build metadata. You supply the game files yourself.
- A working compatibility host with a free-roam save: **LarpCity 1.3.0** (also 1.3.1 and 1.4-rc.1), **VODKA 0.7.0 to 0.8.1** or **VODKA RDNA 1.4.0**. From v0.2.41 the launcher prepares the host from its installed folder, so the original release ZIP is no longer needed. A host build SixM has not reviewed yet still starts, with a warning. VODKA also needs its Direct3D 12 runtime, installed from VODKA's own launcher (Runtimes).
- A SixM account. You can create one during sign-in. Kerosene is optional.

## Install and sign in

1. Download **SixM Setup.exe** from one of the sources above. The download page and the `.sha256` file on each GitHub release list its SHA-256 checksum. Open PowerShell in your download folder and run the command below. Compare the full hash with the published checksum before running Setup.

   ~~~powershell
   Get-FileHash ".\SixM-Setup-v0.2.47.exe" -Algorithm SHA256
   ~~~

2. Run **SixM Setup.exe**, choose where to install the **launcher**, then launch SixM. This directory holds the launcher application. You select your existing game and host in the next steps.
3. Select **Sign in with your browser**. Sign in on the SixM website or create an account and verify your email. Complete the browser prompt to return to the launcher.

## Select your game files and prepare for multiplayer

Open **Settings → Game installation**. Choose the installation profile you want to use and select **Larp** as its compatibility host. Try **Detect installation** first, then check the paths. If you have multiple Larp installations, choose the one you actually use for offline free roam.

| Launcher field | What to select in Browse | How to recognise it |
| --- | --- | --- |
| **Host folder** | The extracted Larp installation that owns your free-roam save | Open the folder in Explorer. It should contain a `bin` folder with `larp.exe` inside. In the launcher select the parent of `bin`. |
| **Game folder** | The directory containing the installed game executable and its package metadata | In the supported layout you’ll see `game_scarlett_master.exe` beside `MicrosoftGame.config` or `appxmanifest.xml`. Select that directory itself. |
| **Prepare for multiplayer → Browse** | Optional from v0.2.41: the original release **ZIP file** | Not needed: SixM prepares your profile from the installed host folder. Launchers before v0.2.41 ask for the original archive and check its hash; a ZIP you made from your extracted folder has a different hash. |

Select **Prepare**. SixM verifies the host and game, copies save data into an isolated launcher-managed profile and stages its multiplayer runtime there. Your original installation and saves stay in place. When preparation finishes, the host field can show **Prepared host**, pointing to SixM’s private copy.

If detection finds nothing, use **Browse** for both directories. If **Game directory** fails, check that the executable and metadata are together in the selected folder. If **Original release** fails, reselect the full archive for the supported host version. If the launcher reports an incompatible build, choosing a different parent folder will not change that build.

## Join and play

1. In the launcher, open **Servers → SixM Online → Join server**. SixM checks your multiplayer profile, starts the game and connects you to the server.
2. **Let free roam finish loading.** You may appear at the location from your offline save. Once you can control your character, stay in game and allow about **20–30 seconds** for SixM to move you automatically. Loading times vary.
3. **Look for your online spawn.** If **Start at Home** is enabled and your apartment entrance is clear, you’ll arrive there. Otherwise, SixM teleports you to the **marina**, the shared spawn and meeting point for SixM Online. To start at the marina next time, turn off **F8 → Online → Apartments → Start at Home**.
4. To meet a friend who spawned elsewhere, open **F8 → Online → Players** and set a waypoint to them. Press **Y** for text chat or hold **N** to talk to nearby players.

### In-game menus

- To change your look with a live preview, press **F8 → Online → Character → Edit Appearance**.
- Press **F8** to open the native SixM menu. Use **Online → Controls** to check your key bindings. Choose **Spawn vehicle** when you want other players to see and ride in your vehicle.
- **Kerosene 0.11.0-alpha** is optional on SixM Online. If installed, open its menu for additional player and vehicle settings. Some changes only affect your game, including vehicles spawned through Kerosene.

See the [player guide](https://sixm.win/docs/player-alpha/) for setup and controls.

- **Known issues** for each version are in its [release notes](https://github.com/PlaySixM/launcher/releases). If you disconnect, return to the launcher and rejoin **SixM Online**.

## Where the project is headed

| Area | Development goal |
| --- | --- |
| Freeroam stability | Make first joins, marina spawning and reconnects reliable, including when players open native menus. Reduce visible delays when another player moves or stops. |
| Shared vehicles | Improve agreement between clients about who owns a vehicle, who is driving, which seats passengers occupy and when a disconnected player’s vehicle is removed. |
| Native Online experience | Build out session navigation, character creation and wardrobe previews using in-game controls. Carry the selected appearance across clients and reconnects. |
| Persistent world | Connect personal vehicles, properties and garages to persistent player state, then expand shared activities and races. |
| Community servers | Simplify hosting and managing a world, and expand support for permissioned resources and approved shared assets. Community operators can find dedicated-server packages on the [hosting downloads page](https://sixm.win/developers/downloads/). |

These are development priorities. The installation and gameplay instructions above describe the current beta.

## Host a server

**SixM Online** is the official server and appears in the launcher's **Servers** list. To run your own world, use the dedicated server packages and guides on sixm.win:

- **Pterodactyl:** download the [SixM egg](https://downloads.sixm.win/server/egg-sixm.json), import it (Admin > Nests > Import Egg), create a server from it and start it. It always installs the latest SixM server and prints the TLS pin players need to join.
- **Linux or Windows:** the server artifacts are `https://downloads.sixm.win/server/<version>/sixm-server-<version>-linux-x64.tar.gz` or `-windows-x64.zip` (latest version: [latest.txt](https://downloads.sixm.win/server/latest.txt)), each with a `.sha256`. Unpack and run the start script.
- **Your own PC:** **Host a Server** in the launcher.
- [Community hosting guide](https://sixm.win/docs/community-hosting/) and [dedicated server reference](https://sixm.win/docs/dedicated-server/)
- [Server directory](https://sixm.win/docs/server-directory/) and [server management](https://sixm.win/docs/server-management/)

## Build and test from source

On an x64 Windows machine with the .NET Framework 4.8 compiler, run from this repository:

```powershell
.\tests\Test-Source.ps1
```

This compiles the real installation manager into a temporary directory. It checks that a damaged upgrade leaves the current release active, restores corrupted files, rolls back to the original release, and removes only installer-owned files. Tests need no account, game, signing key or internet connection.

Building the distributable **SixM Setup.exe** additionally requires NSIS 3, an approved launcher payload with its verified SHA-256, authorised branding and Microsoft's signed WebView2 bootstrapper. The desktop UI and native account client are separately licensed dependencies; they have not been cleared for distribution with this tree. The wizard installs the supplied release without elevating or extracting user saves. See [build and signing instructions](setup/README.md) and the [desktop client interface](docs/client-interface.md).

### Release and repair

Each installer identifies an immutable launcher version. Full package verification occurs before the active release changes. Rerunning Setup repairs installed content. The Start Menu rollback command restores the preceding verified version. Windows Installed Apps removes the launcher and leaves user settings in their profile. Update feeds are signed by the release owner with a key that never leaves their machine and is never stored in this repository. Windows publisher (Authenticode) signing is not in place yet.

### Source status

The installer has been exercised with signed test manifests and the privately reviewed launcher packages. These tests do not certify a clean native Online session. The `SixM Setup.exe` files on the Releases page bundle the compiled SixM launcher and runtime, which the project owner distributes for the public beta as binaries only, together with third-party components under their own licences. Their notices are installed in the `notices` folder next to the launcher. See [licensing status](LICENSE) and [dependency notices](THIRD_PARTY_NOTICES.md).

## Security

Report vulnerabilities privately through [GitHub's private vulnerability reporting](https://github.com/PlaySixM/launcher/security/advisories/new), not in a public issue. See [SECURITY.md](SECURITY.md).

## Licence

The installer and updater source is published under the [SixM Community License](LICENSE): free to use, change and share for SixM, not for other platforms. Earlier versions stay under [MPL-2.0](LICENSE-MPL-2.0.txt). The SixM name and logo are for the official project ([TRADEMARK.md](TRADEMARK.md)); contributions follow [CONTRIBUTING.md](CONTRIBUTING.md) and the [CLA](CLA.md).
