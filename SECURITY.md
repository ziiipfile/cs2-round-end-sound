# Security Policy

## Supported versions

Only the latest release gets security fixes.

## Reporting a vulnerability

Please **do not** open a public issue for security problems.
Use GitHub's private reporting instead: **Security** tab → **Report a vulnerability**.

Include what you found, how to reproduce it, and which version you use. You will get an answer in the private report.

## What the plugin stores

- `addons/counterstrikesharp/plugins/RoundEndSound/data/res_cookies.txt`: one line per player who saved settings in the menu: `SteamID64 enabled(0/1) volume(1-10)`. Nothing else, and it never leaves the server.
- The plugin makes no network requests and sends no data anywhere.

## Release integrity

Releases are built by GitHub Actions from the tagged source (see `.github/workflows/release.yml`). Every release has a `.sha256` file next to the zip. Check it with:

```bash
sha256sum -c RoundEndSound-<version>.zip.sha256
```

On Windows (PowerShell): `Get-FileHash RoundEndSound-<version>.zip -Algorithm SHA256` and compare with the value in the `.sha256` file.
