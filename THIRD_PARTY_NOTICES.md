# Third-party notices

EjafCamScreen is closed-source commercial software. It uses no GPL or LGPL components.
Licenses below were read from each package's NuGet metadata on 2026-12-21 (`dotnet list package --include-transitive`).

## Shipped with the application

| Component | Version | License | Why it is needed |
|---|---|---|---|
| Avalonia (Avalonia, .Desktop, .Themes.Fluent, .Win32, .Skia, .HarfBuzz, .Native, .X11, .FreeDesktop, .FreeDesktop.AtSpi, .Remote.Protocol) | 12.2.2 | MIT | UI framework (window, tray icon) |
| Avalonia.Angle.Windows.Natives (ANGLE) | 2.1.27548.20260419 | BSD-3-Clause (license file in package; no SPDX expression in metadata) | OpenGL-on-Direct3D rendering backend used by Avalonia on Windows |
| SkiaSharp (+ NativeAssets.Win32) | 3.119.4 | MIT (Skia itself: BSD-3-Clause) | Avalonia rendering |
| HarfBuzzSharp (+ NativeAssets.Win32) | 8.3.1.3 | MIT (HarfBuzz itself: MIT-style "Old MIT") | Text shaping, including Arabic |
| MicroCom.Runtime | 0.11.7 | MIT | Avalonia COM interop |
| Tmds.DBus.Protocol | 0.94.1 | MIT | Avalonia Linux backend; transitive, unused on Windows |
| Microsoft.Extensions.* (Hosting, DependencyInjection, Logging, Configuration, Options, Diagnostics, FileProviders, Primitives) | 10.0.16 | MIT | Generic host that owns the streaming engine; logging; DI |
| System.Diagnostics.EventLog | 10.0.16 | MIT | Transitive from Microsoft.Extensions.Logging.EventLog |

The Linux and WebAssembly native-asset packages are restored transitively but are not needed on Windows. Phase 9 publishes for `win-x64` only, which drops them from the installer.

Before Release 1, the full license texts (MIT, BSD-3-Clause for ANGLE and Skia, HarfBuzz) must be bundled in the installer under `licenses/`. Tracked for Phase 9.

## Build and test only (not shipped)

| Component | Version | License | Note |
|---|---|---|---|
| xunit.v3 | 4.0.4 | Apache-2.0 | Unit tests |
| Avalonia.BuildServices | 12.0.0 | MIT | Build-time only. Sends anonymous build telemetry unless `AVALONIA_TELEMETRY_OPTOUT=1` is set (CI sets it). |

## Brand assets

`images/logo.png` and `images/icon.png` are company-owned brand assets, not third-party components. Ownership is still to be confirmed (see `docs/ASSESSMENT.md` §4.4).
