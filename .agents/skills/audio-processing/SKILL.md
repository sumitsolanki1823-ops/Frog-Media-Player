---
name: audio-processing
description: >-
  Use this skill when implementing 10-band parametric EQ, biquad IIR filters,
  ReplayGain/LUFS loudness normalization, WASAPI device routing, or zero-allocation
  VU/spectrum metering in FrogPlayer.AudioEngine.
---

# Audio Processing & DSP

## 10-Band Parametric Equalizer

Standard ISO center frequencies (Hz):
`[31.25, 62.5, 125, 250, 500, 1000, 2000, 4000, 8000, 16000]`

- Gain range per band: `-12.0 dB` to `+12.0 dB`.
- Pre-amp range: `-12.0 dB` to `+12.0 dB` (auto-attenuate or soft-limit when peak band gain + pre-amp > 0 dBFS).
- Built-in presets: `Flat`, `Bass Boost`, `Vocal Clarity`, `Cinema`, `Podcast`, `Electronic`, `Acoustic`, `Late Night`.

## Loudness Normalization

- Support **ReplayGain** track/album tags and **EBU R128** target loudness (`-14 LUFS` streaming, `-18 LUFS` music, `-23 LUFS` cinema).
- Clamp computed linear gain to prevent inter-sample clipping (`<= 1.0 - truePeak`).

## Real-Time Buffer Rules

- Process audio samples via `Span<float>` without heap allocations.
- Smooth parameter changes across at least 64 samples to prevent zipper noise.
