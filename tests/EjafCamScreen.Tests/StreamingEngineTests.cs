using System.Collections.Concurrent;
using EjafCamScreen.Core.Media;
using EjafCamScreen.Core.Observability;
using EjafCamScreen.Core.Pipeline;
using EjafCamScreen.Streaming;
using EjafCamScreen.Streaming.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace EjafCamScreen.Tests;

public class StreamingEngineTests
{
    private static readonly StreamingEngineOptions FastOptions = new()
    {
        BackoffInitial = TimeSpan.FromMilliseconds(10),
        BackoffMax = TimeSpan.FromMilliseconds(50),
        StopTimeout = TimeSpan.FromSeconds(5),
    };

    private static StreamingEngine CreateEngine(TestFactory factory, StreamingEngineOptions? options = null) =>
        new(factory, options ?? FastOptions, NullLogger<StreamingEngine>.Instance, factory.Clock);

    private static async Task WaitFor(Func<bool> condition, string what, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                Assert.Fail($"Timed out waiting for: {what}");
            }

            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Start_streams_frames_and_stop_returns_every_buffer()
    {
        var factory = new TestFactory();
        await using var engine = CreateEngine(factory);
        var states = new ConcurrentQueue<PipelineState>();
        using var sub = engine.StateChanges.Subscribe(new ActionObserver<PipelineTransition>(t => states.Enqueue(t.To)));

        await engine.StartAsync(TestContext.Current.CancellationToken);
        await WaitFor(() => factory.Encoded >= 20, "20 frames encoded");
        Assert.Equal(PipelineState.Running, engine.State);

        await engine.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(PipelineState.Stopped, engine.State);
        Assert.Equal([PipelineState.Stopped, PipelineState.Starting, PipelineState.Running, PipelineState.Stopping, PipelineState.Stopped], states);
        var pool = factory.Sources.Single().Pool;
        Assert.Equal(pool.Allocations, pool.Retained); // no leaked frame buffers
        Assert.True(pool.Allocations <= 6, $"pool allocated {pool.Allocations} buffers; expected reuse");
        Assert.True(factory.Encoder.Disposed);
    }

    [Fact]
    public async Task Source_fault_recovers_with_fresh_components()
    {
        var factory = new TestFactory { FailFirstSources = 2 };
        await using var engine = CreateEngine(factory);
        var states = new ConcurrentQueue<PipelineState>();
        using var sub = engine.StateChanges.Subscribe(new ActionObserver<PipelineTransition>(t => states.Enqueue(t.To)));

        await engine.StartAsync(TestContext.Current.CancellationToken);
        await WaitFor(() => factory.SourcesCreated >= 3 && engine.State == PipelineState.Running && factory.Encoded > 5, "recovery to Running");

        Assert.Contains(PipelineState.Recovering, states);
        engine.PublishMetrics();
        Assert.Equal(2, engine.LatestMetrics.RecoveryCount);
        Assert.Contains("simulated capture failure", engine.LatestMetrics.LastError, StringComparison.Ordinal);

        await engine.StopAsync(TestContext.Current.CancellationToken);
        Assert.Equal(PipelineState.Stopped, engine.State);
    }

    [Fact]
    public async Task Stop_while_recovering_reaches_stopped()
    {
        var factory = new TestFactory { FailFirstSources = int.MaxValue };
        await using var engine = CreateEngine(factory, FastOptions with { BackoffInitial = TimeSpan.FromSeconds(30), BackoffMax = TimeSpan.FromSeconds(30) });

        await engine.StartAsync(TestContext.Current.CancellationToken);
        await WaitFor(() => engine.State == PipelineState.Recovering, "Recovering");
        await engine.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(PipelineState.Stopped, engine.State);
    }

