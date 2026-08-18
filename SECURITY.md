# Security Policy

## Supported releases

Security fixes are provided for the newest published release only. Installers should be downloaded only from this repository's GitHub Releases page and checked against the published SHA-256 checksum and GitHub build-provenance attestation.

## Reporting a vulnerability

Please do not disclose exploitable details in a public issue. Use the repository's **Security → Report a vulnerability** form to open a private security advisory. If private reporting is unavailable, open a public issue requesting a private contact channel without including vulnerability details.

Include the affected version, Windows and Lenovo model, reproduction steps, security impact, and any proposed mitigation. Do not include passwords, tokens, private keys, or unrelated personal data.

## Security design

Quick Control Battery Gauge for Lenovo has no network client, telemetry, updater, advertising, or downloaded executable content. The user interface and background widget run with standard-user privileges. Administrator approval is limited to installation, uninstallation, and a short-lived allow-listed hardware command only when a verified Lenovo adapter denies standard-user access. Unknown models never receive the Flex 4-1580 firmware commands.

The application communicates with Lenovo and Windows hardware interfaces. Those installed drivers and Windows itself remain part of the security trust boundary.
