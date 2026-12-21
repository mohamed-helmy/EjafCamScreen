# EjafCamScreen: Phase 1 Assessment

Date: 2026-12-21 · Scope: read-only assessment, no code changes.

## 1. Summary

**There is no existing application to assess.** The repository at `main` has **no commits**, and the only files in the working tree are two images:

```
images/icon.png   1,752,196 bytes
images/logo.png   1,471,992 bytes
```

There is no solution, project file, source code, configuration, installer or CI. As a result:

- Sections 3 (current data path), 5 (bugs/leaks with file:line) and 6 (baseline measurement) are **not applicable**. Nothing exists to trace, audit or measure.
- Working rule 1 ("do not rewrite anything that works") does not limit us: every component in Section 7 is **build new**.
- The plan's "No previously working feature regresses" criterion in the definition of done is satisfied trivially for Release 1.

If a codebase exists somewhere else (another folder, branch, or remote), **stop here and point me to it**. Everything below the logo section would then change.

## 2. Solution structure, versions, dependencies

| Item | Status |
|---|---|
| Solution / projects | None |
| Language / framework | None yet. The target from the brief is .NET 10 (LTS) + Avalonia 12 |
| Third-party dependencies | None |
| Licenses | Only the two images, presumably owned by the company. **Please confirm that we hold the rights to the logo artwork**, because it looks AI-generated (see 4.3). |

### Development environment found

| Check | Result |
|---|---|
| Host OS | Linux x86_64 (verified, `uname -m`) |
| .NET SDK | Not installed at assessment time. Installed afterwards for Phase 2: 10.0.405 in `~/.dotnet` |
| Windows machine for running/testing | None available to this agent |

**This matters for every later phase.** The product is Windows-only: WGC, D3D11, Media Foundation, WASAPI, DPAPI, Credential Manager, tray, and the Run key. On this Linux host:

- *Can do:* write code; build the `net10.0-windows` projects with `EnableWindowsTargeting=true`; run unit tests for `Core`, `Onvif` (golden SOAP files), `Security` (Argon2id, redaction) and the RTSP protocol logic, because these are platform-neutral.
- *Cannot do:* run capture, encoding, DPAPI, tray or installer code, or any baseline/soak measurement.

**Proposal:** the GitHub Actions workflow on `windows-latest` (planned for Phase 9) moves forward to Phase 2, so every PR builds and tests on real Windows from the start. GitHub runners have no GPU, though. Hardware encoding, WGC on a real display, and NVR tests still need a **physical Windows 10/11 POS-class machine**. Please say whether one is available and how I can reach it (or whether you will run checklists manually).

## 3. Current capture → encode → RTSP → ONVIF data path

Not applicable: no code exists. The target data path is in Section 7.

## 4. `images/`: logo and brand colors

### 4.1 Files (verified with `file` and Pillow 10.4)

| File | Format | Size | Alpha | Visible content bbox | Role |
|---|---|---|---|---|---|
| `images/logo.png` | PNG, 8-bit RGBA | 1024×1024 | Yes: 91.1% fully transparent, 7.2% opaque, 1.7% partial | (179,271)–(844,776), ≈665×505 | **Official logo**: monitor + aperture mark with the "ejafCamScreen" wordmark |
| `images/icon.png` | PNG, 8-bit RGBA | 1024×1024 | Yes: 36.1% fully transparent (corners/margin), 61.6% opaque | (101,100)–(923,923), ≈822×822 | **App icon**: rounded-square tile, the same mark with a gradient/glass look |

I am treating `logo.png` as the official logo because it carries the wordmark. `icon.png` is the source for the app, tray and installer icons.

### 4.2 Extracted colors (verified)

Method: the median RGB of pixels with alpha ≥ 250, grouped by hue, saturation and value. The wordmark segments were also sampled by cropping each segment.

**From `logo.png` (authoritative):**

| Token | Hex | Where it appears | Pixel share |
|---|---|---|---|
| **Primary**: Ejaf Blue | **`#194C95`** | Monitor outline, aperture, "ejaf" in the wordmark (`#1A4D96` sampled) | 76% |
| **Secondary**: Cam Cyan | **`#05A1DE`** | Aperture ring arcs, record dot, "Cam" in the wordmark (`#079FDC` sampled) | 12% |
| **Ink**: Screen Navy | **`#19212E`** | "Screen" in the wordmark, monitor neck | 12% |

**From `icon.png` (supporting, for gradients and dark surfaces):**

| Hex | Where it appears |
|---|---|
| `#142F5B` | Tile background, dark end of the gradient |
| `#265992` | Tile background, light end of the gradient |
| `#5DA9D4` | Glow/highlight on the aperture ring |

The median values are rounded to the nearest pixel value. The source art has JPEG-like noise, so expect variation of about ±2 per channel.

### 4.3 WCAG contrast check (verified by calculation)

| Foreground | on white `#FFFFFF` | on dark surface `#121820` |
|---|---|---|
| `#194C95` primary | **8.37 ✅ AA** | 2.13 ❌ |
| `#05A1DE` secondary | **2.93 ❌** (AA text needs 4.5, large text or UI needs 3.0) | 6.08 ✅ AA |
| `#19212E` ink | 16.17 ✅ | n/a (it is a background tone) |

