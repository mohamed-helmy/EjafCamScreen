using System.Runtime.InteropServices;
using EjafCamScreen.Core.Media;
using EjafCamScreen.Streaming.Buffers;

namespace EjafCamScreen.Streaming.Diagnostics;

/// <summary>
/// Synthetic BGRA source: a moving bar at a fixed frame rate. Used until real capture exists (Phase 3),
/// and afterwards for diagnostics and tests. It exercises the same pooled-buffer path as real capture.
/// </summary>
public sealed class TestPatternSource : IFrameSource
{
    private readonly int _width;
    private readonly int _height;
    private readonly int _fps;
    private readonly MediaClock _clock;
    private readonly FrameBufferPool _pool;

    public TestPatternSource(int width, int height, int fps, MediaClock clock, int poolSize = 6)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fps);
        _width = width;
        _height = height;
        _fps = fps;
        _clock = clock;
        _pool = new FrameBufferPool(CpuVideoFrame.ByteSize(width, height, PixelFormat.Bgra32), poolSize);
    }

    public string Name => $"Test pattern {_width}x{_height}@{_fps}";

    public FrameBufferPool Pool => _pool;

    public async Task RunAsync(IFrameWriter output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1.0 / _fps));
        long sequence = 0;
        var barWidth = Math.Max(1, _width / 16);
        while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
        {
            var frame = CpuVideoFrame.Rent(_pool, sequence, _width, _height, PixelFormat.Bgra32, _clock.Now);
            var pixels = MemoryMarshal.Cast<byte, uint>(frame.WritableData.Span);
            pixels.Fill(0xFF194C95); // brand primary, BGRA little-endian = 0xAARRGGBB
            var x = (int)(sequence * 8 % _width);
            var w = Math.Min(barWidth, _width - x);
            for (var row = 0; row < _height; row++)
            {
                pixels.Slice(row * _width + x, w).Fill(0xFF05A1DE);
            }

            output.Write(frame); // ownership transferred
            sequence++;
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
