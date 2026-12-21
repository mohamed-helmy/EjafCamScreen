using EjafCamScreen.Core.Pipeline;

namespace EjafCamScreen.Core.Observability;

/// <summary>
/// Measured pipeline and process metrics, published at most once per second.
/// A null value means "not measured yet" and must be shown as unavailable, never as zero.
/// </summary>
public sealed record MetricsSnapshot
{
    public required DateTimeOffset At { get; init; }

    public required PipelineState State { get; init; }

    public string? SourceName { get; init; }

    public string? EncoderName { get; init; }

    public bool? EncoderIsHardware { get; init; }

    public int? SourceWidth { get; init; }

    public int? SourceHeight { get; init; }

    public double? CaptureFps { get; init; }

    public double? EncodeFps { get; init; }

    public double? BitrateKbps { get; init; }

    public long FramesCaptured { get; init; }

    public long FramesEncoded { get; init; }

    public long FramesDropped { get; init; }

    public double? DropRatio { get; init; }

    /// <summary>Capture-to-encoded latency of the most recent packet.</summary>
    public double? LatencyMs { get; init; }

    public double? CpuPercent { get; init; }

    public long? WorkingSetBytes { get; init; }

    public long? PrivateBytes { get; init; }

    public int? HandleCount { get; init; }

    /// <summary>Connected RTSP clients; null until RTSP exists (Phase 4).</summary>
    public int? ConnectedClients { get; init; }

    public int RecoveryCount { get; init; }

    public string? LastError { get; init; }

    public static MetricsSnapshot Initial(DateTimeOffset at) => new() { At = at, State = PipelineState.Stopped };
}
