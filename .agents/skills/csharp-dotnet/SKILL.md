---
name: csharp-dotnet
description: >-
  Use this skill when writing, refactoring, or reviewing C# 12 and .NET 8 code
  across any Frog Player assembly, configuring project files, DI extensions,
  async cancellation, or enforcing Clean Architecture boundaries.
---

# C# 12 & .NET 8 Development in Frog Player

## When to Use

- Adding or modifying `.cs` files, `.csproj` references, or DI registration (`AddFrogPlayer*`).
- Designing async pipelines, `Channel<T>` workers, or `IDisposable`/`IAsyncDisposable` wrappers.

## Core Conventions

1. **File-scoped namespaces & sealed classes**:
   ```csharp
   namespace FrogPlayer.Domain.Playback;

   public sealed record PlaybackPosition(TimeSpan Position, TimeSpan Duration);
   ```
2. **Central Package Management**: Never put `Version="..."` in `.csproj` `<PackageReference>`. Add versions in `Directory.Packages.props`.
3. **Async & Cancellation**:
   - Propagate `CancellationToken` on every I/O, probe, scan, or network call.
   - Use `.ConfigureAwait(false)` inside all non-UI assemblies.
4. **Validation & Errors**:
   - Use `ArgumentNullException.ThrowIfNull(arg)` and `ArgumentException.ThrowIfNullOrWhiteSpace(str)`.
   - Return `Result<T, MediaError>` from `FrogPlayer.Core` for expected domain/media failures.

## Verification

```powershell
dotnet build FrogPlayer.sln --no-restore
dotnet format FrogPlayer.sln --verify-no-changes
```
