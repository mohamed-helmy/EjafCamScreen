namespace EjafCamScreen.Core.Media;

public enum PixelFormat
{
    Bgra32,
    Nv12,
}

public enum VideoCodec
{
    H264,
    H265,
}

/// <summary>
/// A captured video frame. Ownership is explicit: whoever holds the frame must dispose it exactly once,
/// which returns its buffer (CPU) or texture (GPU) to its pool. Dispose is idempotent.
/// </summary>
public interface IVideoFrame : IDisposable
{
    long Sequence { get; }

    int Width { get; }

    int Height { get; }

    PixelFormat Format { get; }

    /// <summary>Capture time on the shared <see cref="MediaClock"/>.</summary>
    TimeSpan Timestamp { get; }

    /// <summary>CPU-side pixel data, or empty for GPU-resident frames.</summary>
    ReadOnlyMemory<byte> CpuData { get; }

    /// <summary>Native GPU texture pointer (ID3D11Texture2D*), or <see cref="nint.Zero"/> for CPU frames.</summary>
    nint GpuTexture { get; }
}

/// <summary>Where a frame source delivers frames. Writing transfers ownership and never blocks.</summary>
public interface IFrameWriter
{
    void Write(IVideoFrame frame);
}

/// <summary>A capture source such as WGC, DXGI duplication or a test pattern.</summary>
public interface IFrameSource : IAsyncDisposable
{
    string Name { get; }

    /// <summary>
    /// Produces frames into <paramref name="output"/> until cancelled. Returning without cancellation,
    /// or throwing, is treated as a pipeline fault.
    /// </summary>
    Task RunAsync(IFrameWriter output, CancellationToken cancellationToken);
}

public sealed record VideoEncoderSettings(
    VideoCodec Codec,
    int Width,
    int Height,
    int Fps,
    int BitrateKbps,
    int GopFrames);

/// <summary>An encoded access unit (Annex-B). The data is only valid for the duration of the write call.</summary>
public readonly record struct EncodedPacket(
    ReadOnlyMemory<byte> Data,
    TimeSpan Timestamp,
    TimeSpan CaptureTimestamp,
    bool IsKeyFrame,
    VideoCodec Codec);

public interface IEncodedPacketSink
{
    ValueTask WriteAsync(EncodedPacket packet, CancellationToken cancellationToken);
}

public interface IVideoEncoder : IAsyncDisposable
{
    string Name { get; }

    bool IsHardware { get; }

    ValueTask InitializeAsync(VideoEncoderSettings settings, CancellationToken cancellationToken);

    /// <summary>
    /// Encodes one frame. The encoder must not use <paramref name="frame"/> after the returned task completes;
    /// the caller disposes it.
    /// </summary>
    ValueTask EncodeAsync(IVideoFrame frame, IEncodedPacketSink output, CancellationToken cancellationToken);
}

/// <summary>
/// Creates a fresh set of pipeline components for each (re)start, so recovery never reuses a faulted component.
/// </summary>
public interface IPipelineComponentFactory
{
    IFrameSource CreateSource();

    IVideoEncoder CreateEncoder();

    VideoEncoderSettings CreateEncoderSettings();

    IReadOnlyList<IEncodedPacketSink> CreateSinks();
}
