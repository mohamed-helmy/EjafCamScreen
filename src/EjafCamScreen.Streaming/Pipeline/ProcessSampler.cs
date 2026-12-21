using System.Diagnostics;

namespace EjafCamScreen.Streaming.Pipeline;

/// <summary>Measures this process's CPU, memory and handle usage between samples.</summary>
internal sealed class ProcessSampler : IDisposable
{
    private readonly Process _process = Process.GetCurrentProcess();
    private TimeSpan _lastCpu;
    private long _lastTimestamp;

    public ProcessSampler()
    {
        _lastCpu = _process.TotalProcessorTime;
        _lastTimestamp = Stopwatch.GetTimestamp();
    }

    public Sample Take()
    {
        _process.Refresh();
        var cpu = _process.TotalProcessorTime;
        var now = Stopwatch.GetTimestamp();
        var wall = Stopwatch.GetElapsedTime(_lastTimestamp, now);
        double? cpuPercent = wall > TimeSpan.Zero
            ? (cpu - _lastCpu).TotalMilliseconds / wall.TotalMilliseconds / Environment.ProcessorCount * 100.0
            : null;
        _lastCpu = cpu;
        _lastTimestamp = now;
        return new Sample(cpuPercent, _process.WorkingSet64, _process.PrivateMemorySize64, _process.HandleCount);
    }

    public void Dispose() => _process.Dispose();

    internal readonly record struct Sample(double? CpuPercent, long WorkingSet, long PrivateBytes, int HandleCount);
}
