using EjafCamScreen.Core.Observability;
using EjafCamScreen.Core.Pipeline;
using Microsoft.Extensions.Logging.Abstractions;

namespace EjafCamScreen.Tests;

public class PipelineStateMachineTests
{
    private static PipelineStateMachine Create() => new(NullLogger.Instance);

    [Fact]
    public void Starts_stopped()
    {
        Assert.Equal(PipelineState.Stopped, Create().State);
    }

    [Fact]
    public void Full_lifecycle_is_allowed_and_published_in_order()
    {
        var sm = Create();
        var seen = new List<PipelineTransition>();
        using var sub = sm.Transitions.Subscribe(new ActionObserver<PipelineTransition>(seen.Add));

        sm.Transition(PipelineState.Starting, "a");
        sm.Transition(PipelineState.Running, "b");
        sm.Transition(PipelineState.Degraded, "c");
        sm.Transition(PipelineState.Recovering, "d");
        sm.Transition(PipelineState.Running, "e");
        sm.Transition(PipelineState.Stopping, "f");
        sm.Transition(PipelineState.Stopped, "g");

        // First item is the replayed initial snapshot.
        Assert.Equal(
            [PipelineState.Stopped, PipelineState.Starting, PipelineState.Running, PipelineState.Degraded, PipelineState.Recovering, PipelineState.Running, PipelineState.Stopping, PipelineState.Stopped],
            seen.Select(t => t.To));
        Assert.Equal("d", seen[4].Reason);
        Assert.Equal(PipelineState.Degraded, seen[4].From);
    }

    [Theory]
    [InlineData(PipelineState.Stopped, PipelineState.Running)]
    [InlineData(PipelineState.Stopped, PipelineState.Stopping)]
    [InlineData(PipelineState.Running, PipelineState.Starting)]
    [InlineData(PipelineState.Running, PipelineState.Stopped)]
    [InlineData(PipelineState.Stopping, PipelineState.Running)]
    [InlineData(PipelineState.Degraded, PipelineState.Starting)]
    public void Illegal_transitions_are_rejected(PipelineState from, PipelineState to)
    {
        Assert.False(PipelineStateMachine.IsAllowed(from, to));
    }

    [Fact]
    public void Rejected_transition_leaves_state_unchanged_and_Transition_throws()
    {
        var sm = Create();
        Assert.False(sm.TryTransition(PipelineState.Running, "skip starting"));
        Assert.Equal(PipelineState.Stopped, sm.State);
        Assert.Throws<InvalidOperationException>(() => sm.Transition(PipelineState.Stopped, "self"));
    }

    [Fact]
    public void Expected_from_guard_prevents_stale_transitions()
    {
        var sm = Create();
        sm.Transition(PipelineState.Starting, "a");
        Assert.False(sm.TryTransition(PipelineState.Running, PipelineState.Degraded, "stale"));
        Assert.Equal(PipelineState.Starting, sm.State);
    }

    [Fact]
    public void Every_state_can_reach_stopped()
    {
        foreach (var state in Enum.GetValues<PipelineState>())
        {
            Assert.True(CanReach(state, PipelineState.Stopped), $"{state} cannot reach Stopped");
        }

        static bool CanReach(PipelineState from, PipelineState target)
        {
            var seen = new HashSet<PipelineState> { from };
            var queue = new Queue<PipelineState>([from]);
            while (queue.TryDequeue(out var s))
            {
                if (s == target)
                {
                    return true;
                }

                foreach (var next in Enum.GetValues<PipelineState>().Where(n => PipelineStateMachine.IsAllowed(s, n) && seen.Add(n)))
                {
                    queue.Enqueue(next);
                }
            }

            return false;
        }
    }
}
