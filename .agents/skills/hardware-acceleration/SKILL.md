---
name: hardware-acceleration
description: >-
  Use this skill when configuring D3D11VA, DXVA2, NVENC, QuickSync, or AMF
  hardware decode/encode selection and driver fallback policies in FrogPlayer.VideoEngine
  and FrogPlayer.Conversion.
---

# Hardware Acceleration Policy

## Decode Policy (`FrogPlayer.VideoEngine`)

- Modes: `Auto` (D3D11VA -> DXVA2 -> Software), `D3D11VA`, `DXVA2`, `SoftwareOnly`.
- Track consecutive hardware decode failures; automatically downgrade to `SoftwareOnly` for the problematic media item and log GPU adapter + codec metadata.

## Encode Policy (`FrogPlayer.Conversion`)

- Probe encoder availability once per session (`h264_nvenc`, `hevc_nvenc`, `h264_qsv`, `h264_amf`).
- Fall back transparently to `libx264` / `libx265` when no hardware encoder is available or if the driver rejects 10-bit/B-frame flags.
