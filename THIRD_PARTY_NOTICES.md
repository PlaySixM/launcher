# Dependency and rights review

| Component | Use in this source candidate | Distribution |
| --- | --- | --- |
| SixM Setup source | Windows installer, manager and release checks | SixM's original installer and updater source is available under the SixM Community License; versions published before the change remain under the Mozilla Public License 2.0. |
| MSix desktop launcher and UI host | Separately supplied executable and runtime interface | Their source, production artwork and credentials are excluded from this tree. The project owner authorised public-alpha distribution of the compiled MSix launcher and runtime on 2026-12-13; they ship only inside the release installers. |
| Microsoft .NET Framework, Windows APIs and SignTool | Build and platform dependencies | Supplied by Windows or the developer's Windows SDK installation. No Microsoft tool binaries are included. |
| Microsoft Edge WebView2 | Required desktop rendering runtime | Obtain the approved signed Evergreen bootstrapper through the official Microsoft distribution route and review its redistribution terms before publication. No bootstrapper is in this source tree. |
| NSIS 3 | Compiles the installer wizard and uninstaller | Install separately. NSIS and its plugins retain their own distribution terms. No tool or plugin binaries are vendored. |
| SixM brand icon | External input for a branded release | Supply an approved original asset with separately documented rights. No development screenshot or unreviewed artwork is included. |

This tree does not include game files, Larp, ViceHook, OpenRAGE or Kerosene source or binaries. Building an installer that bundles dependencies requires reviewing the actual contents of that installer independently of this source tree.

## Release installers

The `SixM Setup.exe` files attached to this repository's [Releases](https://github.com/PlaySixM/launcher/releases) are built from this installer source plus a reviewed launcher package. They contain third-party components under their own terms. Each component's licence text is installed in the launcher's `notices` folder (and `ui_host/CEF-LICENSE.txt`, `ui_host/CEF-CREDITS.html`).

| Component | Licence |
| --- | --- |
| MSix launcher and runtime (`sixm_launcher.exe`, `sixm-client.exe`, `msix_*.dll`) | Proprietary; binary distribution for the public alpha authorised by the owner |
| Kerosene (reviewed heat-clearing code, `notices/Kerosene-MIT.txt`) | MIT |
| OpenRAGE `or-loader` and its crates (`notices/OpenRAGE-MIT.txt`, `notices/or-loader-crates.md`) | MIT, with crate licences listed |
| Opus (`notices/Opus-BSD.txt`) | BSD 3-Clause |
| ViceHook (`notices/ViceHook-MIT.txt`), MinHook (`notices/MinHook.txt`) | MIT, BSD 2-Clause |
| GTA VI NativeDB data (`notices/LICENSE-nativedb`) | CC BY 4.0 |
| Chromium Embedded Framework (`ui_host/CEF-LICENSE.txt`, `ui_host/CEF-CREDITS.html`) | BSD 3-Clause, with Chromium's credits |
| MsQuic, GameNetworkingSockets, Protocol Buffers, Abseil, OpenSSL, utf8-range, ENet (`notices/transport/`) | MIT, BSD 3-Clause, Apache-2.0, as listed |
| Lua, SQLite, toml++ (`notices/gameplay/`) | MIT, public domain, MIT |
| Microsoft Edge WebView2 loader and Evergreen bootstrapper (`notices/WebView2/`) | Microsoft WebView2 SDK licence; the unmodified, Microsoft-signed bootstrapper is redistributed under Microsoft's WebView2 distribution terms |
| Microsoft Visual C++ runtime (`vcruntime140*.dll`, `msvcp140*.dll`) | Microsoft Visual C++ Redistributable terms |

The installers contain no game files, Larp files or Kerosene binaries. Kerosene is optional and comes from the player's own installation.

