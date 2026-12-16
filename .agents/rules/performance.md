---
description: Real-time playback latency, memory allocation, startup speed, and GPU/CPU performance rules.
---

# Frog Player Performance Rules

## Startup & Memory Budgets

- **Cold Start**: Main window first paint under `400 ms` on SSD systems. Defer heavy media library indexing, FFprobe discovery, and LibVLC initialization off the UI thread after first frame render.
- **Idle Playback RAM**: Target `< 180 MB` working set for 1080p hardware-decoded playback; avoid holding decoded video frames or uncompressed album art bitmaps in unbounded caches.
- **Zero Per-Frame UI Allocations**: Timeline tick updates (`PositionChanged`), audio VU meters, and subtitle render loops MUST NOT allocate strings or collections on every frame on the UI dispatcher. Throttle UI position updates to `<= 30 Hz` unless actively scrubbing.

## Media & Audio Hot Paths

- Use `Span<T>`, `ReadOnlySpan<char>`, `ArrayPool<byte>.Shared`, and `MemoryPool<byte>` for subtitle parsing, audio DSP sample buffers, and playlist/stream parsing.
- Enable GPU hardware decoding (D3D11VA / DXVA2) by default with automatic graceful fallback to software decoding when driver errors occur.
- Use bounded `Channel<T>` queues with backpressure for background thumbnail generation, library indexing, and metadata enrichment.
- All performance-critical paths (subtitle parsing, EQ biquad filter, M3U parsing, library diffing) must have BenchmarkDotNet coverage in `tests/PerformanceTests/`.
