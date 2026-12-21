# Frog Player update releases

Frog Player checks a developer-controlled HTTPS manifest. Uptodown is a distribution channel only; it does not send update notifications to an independently installed desktop application.

## Publishing a release

1. Build and publish a signed x64 NSIS installer.
2. Calculate the installer SHA-256:
   ```powershell
   Get-FileHash .\artifacts\installer\setup-frogplayer-win64.exe -Algorithm SHA256
   ```
3. Copy `build/update-manifest.example.json` and set `latestVersion`, `releaseDate`, `downloadUrl`, `sha256`, `fileSize`, `releaseNotes`, and `releasePageUrl`.
4. Host the manifest over HTTPS at the URL configured in Frog Player settings. GitHub Releases asset URLs and a dedicated CDN are supported.
5. Keep `downloadUrl` HTTPS. Use a stable installer filename and do not replace an existing published installer.
6. Publish the installer and manifest only after the Authenticode certificate and publisher match `FrogPlayer Studio`.
7. Submit the same release to Uptodown only after the independently downloadable HTTPS installer is available.

## Manifest

The example is at [build/update-manifest.example.json](../build/update-manifest.example.json).

The app rejects:
- Manifests for another app ID.
- Invalid semantic versions.
- Non-HTTPS package URLs.
- Missing or malformed SHA-256 values.
- Packages whose SHA-256 or Authenticode publisher verification fails.
- Downgrades that are not greater than the installed version.

## Silent upgrades

The NSIS installer accepts `/S /RESTART=1`. It closes the running application safely, preserves `settings.json` and `library.db`, writes backups, installs in place, and restarts Frog Player after a successful silent update.

Never distribute an unsigned installer or point the manifest at an uncontrolled URL.