    [Fact]
    public async Task Slow_encoder_drops_frames_and_marks_degraded_then_recovers()
    {
        var factory = new TestFactory { EncodeDelay = TimeSpan.FromMilliseconds(50) };
        await using var engine = CreateEngine(factory);

        await engine.StartAsync(TestContext.Current.CancellationToken);
        await WaitFor(() => factory.Encoded >= 3, "some frames encoded");
        engine.PublishMetrics(); // baseline interval
        await Task.Delay(300, TestContext.Current.CancellationToken);
        engine.PublishMetrics();

        var m = engine.LatestMetrics;
        Assert.Equal(PipelineState.Degraded, engine.State);
        Assert.True(m.FramesDropped > 0);
        Assert.True(m.FramesCaptured >= m.FramesEncoded + m.FramesDropped);

        factory.EncodeDelay = TimeSpan.Zero;
        await Task.Delay(100, TestContext.Current.CancellationToken);
        engine.PublishMetrics(); // flush interval containing the slow period
        await Task.Delay(300, TestContext.Current.CancellationToken);
        engine.PublishMetrics();
        Assert.Equal(PipelineState.Running, engine.State);

        await engine.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Metrics_are_published_at_most_once_per_second()
    {
        var factory = new TestFactory();
        await using var engine = CreateEngine(factory, FastOptions with { MetricsInterval = TimeSpan.FromMilliseconds(10) });
        var count = 0;
        using var sub = engine.Metrics.Subscribe(new ActionObserver<MetricsSnapshot>(_ => Interlocked.Increment(ref count)));

        engine.StartBackgroundServices();
        await Task.Delay(1600, TestContext.Current.CancellationToken);

        // 1 replayed on subscribe + at most 1 tick in 1.6 s at the 1 s floor.
        Assert.InRange(Volatile.Read(ref count), 1, 2);
    }

    [Fact]
    public async Task Metrics_report_real_values_while_streaming_and_nulls_when_stopped()
    {
        var factory = new TestFactory();
        await using var engine = CreateEngine(factory);
        engine.PublishMetrics();
        Assert.Null(engine.LatestMetrics.CaptureFps);
        Assert.Null(engine.LatestMetrics.SourceWidth);

        await engine.StartAsync(TestContext.Current.CancellationToken);
        await WaitFor(() => factory.Encoded >= 5, "frames");
        engine.PublishMetrics();
        await Task.Delay(200, TestContext.Current.CancellationToken);
        engine.PublishMetrics();

        var m = engine.LatestMetrics;
        Assert.Equal(64, m.SourceWidth);
        Assert.Equal(36, m.SourceHeight);
        Assert.True(m.CaptureFps > 0);
        Assert.NotNull(m.LatencyMs);
        Assert.NotNull(m.WorkingSetBytes);
        Assert.Null(m.ConnectedClients); // RTSP does not exist yet: must not be faked as 0
        Assert.Equal(factory.Encoder.Name, m.EncoderName);

        await engine.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Restart_and_repeated_start_stop_are_safe()
    {
        var factory = new TestFactory();
        await using var engine = CreateEngine(factory);
        for (var i = 0; i < 3; i++)
        {
            await engine.StartAsync(TestContext.Current.CancellationToken);
            await engine.StartAsync(TestContext.Current.CancellationToken); // idempotent
            await engine.RestartAsync(TestContext.Current.CancellationToken);
            await engine.StopAsync(TestContext.Current.CancellationToken);
            await engine.StopAsync(TestContext.Current.CancellationToken); // idempotent
        }

        Assert.Equal(PipelineState.Stopped, engine.State);
    }

    [Fact]
    public void Backoff_grows_exponentially_and_is_capped()
    {
        var engine = CreateEngine(new TestFactory(), FastOptions with { BackoffInitial = TimeSpan.FromSeconds(1), BackoffMax = TimeSpan.FromSeconds(30) });
        Assert.Equal(TimeSpan.FromSeconds(1), engine.Backoff(0));
        Assert.Equal(TimeSpan.FromSeconds(4), engine.Backoff(2));
        Assert.Equal(TimeSpan.FromSeconds(30), engine.Backoff(10));
        Assert.Equal(TimeSpan.FromSeconds(30), engine.Backoff(1000));
    }

    private sealed class TestFactory : IPipelineComponentFactory
    {
        private int _sourcesCreated;
        private CountingEncoder? _encoder;

        public MediaClock Clock { get; } = new();

        public int FailFirstSources { get; init; }

        public TimeSpan EncodeDelay { get; set; }

        public ConcurrentQueue<TestPatternSource> Sources { get; } = new();

        public CountingEncoder Encoder => Volatile.Read(ref _encoder) ?? throw new InvalidOperationException("No encoder created yet.");

        /// <summary>Frames encoded by the current encoder; 0 before the engine creates one.</summary>
        public long Encoded => Volatile.Read(ref _encoder)?.Encoded ?? 0;

        public int SourcesCreated => Volatile.Read(ref _sourcesCreated);

        public IFrameSource CreateSource()
        {
            var n = Interlocked.Increment(ref _sourcesCreated);
            if (n <= FailFirstSources)
            {
                return new FailingSource();
            }

            var source = new TestPatternSource(64, 36, 100, Clock);
            Sources.Enqueue(source);
            return source;
        }

        public IVideoEncoder CreateEncoder()
        {
            var encoder = new CountingEncoder(this);
            Volatile.Write(ref _encoder, encoder);
            return encoder;
        }

        public VideoEncoderSettings CreateEncoderSettings() => new(VideoCodec.H264, 64, 36, 100, 1000, 200);

        public IReadOnlyList<IEncodedPacketSink> CreateSinks() => [];
    }

    private sealed class FailingSource : IFrameSource
    {
        public string Name => "failing";

        public async Task RunAsync(IFrameWriter output, CancellationToken cancellationToken)
        {
            await Task.Delay(5, cancellationToken);
            throw new InvalidOperationException("simulated capture failure");
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class CountingEncoder(TestFactory owner) : IVideoEncoder
    {
        private long _encoded;

        public string Name => "counting test encoder";

        public bool IsHardware => false;

        public long Encoded => Interlocked.Read(ref _encoded);

        public bool Disposed { get; private set; }

        public ValueTask InitializeAsync(VideoEncoderSettings settings, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public async ValueTask EncodeAsync(IVideoFrame frame, IEncodedPacketSink output, CancellationToken cancellationToken)
        {
            if (owner.EncodeDelay > TimeSpan.Zero)
            {
                await Task.Delay(owner.EncodeDelay, cancellationToken);
            }

            Assert.False(frame.CpuData.IsEmpty);
            await output.WriteAsync(new EncodedPacket(new byte[100], frame.Timestamp, frame.Timestamp, true, VideoCodec.H264), cancellationToken);
            Interlocked.Increment(ref _encoded);
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
