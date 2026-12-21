using Avalonia;
using EjafCamScreen.Core;
using EjafCamScreen.Core.Configuration;
using EjafCamScreen.Core.Media;
using EjafCamScreen.Streaming;
using EjafCamScreen.Streaming.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EjafCamScreen.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // The streaming engine lives in the generic host, not in any window. The UI is a subscriber only.
        using var host = BuildHost(args);
        host.Start();
        try
        {
            App.Services = host.Services;
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
        }
        finally
        {
            host.StopAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
        }
    }

    // Also used by the Avalonia previewer.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();

    private static IHost BuildHost(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        var paths = new AppPaths();
        builder.Services.AddSingleton(paths);
        builder.Services.AddSingleton(sp => new ConfigStore(paths.ConfigFile, sp.GetRequiredService<ILogger<ConfigStore>>()));
        builder.Services.AddSingleton(sp => sp.GetRequiredService<ConfigStore>().Load());
        builder.Services.AddSingleton<MediaClock>();

        // Phase 2: synthetic source + no-op encoder. Phase 3 swaps in Windows capture and MF encoders.
        builder.Services.AddSingleton<IPipelineComponentFactory>(sp =>
            new DiagnosticPipelineFactory(sp.GetRequiredService<MediaClock>(), fps: sp.GetRequiredService<AppConfig>().Video.Fps));
        builder.Services.AddSingleton(sp => new StreamingEngineOptions
        {
            FrameQueueCapacity = sp.GetRequiredService<AppConfig>().Video.FrameQueueCapacity,
        });
        builder.Services.AddSingleton<StreamingEngine>();
        builder.Services.AddHostedService(sp => new EngineHostedService(
            sp.GetRequiredService<StreamingEngine>(),
            startStreaming: args.Contains("--start-streaming", StringComparer.OrdinalIgnoreCase)));
        return builder.Build();
    }
}

/// <summary>Ties the engine's lifetime to the process (host), never to a window.</summary>
internal sealed class EngineHostedService(StreamingEngine engine, bool startStreaming) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        engine.StartBackgroundServices();
        if (startStreaming)
        {
            await engine.StartAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken) => await engine.DisposeAsync().ConfigureAwait(false);
}
