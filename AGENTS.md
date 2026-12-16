# Frog Player — Workspace Agent Guide

Frog Player is a modular `.NET 8` / WPF Windows 11 media player built on Clean Architecture with LibVLCSharp playback, FFmpeg transcoding/probing, Fluent Design UI, and deterministic testing.

## Always-Active Governance

- Architecture & dependency DAG: `@[Architecture Rules](.agents/rules/architecture.md)`
- C# 12 / .NET 8 standards: `@[Coding Standards](.agents/rules/coding-standards.md)`
- WPF Fluent UI & MVVM: `@[UI Design Rules](.agents/rules/ui-design.md)`
- Latency, memory & GPU decoding: `@[Performance Rules](.agents/rules/performance.md)`
- LGPL/GPL boundary & SPDX compliance: `@[Licensing Rules](.agents/rules/licensing.md)`
- Security & untrusted media defense: `@[Security & Privacy Rules](.agents/rules/security-and-privacy.md)`
- Testing pyramid & CI rules: `@[Testing Standards](.agents/rules/testing-standards.md)`
- Product blueprint & compatibility honesty: `@[Blueprint](docs/BLUEPRINT.md)` & `@[Compatibility Matrix](docs/COMPATIBILITY.md)`

## Quick Commands

- Build full solution: `dotnet build FrogPlayer.sln`
- Run unit & media tests: `dotnet test FrogPlayer.sln --filter "FullyQualifiedName~UnitTests|FullyQualifiedName~MediaTests"`
- Format & analyzer check: `dotnet format FrogPlayer.sln --verify-no-changes`
