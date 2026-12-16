# Third-Party Licenses & Compliance

Frog Player enforces strict separation between its core application code and copyleft native media libraries.

## Native & Out-of-Process Media Dependencies

| Component | Integration Boundary | License | Notes |
|---|---|---|---|
| **LibVLC / LibVLCSharp** | Dynamic linking (`libvlc.dll`, `libvlccore.dll`) | `LGPL-2.1+` | Distributed as replaceable dynamic libraries; never statically linked. |
| **FFmpeg / FFprobe** | External out-of-process CLI (`ProcessStartInfo.ArgumentList`) | `LGPL-2.1+` / `GPL-3.0` | Executed strictly as a separate process; never linked in-process. |
| **yt-dlp** | External out-of-process CLI (`tools\yt-dlp.exe`) | `Unlicense` | Public-domain stream URL extractor invoked strictly out-of-process for supported web video links. |

## NuGet & Font Dependencies

| Package / Asset | License | Purpose |
|---|---|---|
| `CommunityToolkit.Mvvm` | `MIT` | MVVM source generators and observable commands |
| `Microsoft.Extensions.*` | `MIT` | Dependency Injection, Logging, Options |
| `xUnit` / `xunit.runner.visualstudio` | `Apache-2.0` | Automated testing framework |
| `Microsoft.NET.Test.Sdk` | `MIT` | VSTest host |
| `Inter` / `JetBrains Mono` / `Noto Sans` | `SIL OFL 1.1` | UI, timecode, and subtitle typography |
