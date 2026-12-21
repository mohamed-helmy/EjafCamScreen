using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia.Threading;
using EjafCamScreen.Core.Observability;
using EjafCamScreen.Core.Pipeline;
using EjafCamScreen.Streaming;

namespace EjafCamScreen.App.ViewModels;

/// <summary>
/// Dashboard state. Receives pushed snapshots (≤ 1 Hz) from the engine and never polls it.
/// Unmeasured values are shown as "—", never as invented numbers.
/// </summary>
public sealed class MainWindowViewModel : INotifyPropertyChanged, IDisposable
{
    private const string NotAvailable = "—";
    private readonly IDisposable _metricsSubscription;
    private readonly IDisposable _stateSubscription;
    private MetricsSnapshot _metrics;
    private PipelineState _state = PipelineState.Stopped;

    public MainWindowViewModel(StreamingEngine engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _metrics = engine.LatestMetrics;
        StartCommand = new AsyncCommand(() => engine.StartAsync());
        StopCommand = new AsyncCommand(() => engine.StopAsync());
        RestartCommand = new AsyncCommand(() => engine.RestartAsync());
        _metricsSubscription = engine.Metrics.Subscribe(new ActionObserver<MetricsSnapshot>(m => Dispatcher.UIThread.Post(() => Apply(m))));
        _stateSubscription = engine.StateChanges.Subscribe(new ActionObserver<PipelineTransition>(t => Dispatcher.UIThread.Post(() => Apply(t))));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ICommand StartCommand { get; }

    public ICommand StopCommand { get; }

    public ICommand RestartCommand { get; }

    public string State => _state.ToString();

    public bool IsLive => _state is PipelineState.Running or PipelineState.Degraded or PipelineState.Recovering;

    public string LastTransition { get; private set; } = string.Empty;

    public string Source => _metrics.SourceName ?? NotAvailable;

    public string Encoder => _metrics.EncoderName is { } n ? $"{n} ({(_metrics.EncoderIsHardware == true ? "hardware" : "software")})" : NotAvailable;

    public string Resolution => _metrics.SourceWidth is { } w && _metrics.SourceHeight is { } h ? $"{w} × {h}" : NotAvailable;

    public string CaptureFps => Format(_metrics.CaptureFps, "0.0");

    public string EncodeFps => Format(_metrics.EncodeFps, "0.0");

    public string Bitrate => _metrics.BitrateKbps is { } b ? b.ToString("N0", CultureInfo.CurrentCulture) + " kbps" : NotAvailable;

    public string Dropped => _metrics.FramesCaptured > 0
        ? string.Create(CultureInfo.CurrentCulture, $"{_metrics.FramesDropped:N0} of {_metrics.FramesCaptured:N0} ({_metrics.DropRatio:P2})")
        : NotAvailable;

    public string Latency => _metrics.LatencyMs is { } l ? l.ToString("0.0", CultureInfo.CurrentCulture) + " ms" : NotAvailable;

    public string Cpu => _metrics.CpuPercent is { } c ? c.ToString("0.0", CultureInfo.CurrentCulture) + " %" : NotAvailable;

    public string Memory => _metrics.WorkingSetBytes is { } ws ? (ws / 1024.0 / 1024.0).ToString("0", CultureInfo.CurrentCulture) + " MB" : NotAvailable;

    public string Clients => _metrics.ConnectedClients?.ToString(CultureInfo.CurrentCulture) ?? NotAvailable;

    public string Recoveries => _metrics.RecoveryCount.ToString(CultureInfo.CurrentCulture);

    public string LastError => _metrics.LastError ?? string.Empty;

    public void Dispose()
    {
        _metricsSubscription.Dispose();
        _stateSubscription.Dispose();
    }

    private static string Format(double? value, string format) =>
        value?.ToString(format, CultureInfo.CurrentCulture) ?? NotAvailable;

    private void Apply(MetricsSnapshot metrics)
    {
        _metrics = metrics;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty)); // refresh all bindings once per second
    }

    private void Apply(PipelineTransition transition)
    {
        _state = transition.To;
        LastTransition = transition.Reason;
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(IsLive));
        OnPropertyChanged(nameof(LastTransition));
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>Minimal async ICommand that ignores re-entry while running. Avoids an MVVM framework dependency.</summary>
public sealed class AsyncCommand(Func<Task> execute) : ICommand
{
    private bool _running;

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => !_running;

    public async void Execute(object? parameter)
    {
        if (_running)
        {
            return;
        }

        _running = true;
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        try
        {
            await execute().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // async void: an escaping exception would crash the app. The engine logs its own faults.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            System.Diagnostics.Trace.TraceError("Command failed: {0}", ex);
        }
        finally
        {
            _running = false;
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
