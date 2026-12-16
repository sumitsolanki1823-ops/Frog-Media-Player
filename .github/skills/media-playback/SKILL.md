---
name: media-playback
description: >-
  Use this skill when designing or modifying playback state machines, gapless
  transitions, A-B looping, playback speed control, resume position, or queue
  orchestration in FrogPlayer.MediaEngine.
---

# Media Playback State Machine

## Valid States

`Stopped` -> `Opening` -> `Playing` <-> `Paused` -> `Buffering` -> `Completed` | `Error`

## Key Capabilities & Invariants

1. **A-B Loop**:
   - Requires `PointA >= TimeSpan.Zero` and `PointB > PointA + TimeSpan.FromMilliseconds(200)`.
   - When `CurrentPosition >= PointB`, seek atomically back to `PointA`. Clear A-B loop when media changes.
2. **Playback Speed**:
   - Clamp rate strictly between `0.25` and `4.0`. Preserve audio pitch correction unless explicitly disabled.
3. **Resume Position**:
   - Persist last position when stopped if `Position > 10s` and `Position < Duration * 0.95`; clear resume marker on completion.
4. **Gapless Audio Playback**:
   - Pre-parse next queue item metadata while current track has `<= 10s` remaining so transitions avoid UI stalls.

## Verification

Run deterministic state-machine transitions in `tests/UnitTests/` using a fake `IMediaPlaybackEngine`.
