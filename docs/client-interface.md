# Desktop client and distribution boundary

The installed launcher owns its Windows user profile, server browser and account session. The setup manager starts the active desktop executable using that version's installation directory. The contract between them is the release package and inventory, not access to an authentication service administrator account.

## Browser sign-in

1. Discover `/.well-known/sixm-accounts` at the configured HTTPS issuer. Production uses `https://auth.sixm.win`, verifies the response issuer, and restricts discovered website pages to `https://sixm.win`. Account creation opens the discovered `web.register` page.
2. Bind an HTTP listener exclusively to the IPv4 loopback interface on a dynamically assigned port. Generate a cryptographically random PKCE verifier and independent state. Send the port, state and base64url SHA-256 challenge to the discovered `web.launcher_sign_in` page in the user's browser.
3. Receive the one-time code at `/sixm/callback` on that local port. Require the state from the current attempt. Reject unrelated requests and expire the listener. Exchange the code and original verifier with the issuer using HTTPS. Neither code nor verifier belongs in a diagnostic log.
4. Protect the account session using Windows current-user DPAPI and honour expiry and revocation. The trusted TLS identity for a game server and its short-lived, audience-bound game admission are a separate step. Browser sign-in alone grants no authority over a game server.

The implementation and tests for the graphical account client, server preflight, installation detection and server browser are in the separately controlled desktop component. The installer does not replace them or offer a reduced-security login path.

## Game preparation

The reviewed launcher expects a compatible installation from the user. It verifies host and game compatibility, prepares a separate runtime profile and preserves the original installation. The product's release-pinned content manager can inspect, repair and roll back approved Online content. User saves and runtime binaries are excluded from this source candidate. A previously prepared native page is not evidence of clean native page installation on another machine.

## Binary release inputs

The installer requires the launcher package's version descriptor and an exact file inventory. It refuses malformed inventory, unexpected package members and package hashes outside the selected release. Source maintainers need no token or signing private key to build the manager or run the source tests. Publishing a signed product release uses separately controlled hardware or service credentials.
