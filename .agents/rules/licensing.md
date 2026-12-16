---
description: Open-source license compliance, LGPL/GPL isolation boundaries, and third-party attribution rules.
---

# Frog Player Licensing & Compliance Rules

## License Boundary Policy

Frog Player uses a strict **dynamic-process / dynamic-linking isolation model** to prevent license contamination:

1. **LibVLC / LibVLCSharp (`LGPL-2.1+`)**:
   - MUST remain dynamically linked via unmodified NuGet/official native `libvlc` binaries so end users can replace `libvlc.dll` / `libvlccore.dll`.
   - Never statically link LibVLC or copy LGPL C source files directly into Frog Player C# assemblies.
2. **FFmpeg (`LGPL-2.1+` or `GPL-3.0` depending on build flags)**:
   - Always invoke FFmpeg / FFprobe as **external out-of-process binaries** (`Process` wrapper inside `FrogPlayer.Conversion` and `FrogPlayer.Metadata`) over stdin/stdout/CLI arguments.
   - Never P/Invoke or statically link GPL-configured `libavcodec` directly into the `FrogPlayer` process unless the entire distribution complies with GPL.
3. **Font & Asset Hygiene**:
   - Every bundled font, icon, animation, and shader must have a verified permissive license (SIL OFL 1.1, MIT, Apache-2.0, CC0) documented in `docs/THIRD-PARTY-LICENSES.md`.
4. **Dependency Audit Gate**:
   - Before adding any NuGet package or native binary, verify its SPDX license identifier and record it in `docs/THIRD-PARTY-LICENSES.md`. Reject AGPL or proprietary/unlicensed snippets.
