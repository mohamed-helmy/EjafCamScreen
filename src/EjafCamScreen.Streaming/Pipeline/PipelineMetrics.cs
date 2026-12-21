namespace EjafCamScreen.Streaming.Pipeline;

/// <summary>Lock-free counters updated on the hot path. Read as a consistent-enough snapshot once per second.</summary>
internal sealed class PipelineMetrics
{
    private long _captured;
    private long _encoded;
    private long _dropped;
    private long _bytes;
    private long _lastLatencyTicks = -1;
    private int _width;
    private int _height;

    public void OnFrameCaptured(int width, int height)
    {
        Interlocked.Increment(ref _captured);
        Volatile.Write(ref _width, width);
        Volatile.Write(ref _height, height);
    }

    public void OnFrameDropped() => Interlocked.Increment(ref _dropped);

    public void OnPacketEncoded(int bytes, TimeSpan latency)
    {
        Interlocked.Increment(ref _encoded);
        Interlocked.Add(ref _bytes, bytes);
        Interlocked.Exchange(ref _lastLatencyTicks, latency.Ticks);
    }

    public Counters Read() => new(
        Interlocked.Read(ref _captured),
        Interlocked.Read(ref _encoded),
        Interlocked.Read(ref _dropped),
        Interlocked.Read(ref _bytes),
        Interlocked.Read(ref _lastLatencyTicks) is var t and >= 0 ? TimeSpan.FromTicks(t) : null,
        Volatile.Read(ref _width),
        Volatile.Read(ref _height));

    internal readonly record struct Counters(long Captured, long Encoded, long Dropped, long Bytes, TimeSpan? LastLatency, int Width, int Height);
}
