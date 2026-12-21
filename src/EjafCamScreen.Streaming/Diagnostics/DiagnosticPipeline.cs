using EjafCamScreen.Core.Media;

namespace EjafCamScreen.Streaming.Diagnostics;

/// <summary>
/// Placeholder encoder for Phase 2. It does NOT compress anything: it emits an empty packet per frame so the
/// pipeline, counters and latency can be exercised end to end. Its name says so, and the dashboard shows it.
/// Replaced by Media Foundation encoders in Phase 3.
/// </summary>
public sealed class NoOpEncoder : IVideoEncoder
{
    public string Name => "None (diagnostic, no encoding)";

    public bool IsHardware => false;

    public ValueTask InitializeAsync(VideoEncoderSettings settings, CancellationToken cancellationToken) => ValueTask.CompletedTask;

    public ValueTask EncodeAsync(IVideoFrame frame, IEncodedPacketSink output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(output);
        return output.WriteAsync(new EncodedPacket(ReadOnlyMemory<byte>.Empty, frame.Timestamp, frame.Timestamp, IsKeyFrame: true, VideoCodec.H264), cancellationToken);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>Wires the test pattern and no-op encoder. Used by the app until Phase 3 provides real capture.</summary>
public sealed class DiagnosticPipelineFactory(MediaClock clock, int width = 1920, int height = 1080, int fps = 30) : IPipelineComponentFactory
{
    public IFrameSource CreateSource() => new TestPatternSource(width, height, fps, clock);

    public IVideoEncoder CreateEncoder() => new NoOpEncoder();

    public VideoEncoderSettings CreateEncoderSettings() => new(VideoCodec.H264, width, height, fps, BitrateKbps: 0, GopFrames: fps * 2);

    public IReadOnlyList<IEncodedPacketSink> CreateSinks() => [];
}
