# Contributing

Thanks for your interest in Frog Player. Before starting a substantial change,
open a GitHub issue to discuss its scope and intended behavior.

## Important licensing note

The repository does not currently include a project-level `LICENSE` file.
Until the project owner chooses and adds a license, do not assume that the
application source is available for reuse or redistribution. Please discuss
this limitation before preparing a contribution that depends on reuse rights.

## Development setup

- Windows 10/11 x64
- .NET SDK `8.0.426` (see `global.json`)
- Git
- Optional: FFmpeg/FFprobe for conversion-related development

From the repository root:

```powershell
dotnet restore .\FrogPlayer.sln
dotnet build .\FrogPlayer.sln -c Release --no-restore
dotnet test .\FrogPlayer.sln -c Release
dotnet format .\FrogPlayer.sln --verify-no-changes
```

## Pull requests

- Keep changes focused and explain the user-visible behavior or rationale.
- Add or update focused tests when changing behavior.
- Do not commit generated build output, signing certificates, passwords,
  private keys, or other secrets.
- Use genuine application captures if adding screenshots; do not present
  promotional artwork as a product screenshot.
- Update the relevant documentation when behavior or supported formats change.

## Reporting issues

Use the repository's [GitHub Issues](https://github.com/sumitsolanki1823-ops/Frog-Media-Player/issues).
Include the Frog Player version, Windows version, reproduction steps, and
relevant non-sensitive logs. Do not attach private media or credentials.
