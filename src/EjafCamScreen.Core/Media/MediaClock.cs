using System.Diagnostics;

namespace EjafCamScreen.Core.Media;

/// <summary>
/// Monotonic clock shared by video and (later) audio so both are timestamped on the same timeline.
/// Not affected by wall-clock changes.
/// </summary>
public sealed class MediaClock
{
    private readonly long _origin = Stopwatch.GetTimestamp();

    public TimeSpan Now => Stopwatch.GetElapsedTime(_origin);
}
