---
name: performance-profiling
description: >-
  Use this skill when profiling startup latency, working-set RAM, UI frame drops,
  or optimizing Span<T> / ArrayPool hot paths in Frog Player.
---

# Performance Profiling & Optimization

## Budgets

- Cold start first frame: `< 400 ms`
- 1080p hardware-decoded playback RAM: `< 180 MB`
- Per-frame UI dispatcher position tick: `0 B` heap allocations, throttled `<= 30 Hz`

## Workflow

1. **Measure First**: Run `dotnet-counters monitor` or `tests/PerformanceTests` before changing hot paths.
2. **Eliminate Allocations**: Replace `string.Split` in subtitle/M3U parsers with `ReadOnlySpan<char>.Split` or `MemoryExtensions.IndexOf`.
3. **Bounded Concurrency**: Use `Channel.CreateBounded<T>` with `BoundedChannelFullMode.DropOldest` or `Wait` for thumbnail & metadata pipelines.
4. **Verify**: Re-run benchmarks and confirm both speed (`ns/op`) and memory (`B/op`) improved.
