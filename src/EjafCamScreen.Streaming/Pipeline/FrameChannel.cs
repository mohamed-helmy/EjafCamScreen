using System.Threading.Channels;
using EjafCamScreen.Core.Media;

namespace EjafCamScreen.Streaming.Pipeline;

/// <summary>
/// Bounded capture→encode queue. When full, the oldest frame is dropped (disposed, so its buffer returns to
/// the pool) and counted. The writer never blocks, so a slow encoder can never stall capture.
/// </summary>
internal sealed class FrameChannel : IFrameWriter
{
    private readonly Channel<IVideoFrame> _channel;
    private readonly PipelineMetrics _metrics;

    public FrameChannel(int capacity, PipelineMetrics metrics)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _metrics = metrics;
        _channel = Channel.CreateBounded<IVideoFrame>(
            new BoundedChannelOptions(capacity)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false,
                AllowSynchronousContinuations = false,
            },
            OnDropped);
    }

    public ChannelReader<IVideoFrame> Reader => _channel.Reader;

    public void Write(IVideoFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        _metrics.OnFrameCaptured(frame.Width, frame.Height);
        if (!_channel.Writer.TryWrite(frame))
        {
            // Only happens after Complete(): the pipeline is shutting down.
            OnDropped(frame);
        }
    }

    public void Complete() => _channel.Writer.TryComplete();

    /// <summary>Disposes any frames still queued. Call after the reader has stopped.</summary>
    public void DrainAndDispose()
    {
        while (_channel.Reader.TryRead(out var frame))
        {
            frame.Dispose();
        }
    }

    private void OnDropped(IVideoFrame frame)
    {
        frame.Dispose();
        _metrics.OnFrameDropped();
    }
}
