# Report a vulnerability

Report security problems privately through [GitHub's private vulnerability reporting](https://github.com/PlaySixM/launcher/security/advisories/new), or by email to sixmsupport@gmail.com. Do not open a public issue for them.

Include the affected launcher version, what you expected and what happened, and a minimal redacted description. Do not attach credentials, live account records, private keys, raw network captures or crash dumps.

## Verifying a download

Every release attaches `SixM Setup.exe` with a `.sha256` file. Compare it before running Setup:

~~~powershell
Get-FileHash ".\SixM Setup.exe" -Algorithm SHA256
~~~

Launchers from v0.2.34 install updates only from a feed signed by the SixM release key, whose certificate hash is built into the launcher. The signing key is never stored in this repository or on GitHub.