Consequences for Phase 7:

- Light theme: use primary as the accent. Use cyan **only for decorative elements**, not for text or thin icons. For cyan as a text or link color, use a darkened variant (around `#0077A8`, still to be verified).
- Dark theme: use cyan as the accent and lighten the primary blue for any text.

### 4.4 Issues with the image assets

1. **The art has visible noise and soft edges.** It looks AI-generated or upscaled, and the hidden RGB under transparent pixels holds a grey noise texture. The logo looks fine on screen at 1024 px, but there is **no vector (SVG) source**. Small sizes (16/20/24/32 px for the tray and taskbar) will look blurry if we only downscale. **Recommendation:** get a vector redraw, or at least hand-tune 16/24/32 px tray icons.
2. A tray icon at 16 px also needs to read on both light and dark taskbars, and the full mark carries too much detail for that. A simplified "aperture in a screen" glyph is needed.
3. Licensing and ownership of the artwork need confirmation before the logo ships in the installer.

## 5. Bugs, leaks, UI-thread blocking, unbounded queues, extra copies, hardcoded secrets

None found, because there is no code. This audit should be repeated at the end of each phase against the new code, as part of the per-phase report.

## 6. Baseline measurement (1080p30, 10 min)

**Not tested.** There is no application to run, and this host is Linux with no .NET SDK. The first real baseline will come at the end of Phase 3, when capture and encoding exist, and needs the Windows machine from Section 2.

## 7. Recommended target architecture

Because this is a new project, every row is "build new". The "decision" column records choices the brief left open, or where I recommend something different from the brief.

| Component | Decision | Reasoning |
|---|---|---|
| Runtime: .NET 10 LTS | **Build new** | Supported until Nov 2028. It is a good fit for `Span`/`Memory`, `System.Threading.Channels` and `ArrayPool`. |
| UI: Avalonia 12 | **Build new** | Verified on 2026-12-21: Avalonia 12.2.2 is the latest stable release on NuGet. The UI is only a subscriber to the engine (below), so this choice carries little risk. |
| Engine hosting | **Build new**: `Microsoft.Extensions.Hosting` generic host in the same process as the UI, with the UI as just one subscriber | Meets "closing the window never stops streaming". A separate engine process would add IPC and is not needed, because a service cannot capture the desktop anyway (per the brief). |
| `Core` | **Build new** | State machine, versioned config plus migrations, contracts (`IFrameSource`, `IVideoEncoder`, `IStreamSink`), metrics snapshots at ≤1 Hz via `IObservable`/channel |
| Frame transport | **Build new**: `Channel<T>` bounded, `BoundedChannelFullMode.DropOldest`, plus an `itemDropped` callback that increments a counter | The built-in channel has the drop-oldest policy and a drop callback, so no extra dependency is needed. |
| Capture | **Build new**: WGC (`Windows.Graphics.Capture`) via CsWinRT / `Microsoft.Windows.SDK.NET`, with DXGI Desktop Duplication as the fallback, both via **Vortice.Windows** (MIT) for D3D11/DXGI | Keeps frames on the GPU as `ID3D11Texture2D`. Vortice is the maintained, MIT-licensed DirectX binding. |
| Color conversion | **Build new**: D3D11 Video Processor (BGRA→NV12) on the GPU | Avoids the CPU-side copy. The CPU path, with one copy, is used only for software fallback. |
| Encoder | **Build new**: **Media Foundation first**, enumerating hardware H.264/HEVC MFTs (these *are* the NVENC/QSV/AMF encoders, exposed through vendor MFTs), with the Microsoft software H.264 MFT as the final fallback | The brief orders encoders NVENC → QSV → AMF → MF HW → SW. With MF, a single code path reaches all three vendors through `MFTEnumEx` with `MFT_ENUM_FLAG_HARDWARE`, accepts D3D11 textures via `IMFDXGIDeviceManager`, and needs no GPL code or vendor SDK. Direct NVENC SDK integration is something to add **only if** measurements show that MF's NVENC MFT is not good enough (for example latency or rate-control limits). **Licensing:** no FFmpeg, x264 or x265 needed. |
| H.265 | **Optional, hardware only** | The Windows software HEVC encoder needs the Store "HEVC Video Extensions". Offer H.265 only where a hardware HEVC MFT exists. For ONVIF, see the Media2 row below. |
| Audio | **Build new, Phase 3, off by default**: WASAPI loopback via **NAudio** (MIT) or direct COM interop; AAC via the MF AAC encoder MFT; G.711 in our own code (it is trivial) | No new codec dependencies |
| RTSP server | **Decide in Phase 4 by evaluation**, as the brief asks. Initial view below. | |
|  · SharpRTSP | Candidate | A C# library, in process. **License still to be checked** (I believe it is permissive, but have not verified). It is closer to a toolkit than a finished server: Digest auth, multi-client fan-out and UDP need work from us. |
|  · MediaMTX sidecar | Candidate (MIT) | A mature server with Digest auth, TCP and UDP, multiple clients and per-path config out of the box. Costs: a second process (about 15–30 MB RAM) and a publish hop (we push RTSP or RTP to it over localhost), plus a binary that must be signed and shipped. |
|  · Own server on SharpRTSP's parser | Candidate | Most control over latency and buffer reuse. Most code to write and test. |
|  · Current leaning | **MediaMTX sidecar** for Release 1 | It reaches "stable with multiple clients" fastest and with the least risk. Phase 4 will measure the overhead before committing. |
| ONVIF | **Build new, own implementation**: `HttpListener` or Kestrel, plus hand-written SOAP templates with golden-file tests | Existing .NET ONVIF *server* libraries are thin or unmaintained, and the Profile S subset in the brief is small enough to own. **WS-Discovery** uses our own UDP multicast socket. |
| ONVIF Media2 / H.265 | **Recommendation: exclude H.265 from ONVIF in Release 1** and still offer H.265 on the RTSP URL | Media2 roughly doubles the SOAP surface area and the testing needed with NVRs. Treat it as a Release 2 item. |
| `Security` | **Build new**: Argon2id via **Konscious.Security.Cryptography.Argon2** (MIT), DPAPI via `System.Security.Cryptography.ProtectedData` (MIT, Microsoft), HMAC from the BCL | No new non-Microsoft dependency except Argon2. .NET 10 has no built-in Argon2. |
| Logging | **Build new**: Serilog (Apache-2.0) with File sink and a redaction enricher | This is the logger the brief names. |
| Tray / single instance / autostart | **Build new**: Avalonia `TrayIcon`, a named `Mutex` plus a named pipe for "activate first instance", and the HKCU `Run` key | Uses only the BCL and Avalonia |
| Installer | **Recommendation: Inno Setup** (free for commercial use) | There is no existing installer type to follow. MSIX adds problems for an app that binds network ports, uses a sidecar, and needs a Run key and firewall rules. Inno is simple, supports signing via `SignTool`, and is easy to script in CI. WiX v4+ is the alternative if an MSI is required (Group Policy/Intune deployment). **Question for you:** do customers deploy through MSI/Intune? |
| CI | **Build new, moved forward to Phase 2**: GitHub Actions on `windows-latest` | See Section 2 |

