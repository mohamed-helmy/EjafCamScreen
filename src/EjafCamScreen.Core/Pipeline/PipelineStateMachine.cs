using EjafCamScreen.Core.Observability;
using Microsoft.Extensions.Logging;

namespace EjafCamScreen.Core.Pipeline;

public enum PipelineState
{
    Stopped,
    Starting,
    Running,
    Degraded,
    Recovering,
    Stopping,
}

/// <summary>One state change, with the reason it happened.</summary>
public sealed record PipelineTransition(PipelineState From, PipelineState To, string Reason, DateTimeOffset At);

/// <summary>
/// Explicit, thread-safe pipeline state machine. Every transition is logged and published.
/// Illegal transitions are rejected, so a bug in the engine shows up as a failed transition, not as a silent bad state.
/// </summary>
public sealed class PipelineStateMachine
{
    private static readonly Dictionary<PipelineState, PipelineState[]> Allowed = new()
    {
        [PipelineState.Stopped] = [PipelineState.Starting],
        [PipelineState.Starting] = [PipelineState.Running, PipelineState.Recovering, PipelineState.Stopping],
        [PipelineState.Running] = [PipelineState.Degraded, PipelineState.Recovering, PipelineState.Stopping],
        [PipelineState.Degraded] = [PipelineState.Running, PipelineState.Recovering, PipelineState.Stopping],
        [PipelineState.Recovering] = [PipelineState.Running, PipelineState.Degraded, PipelineState.Recovering, PipelineState.Stopping],
        [PipelineState.Stopping] = [PipelineState.Stopped],
    };

    private readonly Lock _gate = new();
    private readonly ILogger _logger;
    private readonly TimeProvider _time;
    private readonly SnapshotPublisher<PipelineTransition> _transitions;
    private PipelineState _state = PipelineState.Stopped;

    public PipelineStateMachine(ILogger logger, TimeProvider? time = null)
    {
        _logger = logger;
        _time = time ?? TimeProvider.System;
        _transitions = new SnapshotPublisher<PipelineTransition>(
            new PipelineTransition(PipelineState.Stopped, PipelineState.Stopped, "initial", _time.GetUtcNow()));
    }

    public PipelineState State
    {
        get { lock (_gate) { return _state; } }
    }

    /// <summary>Observable stream of transitions. New subscribers immediately receive the latest one.</summary>
    public IObservable<PipelineTransition> Transitions => _transitions;

    public static bool IsAllowed(PipelineState from, PipelineState to) => Allowed[from].Contains(to);

    public bool TryTransition(PipelineState to, string reason) => TryTransition(null, to, reason);

    /// <summary>Transitions only if the current state is <paramref name="expectedFrom"/> (when given) and the move is legal.</summary>
    public bool TryTransition(PipelineState? expectedFrom, PipelineState to, string reason)
    {
        PipelineTransition transition;
        lock (_gate)
        {
            if (expectedFrom is { } e && _state != e)
            {
                return false;
            }

            if (!IsAllowed(_state, to))
            {
                _logger.LogWarning("Rejected pipeline transition {From} -> {To} ({Reason})", _state, to, reason);
                return false;
            }

            transition = new PipelineTransition(_state, to, reason, _time.GetUtcNow());
            _state = to;
            // Publish inside the lock so observers always see transitions in order.
            _logger.LogInformation("Pipeline {From} -> {To}: {Reason}", transition.From, transition.To, reason);
            _transitions.Publish(transition);
        }

        return true;
    }

    public void Transition(PipelineState to, string reason)
    {
        if (!TryTransition(to, reason))
        {
            throw new InvalidOperationException($"Illegal pipeline transition {State} -> {to} ({reason}).");
        }
    }
}
