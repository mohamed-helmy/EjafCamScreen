# EjafCamScreen.

Turns a Windows POS computer's screen into a virtual IP camera that CCTV/NVR systems can discover over ONVIF and pull over RTSP.

**Status:** Phase 2 (core architecture). There is no real screen capture, encoding, RTSP or ONVIF yet: the app streams a synthetic test pattern through the real pipeline so state, metrics and recovery can be exercised. See `docs/`.

## Requirements

- Windows 10 1903+ or Windows 11 (the product's only targets)
- .NET SDK 10.0.100 or later (`global.json`)

## Build and test

```powershell
$env:AVALONIA_TELEMETRY_OPTOUT = "1"   # recommended: opt out of Avalonia build telemetry
dotnet build EjafCamScreen.slnx
dotnet test --solution EjafCamScreen.slnx
```

Run the app: `dotnet run --project src/EjafCamScreen.App`. Add `-- --start-streaming` to start the pipeline at launch.

The libraries and tests also build and run on Linux. The app project targets `net10.0-windows` and builds on Linux via `EnableWindowsTargeting`.

## Layout

| Project | Purpose |
|---|---|
| `EjafCamScreen.Core` | Pipeline state machine, versioned config, media contracts, metrics snapshots |
| `EjafCamScreen.Streaming` | Streaming engine, bounded frame channel, buffer pool (RTSP in Phase 4) |
| `EjafCamScreen.Onvif` | ONVIF Profile S services (Phase 4) |
| `EjafCamScreen.Security` | Password hashing, protected storage, redaction (Phase 5) |
| `EjafCamScreen.Platform.Windows` | WGC/DXGI capture, Media Foundation, WASAPI, tray, autostart (Phases 3, 6) |
| `EjafCamScreen.App` | Avalonia UI; hosts the engine in the .NET generic host |
| `tests/EjafCamScreen.Tests` | Unit tests |