### Target data path (for reference in Phases 2–4)

```
WGC FramePool (GPU BGRA texture, pooled)
  → D3D11 VideoProcessor BGRA→NV12 (GPU, pooled NV12 texture)          [0 CPU copies]
  → bounded Channel<FrameLease>(cap≈3, DropOldest, drop counter)
  → MF hardware H.264 MFT (IMFDXGIDeviceManager, async MFT)
  → Annex-B NAL units (ArrayPool buffers)
  → RTP packetizer (RFC 6184, FU-A)  → RTSP clients (TCP interleaved / UDP)
                                      or → MediaMTX sidecar over localhost
ONVIF GetStreamUri → rtsp://<IP of the interface the request arrived on>:<port>/<path>
```

Software fallback path: staging texture → one CPU copy to an NV12 pooled buffer → MF software H.264 MFT.

## 8. Decisions I need from you before Phase 2

1. **Is there an existing codebase elsewhere?** If yes, this assessment has to be redone against it.
2. **Windows test machine:** is a physical Windows 10/11 box (ideally POS-class, with an Intel iGPU) available for capture, encoding and soak runs? Without one, everything from Phase 3 onward will be labelled "compiled only" or "CI only".
3. **RTSP direction:** do you accept the MediaMTX-sidecar leaning, to be confirmed by measurements in Phase 4, or would you rather avoid a second process?
4. **ONVIF H.265:** OK to exclude H.265 from ONVIF in Release 1 (no Media2)?
5. **Installer:** Inno Setup (recommended), or MSI via WiX for managed deployment?
6. **Logo:** confirm ownership. Is a vector redraw or small-size tray glyph possible?
7. **Git:** the repo has no commits. OK to make an initial commit (images + this document + `.gitignore`) on `main`, and then branch per phase?

## 9. Verification status of this document

| Claim | Status |
|---|---|
| Repo contents / no commits | **Verified**: `find`, `git log` |
| Image formats, sizes, alpha fractions, bbox | **Verified**: `file`, Pillow |
| Brand hex colors | **Verified**: pixel medians over opaque pixels (method in 4.2) |
| Contrast ratios | **Verified**: WCAG 2.x relative-luminance formula |
| Host is Linux, no .NET SDK | **Verified**: `uname`, `dotnet` not found |
| Library licenses (Vortice MIT, NAudio MIT, Konscious MIT, Serilog Apache-2.0, MediaMTX MIT) | **From memory, not re-checked.** Will be verified against each package when added and recorded in `THIRD_PARTY_NOTICES.md` |
| Avalonia 12 stability | **Verified**: NuGet lists 12.2.2 as stable |
| SharpRTSP license | **Not verified**: flagged above |
| Baseline performance | **Not tested**: no application exists |
