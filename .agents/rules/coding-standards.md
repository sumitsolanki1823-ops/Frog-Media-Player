---
description: C# 12 / .NET 8 coding standards, async discipline, nullability, and error handling for Frog Player.
---

# Frog Player Coding Standards

## Language & Compiler Discipline

- Target `.NET 8` (`net8.0` for cross-platform/headless assemblies, `net8.0-windows` only for WPF/Win32 assemblies).
- `<Nullable>enable</Nullable>`, `<ImplicitUsings>enable</ImplicitUsings>`, and `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` are enforced solution-wide via `Directory.Build.props`.
- Use file-scoped namespaces (`namespace FrogPlayer.MediaEngine;`), `record` / `readonly record struct` for immutable value types, and `sealed` by default on concrete classes not designed for inheritance.

## Async & Threading

- Never use `async void` except for top-level WPF/Win32 event handlers that immediately wrap calls in `try/catch` and route failures to `ILogger`.
- Never block on async code (`.Result`, `.Wait()`, `.GetAwaiter().GetResult()`).
- Always propagate `CancellationToken` through I/O, library scanning, metadata probing, network streaming, and FFmpeg conversion APIs.
- Use `.ConfigureAwait(false)` in all non-UI libraries (`Domain`, `Core`, `MediaEngine`, `AudioEngine`, `Subtitles`, `Library`, `Conversion`, `Infrastructure`).

## Error Handling & Validation

- Validate public method arguments using `ArgumentNullException.ThrowIfNull`, `ArgumentException.ThrowIfNullOrWhiteSpace`, and `ArgumentOutOfRangeException`.
- Prefer typed `Result<T, MediaError>` / domain error models for expected playback, I/O, and parsing failures; reserve exceptions for exceptional programmer or fatal runtime faults.
- Never swallow exceptions silently (`catch { }`); always log with structured properties (`ILogger<T>`) and surface actionable user state.
