using EjafCamScreen.Core.Media;

namespace EjafCamScreen.Streaming.Buffers;

/// <summary>A CPU-resident frame whose buffer comes from a <see cref="FrameBufferPool"/>. Dispose returns it.</summary>
public sealed class CpuVideoFrame : IVideoFrame
{
    private readonly FrameBufferPool _pool;
    private byte[]? _buffer;
    private readonly int _length;

    private CpuVideoFrame(FrameBufferPool pool, byte[] buffer, int length, long sequence, int width, int height, PixelFormat format, TimeSpan timestamp)
    {
        _pool = pool;
        _buffer = buffer;
        _length = length;
        Sequence = sequence;
        Width = width;
        Height = height;
        Format = format;
        Timestamp = timestamp;
    }

    public long Sequence { get; }

    public int Width { get; }

    public int Height { get; }

    public PixelFormat Format { get; }

    public TimeSpan Timestamp { get; }

    public bool IsDisposed => Volatile.Read(ref _buffer) is null;

    public ReadOnlyMemory<byte> CpuData => Buffer.AsMemory(0, _length);

    /// <summary>For the producer to fill before handing the frame to the pipeline.</summary>
    public Memory<byte> WritableData => Buffer.AsMemory(0, _length);

    public nint GpuTexture => nint.Zero;

    private byte[] Buffer => Volatile.Read(ref _buffer) ?? throw new ObjectDisposedException(nameof(CpuVideoFrame));

    public static int ByteSize(int width, int height, PixelFormat format) => format switch
    {
        PixelFormat.Bgra32 => checked(width * height * 4),
        PixelFormat.Nv12 => checked(width * height * 3 / 2),
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    public static CpuVideoFrame Rent(FrameBufferPool pool, long sequence, int width, int height, PixelFormat format, TimeSpan timestamp)
    {
        ArgumentNullException.ThrowIfNull(pool);
        var length = ByteSize(width, height, format);
        if (length > pool.BufferSize)
        {
            throw new ArgumentException($"Frame of {length} bytes does not fit pool buffers of {pool.BufferSize} bytes.", nameof(pool));
        }

        return new CpuVideoFrame(pool, pool.Rent(), length, sequence, width, height, format, timestamp);
    }

    public void Dispose()
    {
        var buffer = Interlocked.Exchange(ref _buffer, null);
        if (buffer is not null)
        {
            _pool.Return(buffer);
        }
    }
}
