using System.Collections.Concurrent;

namespace EjafCamScreen.Streaming.Buffers;

/// <summary>
/// Fixed-size pool of pinned frame buffers. Pinned (POH) arrays can be handed to native encoders without
/// extra copies or GC moves. One pool per frame size; when the resolution changes, create a new pool and
/// buffers of the old size are dropped on return instead of being retained.
/// </summary>
public sealed class FrameBufferPool
{
    private readonly ConcurrentQueue<byte[]> _free = new();
    private readonly int _maxRetained;
    private int _retained;
    private long _allocations;
    private long _rents;

    public FrameBufferPool(int bufferSize, int maxRetained)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bufferSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRetained);
        BufferSize = bufferSize;
        _maxRetained = maxRetained;
    }

    public int BufferSize { get; }

    /// <summary>Number of buffers ever allocated. Stays flat in steady state if pooling works.</summary>
    public long Allocations => Interlocked.Read(ref _allocations);

    public long Rents => Interlocked.Read(ref _rents);

    public int Retained => Volatile.Read(ref _retained);

    public byte[] Rent()
    {
        Interlocked.Increment(ref _rents);
        if (_free.TryDequeue(out var buffer))
        {
            Interlocked.Decrement(ref _retained);
            return buffer;
        }

        Interlocked.Increment(ref _allocations);
        return GC.AllocateUninitializedArray<byte>(BufferSize, pinned: true);
    }

    public void Return(byte[] buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (buffer.Length != BufferSize)
        {
            return;
        }

        if (Interlocked.Increment(ref _retained) > _maxRetained)
        {
            Interlocked.Decrement(ref _retained);
            return;
        }

        _free.Enqueue(buffer);
    }
}
