# Phase 2 report: core architecture

Branch: `phase-2-core-architecture` · Date: 2026-12-21

## What changed

| Area | Change |
|---|---|
| Solution | `EjafCamScreen.slnx` with the seven projects from the brief. `Directory.Build.props` turns on nullable, latest analyzers and **warnings as errors**. `Directory.Packages.props` pins versions centrally. `global.json` sets the SDK to .NET 10 and the new test runner. |
| Stack | .NET 10 (SDK 10.0.405), Avalonia **12.2.2**, Microsoft.Extensions.Hosting 10.0.16. Avalonia 12 is a stable release, so the brief's stack is kept as is. |
| `Core` | `PipelineStateMachine` (`Stopped → Starting → Running → Degraded → Recovering → Stopping`) has an explicit table of allowed transitions; every transition is logged and published. `SnapshotPublisher<T>` is a push-only observable that replays the latest value. Media contracts: `IVideoFrame`, `IFrameSource`, `IVideoEncoder`, `IEncodedPacketSink`, `IPipelineComponentFactory`. Shared monotonic `MediaClock`. `MetricsSnapshot`, where null means "not measured". `AppConfig` with schema versioning; `ConfigStore` handles migrations, atomic saves and corrupt files. `AppPaths` points to `%LOCALAPPDATA%\EjafCamScreen`. |
| `Streaming` | `StreamingEngine` runs the source → bounded channel → encoder → sinks pipeline. A supervisor rebuilds a faulted pipeline from fresh components with exponential backoff (1 s → 30 s cap; the backoff resets after 30 s of stable running). Running ↔ Degraded is decided by the per-second drop ratio (>10% / ≤2%). `FrameChannel` is bounded with **DropOldest**: dropped frames are disposed, so their buffers go back to the pool, and counted. `FrameBufferPool` holds pinned buffers of a fixed size. `CpuVideoFrame` returns its buffer exactly once when disposed. Metrics are published every second (intervals under 1 s are raised to 1 s). |
| Placeholder pipeline | `TestPatternSource` (a moving bar in the brand colors) and `NoOpEncoder`, which emits empty packets and says so in its name. They let the real pipeline run until Phase 3. The dashboard shows them by name, so nothing is presented as real capture or encoding. |
| `App` | The engine lives in the .NET generic host, **not in a window**. The UI only subscribes to state and metrics; it never polls the engine. Closing the window hides it and streaming continues. A minimal tray (Open, Start, Stop, Exit) makes that usable. The dashboard shows only measured values; anything not measured yet shows "—" (for example, RTSP clients). A `--start-streaming` flag starts the pipeline at launch. App icon (`.ico`, 16–256 px) and logo are generated from `images/`, and the brand colors come from the assessment. |
| `Onvif`, `Security`, `Platform.Windows` | Empty projects with their references in place. Their content arrives in Phases 3–6. |
| CI | `.github/workflows/ci.yml` restores, builds Release with warnings as errors, tests, and uploads TRX results on `windows-latest`. **Moved forward from Phase 9**, as proposed in the assessment. |
| Licensing | `THIRD_PARTY_NOTICES.md` lists every shipped package with the license read from its NuGet metadata: all MIT, plus ANGLE under BSD-3-Clause. No GPL or LGPL components. |

### New dependencies

| Package | License | Why |
|---|---|---|
| Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent 12.2.2 | MIT | UI stack set by the brief |
| Microsoft.Extensions.Hosting / Logging.Abstractions 10.0.16 | MIT | The host that keeps the engine independent of the window; logging abstraction for Core |
| xunit.v3 4.0.4 (tests only) | Apache-2.0 | Unit tests |

I added no MVVM framework and no Rx library. A 30-line `SnapshotPublisher` and `AsyncCommand` cover what the app needs.

## Verified (and how)

