using EjafCamScreen.Core.Media;
using EjafCamScreen.Core.Observability;
using EjafCamScreen.Core.Pipeline;
using EjafCamScreen.Streaming.Pipeline;
using Microsoft.Extensions.Logging;

namespace EjafCamScreen.Streaming;

public sealed record StreamingEngineOptions
{
    public int FrameQueueCapacity { get; init; } = 3;

    /// <summary>Metrics publish period. Values under one second are raised to one second.</summary>
    public TimeSpan MetricsInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Drop ratio over one metrics interval that moves Running to Degraded.</summary>
    public double DegradedDropRatio { get; init; } = 0.10;

    /// <summary>Drop ratio at or under which Degraded returns to Running.</summary>
    public double HealthyDropRatio { get; init; } = 0.02;

    public TimeSpan BackoffInitial { get; init; } = TimeSpan.FromSeconds(1);

    public TimeSpan BackoffMax { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>A run that lasted at least this long resets the backoff.</summary>
    public TimeSpan StableRunDuration { get; init; } = TimeSpan.FromSeconds(30);

    public TimeSpan StopTimeout { get; init; } = TimeSpan.FromSeconds(10);
}

/// <summary>
/// Owns the capture → bounded queue → encode → sinks pipeline. It has no dependency on any window:
/// the UI is just one subscriber to <see cref="StateChanges"/> and <see cref="Metrics"/>.
/// A faulted pipeline is torn down and rebuilt from fresh components with exponential backoff.
/// </summary>
public sealed class StreamingEngine : IAsyncDisposable
{
    private readonly IPipelineComponentFactory _factory;
    private readonly StreamingEngineOptions _options;
    private readonly ILogger _logger;
    private readonly MediaClock _clock;
    private readonly TimeProvider _time;
    private readonly PipelineStateMachine _state;
    private readonly SnapshotPublisher<MetricsSnapshot> _metricsPublisher;
    private readonly PipelineMetrics _metrics = new();
    private readonly ProcessSampler _process = new();
    private readonly SemaphoreSlim _control = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Lock _metricsGate = new();

    private CancellationTokenSource? _runCts;
    private Task? _supervisor;
    private Task? _metricsLoop;
    private volatile ActiveComponents? _active;
    private volatile string? _lastError;
    private int _recoveries;
    private PipelineMetrics.Counters _previous;
    private long _previousTimestamp;
    private int _disposed;

    public StreamingEngine(IPipelineComponentFactory factory, StreamingEngineOptions options, ILogger<StreamingEngine> logger, MediaClock clock, TimeProvider? time = null)
    {
        _factory = factory;
        _options = options;
        _logger = logger;
        _clock = clock;
        _time = time ?? TimeProvider.System;
        _state = new PipelineStateMachine(logger, _time);
        _metricsPublisher = new SnapshotPublisher<MetricsSnapshot>(MetricsSnapshot.Initial(_time.GetUtcNow()));
        _previousTimestamp = _time.GetTimestamp();
    }

    public PipelineState State => _state.State;

    public IObservable<PipelineTransition> StateChanges => _state.Transitions;

    public IObservable<MetricsSnapshot> Metrics => _metricsPublisher;

    public MetricsSnapshot LatestMetrics => _metricsPublisher.Latest;

    /// <summary>Starts the metrics publisher. Streaming itself starts only via <see cref="StartAsync"/>.</summary>
    public void StartBackgroundServices()
    {
        _metricsLoop ??= Task.Run(() => MetricsLoopAsync(_lifetime.Token));
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        await _control.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_state.State != PipelineState.Stopped)
            {
                return;
            }

            _state.Transition(PipelineState.Starting, "start requested");
            _runCts = new CancellationTokenSource();
            var token = _runCts.Token;
            _supervisor = Task.Run(() => SuperviseAsync(token), CancellationToken.None);
        }
        finally
        {
            _control.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        await _control.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_state.State == PipelineState.Stopped)
            {
                return;
            }

