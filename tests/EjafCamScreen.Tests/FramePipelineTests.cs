using EjafCamScreen.Core.Media;
using EjafCamScreen.Streaming.Buffers;
using EjafCamScreen.Streaming.Pipeline;

namespace EjafCamScreen.Tests;

public class FramePipelineTests
{
    private static CpuVideoFrame Frame(FrameBufferPool pool, long seq) =>
        CpuVideoFrame.Rent(pool, seq, 4, 2, PixelFormat.Bgra32, TimeSpan.FromMilliseconds(seq));

    [Fact]
    public void Pool_reuses_returned_buffers()
    {
        var pool = new FrameBufferPool(32, maxRetained: 4);
        for (var i = 0; i < 100; i++)
        {
            Frame(pool, i).Dispose();
        }

        Assert.Equal(1, pool.Allocations);
        Assert.Equal(100, pool.Rents);
    }

    [Fact]
    public void Pool_caps_retained_buffers_and_ignores_wrong_sizes()
    {
        var pool = new FrameBufferPool(32, maxRetained: 2);
        var buffers = Enumerable.Range(0, 5).Select(_ => pool.Rent()).ToList();
        buffers.ForEach(pool.Return);
        pool.Return(new byte[64]);
        Assert.Equal(2, pool.Retained);
    }

    [Fact]
    public void Frame_dispose_is_idempotent_and_returns_once()
    {
        var pool = new FrameBufferPool(32, maxRetained: 4);
        var frame = Frame(pool, 0);
        frame.Dispose();
        frame.Dispose();
        Assert.Equal(1, pool.Retained);
        Assert.True(frame.IsDisposed);
        Assert.Throws<ObjectDisposedException>(() => frame.CpuData);
    }

    [Fact]
    public void Channel_drops_oldest_counts_drops_and_returns_buffers()
    {
        var pool = new FrameBufferPool(32, maxRetained: 16);
        var metrics = new PipelineMetrics();
        var channel = new FrameChannel(capacity: 3, metrics);
        var frames = Enumerable.Range(0, 10).Select(i => Frame(pool, i)).ToList();

        frames.ForEach(channel.Write);

        var counters = metrics.Read();
        Assert.Equal(10, counters.Captured);
        Assert.Equal(7, counters.Dropped);
        Assert.All(frames.Take(7), f => Assert.True(f.IsDisposed));

        var remaining = new List<long>();
        while (channel.Reader.TryRead(out var f))
        {
            remaining.Add(f.Sequence);
            f.Dispose();
        }

        Assert.Equal([7, 8, 9], remaining);
        Assert.Equal(10, pool.Retained); // every buffer came back
    }

    [Fact]
    public void Writes_after_complete_are_dropped_and_disposed()
    {
        var pool = new FrameBufferPool(32, maxRetained: 4);
        var metrics = new PipelineMetrics();
        var channel = new FrameChannel(3, metrics);
        channel.Complete();
        var frame = Frame(pool, 0);
        channel.Write(frame);
        Assert.True(frame.IsDisposed);
        Assert.Equal(1, metrics.Read().Dropped);
    }

    [Fact]
    public void Drain_disposes_queued_frames()
    {
        var pool = new FrameBufferPool(32, maxRetained: 4);
        var channel = new FrameChannel(3, new PipelineMetrics());
        var frames = Enumerable.Range(0, 3).Select(i => Frame(pool, i)).ToList();
        frames.ForEach(channel.Write);
        channel.Complete();
        channel.DrainAndDispose();
        Assert.All(frames, f => Assert.True(f.IsDisposed));
    }
}