| Claim | How |
|---|---|
| The whole solution builds with zero warnings (warnings are errors) | `dotnet build EjafCamScreen.slnx`, Debug and Release, on Linux |
| **31/31 unit tests pass** | `dotnet test`: three runs in a row, then **5 concurrent runs with all 20 cores at 100% load**, all 31/31 |
| State machine: legal lifecycle, rejected illegal moves, ordered publishing, every state can reach Stopped | `PipelineStateMachineTests` |
| Bounded channel drops the **oldest**, counts each drop, and returns every buffer | `FramePipelineTests.Channel_drops_oldest_counts_drops_and_returns_buffers` (10 frames in, capacity 3 → frames 7, 8, 9 kept, 7 drops counted, all 10 buffers back in the pool) |
| Buffers are reused, with no per-frame allocation | 100 rent/return cycles → 1 allocation. An engine run of 20+ frames allocates ≤ 6 buffers and has **all of them back** after Stop. |
| Recovery: a faulted source is rebuilt with fresh components and returns to Running; Stop works while Recovering | `StreamingEngineTests` |
| Degraded when the encoder is too slow, back to Running when it catches up | `Slow_encoder_drops_frames_and_marks_degraded_then_recovers` |
| Metrics are published at **most once per second**, even if configured faster | `Metrics_are_published_at_most_once_per_second` (configured at 10 ms → ≤ 2 snapshots in 1.6 s, including the replay) |
| Metrics show real values while streaming and nulls when there is nothing to measure (no faked RTSP client count) | `Metrics_report_real_values_while_streaming_and_nulls_when_stopped` |
| Config: defaults, round trip, corrupt file moved aside, newer schema left untouched, chained migrations with a backup, a missing migration does not crash | `ConfigStoreTests` |
| The app starts, streams, and shuts down cleanly | Smoke run of the real app on Linux (X11 backend): `--start-streaming` gave `Stopped → Starting → Running`, then Ctrl+C gave `Running → Stopping → Stopped`, **process exit code 0**. In an earlier manual run, someone pressed Start in the window and the pipeline reached Running, so the window rendered and the controls worked. |

### Bug found and fixed during verification

The first smoke run showed that when the host stopped (Ctrl+C, SIGTERM, or OS shutdown), the engine stopped but the **process kept running**. The UI uses explicit shutdown and was never told. Now `IHostApplicationLifetime.ApplicationStopping` shuts the UI down too. Fixed and re-verified with the smoke run above.

## Not verified (and why)

| Item | Status |
|---|---|
| Running on **Windows** (window, tray icon, `.ico`, DPI manifest) | **Compiled only.** No Windows machine is available to this agent. The CI workflow will be the first Windows build and test run once it's pushed to GitHub. |
| CI workflow | **Not run.** The repo has no GitHub remote yet. |
| The window hiding on close and the tray restoring it | **Not tested.** This needs a person, ideally on Windows. The code path is `MainWindow.OnClosing` → `Hide()`. |
| Performance numbers (CPU/RAM at 1080p30) | **Not measured.** The current pipeline is a synthetic source plus a no-op encoder, so its numbers would not describe the product. The first real baseline comes with Phase 3 capture and encoding on Windows. |
| GPU zero-copy path | **Contract only.** `IVideoFrame.GpuTexture` exists. The implementation is Phase 3. |

## Known gaps deliberately left for later phases

- UI strings are hardcoded in English. Resource files, Arabic and RTL are Phase 7.
- Close behavior is fixed to "hide to tray". The Ask / Minimize / Exit setting and the NVR warning are Phase 6. The tray is minimal and has no LIVE icon yet; the window shows a LIVE badge.
- Logging uses the default host console/debug providers. Serilog channels, rotation and redaction are Phase 8.
- `Program.Main` blocks on `host.StopAsync` (at most 15 s) after the UI exits. This is acceptable during shutdown and it is not on the UI thread's event loop.

## Developer note: build telemetry

Avalonia 12 includes `Avalonia.BuildServices`, which sends anonymous **build-time** telemetry. It does not affect the shipped app. CI opts out with `AVALONIA_TELEMETRY_OPTOUT=1`, and the README tells developers to do the same. The local builds for this phase ran before I found it, so they were not opted out.