            _state.Transition(PipelineState.Stopping, "stop requested");
            await _runCts!.CancelAsync().ConfigureAwait(false);
            try
            {
                await _supervisor!.WaitAsync(_options.StopTimeout, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                _logger.LogError("Pipeline did not stop within {Timeout}; abandoning it", _options.StopTimeout);
            }

            _runCts.Dispose();
            _runCts = null;
            _supervisor = null;
            _active = null;
            _state.Transition(PipelineState.Stopped, "stopped");
            PublishMetrics();
        }
        finally
        {
            _control.Release();
        }
    }

    public async Task RestartAsync(CancellationToken cancellationToken = default)
    {
        await StopAsync(cancellationToken).ConfigureAwait(false);
        await StartAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task SuperviseAsync(CancellationToken ct)
    {
        var attempt = 0;
        while (!ct.IsCancellationRequested)
        {
            var startedAt = _time.GetTimestamp();
            try
            {
                await RunOnceAsync(ct).ConfigureAwait(false);
                return; // only returns normally when cancelled
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Any component failure must lead to recovery, not a crash.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                if (_time.GetElapsedTime(startedAt) >= _options.StableRunDuration)
                {
                    attempt = 0;
                }

                var delay = Backoff(attempt++);
                Interlocked.Increment(ref _recoveries);
                _lastError = ex.Message;
                _logger.LogError(ex, "Pipeline fault; recovering in {Delay} (attempt {Attempt})", delay, attempt);
                _state.TryTransition(PipelineState.Recovering, $"fault: {ex.GetType().Name}: {ex.Message}");
                _active = null;
                try
                {
                    await Task.Delay(delay, _time, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    internal TimeSpan Backoff(int attempt)
    {
        var ticks = _options.BackoffInitial.Ticks * Math.Pow(2, Math.Min(attempt, 20));
        return TimeSpan.FromTicks((long)Math.Min(ticks, _options.BackoffMax.Ticks));
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        var source = _factory.CreateSource();
        await using var sourceScope = source.ConfigureAwait(false);
        var encoder = _factory.CreateEncoder();
        await using var encoderScope = encoder.ConfigureAwait(false);
        var sinks = _factory.CreateSinks();

        await encoder.InitializeAsync(_factory.CreateEncoderSettings(), ct).ConfigureAwait(false);
        _active = new ActiveComponents(source.Name, encoder.Name, encoder.IsHardware);

        var channel = new FrameChannel(_options.FrameQueueCapacity, _metrics);
        var fanout = new FanoutSink(sinks, _metrics, _clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var sourceTask = Task.Run(() => source.RunAsync(channel, linked.Token), CancellationToken.None);
        var encodeTask = Task.Run(() => EncodeLoopAsync(channel, encoder, fanout, linked.Token), CancellationToken.None);

        var from = _state.State;
        if (from is PipelineState.Starting or PipelineState.Recovering)
        {
            _state.TryTransition(from, PipelineState.Running, from == PipelineState.Starting ? "pipeline started" : "pipeline recovered");
        }

        try
        {
            var first = await Task.WhenAny(sourceTask, encodeTask).ConfigureAwait(false);
            await first.ConfigureAwait(false); // rethrows a component fault
            ct.ThrowIfCancellationRequested();
            throw new InvalidOperationException(first == sourceTask
                ? $"Frame source '{source.Name}' ended unexpectedly."
                : $"Encoder loop '{encoder.Name}' ended unexpectedly.");
        }
        finally
        {
            await linked.CancelAsync().ConfigureAwait(false);
            channel.Complete();
            try
            {
                await Task.WhenAll(sourceTask, encodeTask).WaitAsync(_options.StopTimeout, CancellationToken.None).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Already handling the primary fault; secondary errors are logged only.
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                _logger.LogDebug(ex, "Secondary error while tearing down pipeline");
            }
            catch (OperationCanceledException)
            {
            }

            channel.DrainAndDispose();
        }
    }

    private static async Task EncodeLoopAsync(FrameChannel channel, IVideoEncoder encoder, FanoutSink output, CancellationToken ct)
    {
        await foreach (var frame in channel.Reader.ReadAllAsync(ct).ConfigureAwait(false))
        {
            using (frame)
            {
                await encoder.EncodeAsync(frame, output, ct).ConfigureAwait(false);
            }
        }
    }

    private async Task MetricsLoopAsync(CancellationToken ct)
    {
        var interval = _options.MetricsInterval < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : _options.MetricsInterval;
        using var timer = new PeriodicTimer(interval, _time);
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                PublishMetrics();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>Computes rates since the previous publish, updates Degraded/Running, and publishes one snapshot.</summary>
    internal void PublishMetrics()
    {
        lock (_metricsGate)
        {
            PublishMetricsCore();
        }
    }

    private void PublishMetricsCore()
    {
        var now = _time.GetTimestamp();
        var counters = _metrics.Read();
        var elapsed = _time.GetElapsedTime(_previousTimestamp, now).TotalSeconds;
        var prev = _previous;
        _previous = counters;
        _previousTimestamp = now;

        var state = _state.State;
        var streaming = state is PipelineState.Running or PipelineState.Degraded;
        var captured = counters.Captured - prev.Captured;
        var dropped = counters.Dropped - prev.Dropped;
        double? intervalDropRatio = captured > 0 ? (double)dropped / captured : null;

        if (intervalDropRatio is { } r)
        {
            if (state == PipelineState.Running && r > _options.DegradedDropRatio)
            {
                _state.TryTransition(PipelineState.Running, PipelineState.Degraded, $"dropping {r:P0} of frames");
            }
            else if (state == PipelineState.Degraded && r <= _options.HealthyDropRatio)
            {
                _state.TryTransition(PipelineState.Degraded, PipelineState.Running, $"drops recovered to {r:P0}");
            }
        }

        var process = _process.Take();
        var active = _active;
        _metricsPublisher.Publish(new MetricsSnapshot
        {
            At = _time.GetUtcNow(),
            State = _state.State,
            SourceName = active?.SourceName,
            EncoderName = active?.EncoderName,
            EncoderIsHardware = active?.EncoderIsHardware,
            SourceWidth = streaming && counters.Width > 0 ? counters.Width : null,
            SourceHeight = streaming && counters.Height > 0 ? counters.Height : null,
            CaptureFps = streaming && elapsed > 0 ? captured / elapsed : null,
            EncodeFps = streaming && elapsed > 0 ? (counters.Encoded - prev.Encoded) / elapsed : null,
            BitrateKbps = streaming && elapsed > 0 ? (counters.Bytes - prev.Bytes) * 8 / 1000.0 / elapsed : null,
            FramesCaptured = counters.Captured,
            FramesEncoded = counters.Encoded,
            FramesDropped = counters.Dropped,
            DropRatio = counters.Captured > 0 ? (double)counters.Dropped / counters.Captured : null,
            LatencyMs = streaming ? counters.LastLatency?.TotalMilliseconds : null,
            CpuPercent = process.CpuPercent,
            WorkingSetBytes = process.WorkingSet,
            PrivateBytes = process.PrivateBytes,
            HandleCount = process.HandleCount,
            ConnectedClients = null,
            RecoveryCount = Volatile.Read(ref _recoveries),
            LastError = _lastError,
        });
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await StopAsync().ConfigureAwait(false);
        await _lifetime.CancelAsync().ConfigureAwait(false);
        if (_metricsLoop is not null)
        {
            await _metricsLoop.ConfigureAwait(false);
        }

        _lifetime.Dispose();
        _process.Dispose();
        _control.Dispose();
    }

    private sealed record ActiveComponents(string SourceName, string EncoderName, bool EncoderIsHardware);

    private sealed class FanoutSink(IReadOnlyList<IEncodedPacketSink> sinks, PipelineMetrics metrics, MediaClock clock) : IEncodedPacketSink
    {
        public async ValueTask WriteAsync(EncodedPacket packet, CancellationToken cancellationToken)
        {
            metrics.OnPacketEncoded(packet.Data.Length, clock.Now - packet.CaptureTimestamp);
            foreach (var sink in sinks)
            {
                await sink.WriteAsync(packet, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
