# Dependency and rights review

| Component | Use in this source candidate | Distribution |
| --- | --- | --- |
| SixM Setup source | Windows installer, manager and release checks | SixM's original installer and updater source is available under the Mozilla Public License 2.0. |
| MSix desktop launcher and UI host | Separately supplied executable and runtime interface | Their source, binaries, production artwork, credentials and runtime payloads are excluded. A separate grant covering the selected sources and contributors is required before publication. |
| Microsoft .NET Framework, Windows APIs and SignTool | Build and platform dependencies | Supplied by Windows or the developer's Windows SDK installation. No Microsoft tool binaries are included. |
| Microsoft Edge WebView2 | Required desktop rendering runtime | Obtain the approved signed Evergreen bootstrapper through the official Microsoft distribution route and review its redistribution terms before publication. No bootstrapper is in this source tree. |
| NSIS 3 | Compiles the installer wizard and uninstaller | Install separately. NSIS and its plugins retain their own distribution terms. No tool or plugin binaries are vendored. |
| SixM brand icon | External input for a branded release | Supply an approved original asset with separately documented rights. No development screenshot or unreviewed artwork is included. |

This tree does not include game files, Larp, ViceHook, OpenRAGE or Kerosene source or binaries. Building an installer that bundles dependencies requires reviewing the actual contents of that installer independently of this source tree.
