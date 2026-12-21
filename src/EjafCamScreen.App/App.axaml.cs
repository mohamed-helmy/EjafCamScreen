using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using EjafCamScreen.App.ViewModels;
using EjafCamScreen.App.Views;
using EjafCamScreen.Streaming;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace EjafCamScreen.App;

public partial class App : Application
{
    internal static IServiceProvider Services { get; set; } = null!;

    private MainWindow? _window;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var engine = Services.GetRequiredService<StreamingEngine>();
            var viewModel = new MainWindowViewModel(engine);
            _window = new MainWindow(viewModel);
            desktop.MainWindow = _window;
            desktop.Exit += (_, _) => viewModel.Dispose();
            CreateTrayIcon(desktop, engine);

            // If the host stops first (Ctrl+C, SIGTERM, OS shutdown), the UI must exit too, otherwise the process
            // would linger with a dead engine. Found in the Phase 2 smoke run.
            Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.Register(() =>
                Dispatcher.UIThread.Post(() =>
                {
                    _window?.AllowClose();
                    desktop.Shutdown();
                }));
        }

        base.OnFrameworkInitializationCompleted();
    }

    internal void ShowMainWindow()
    {
        if (_window is null)
        {
            return;
        }

        _window.Show();
        _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    // Minimal tray so the app can be reopened and exited while the window is hidden.
    // The full tray menu (status line, lock settings, autostart, LIVE icon) is Phase 6.
    private void CreateTrayIcon(IClassicDesktopStyleApplicationLifetime desktop, StreamingEngine engine)
    {
        var open = new NativeMenuItem("Open Dashboard");
        open.Click += (_, _) => ShowMainWindow();
        var start = new NativeMenuItem("Start Streaming");
        start.Click += async (_, _) => await engine.StartAsync().ConfigureAwait(true);
        var stop = new NativeMenuItem("Stop Streaming");
        stop.Click += async (_, _) => await engine.StopAsync().ConfigureAwait(true);
        var exit = new NativeMenuItem("Exit");
        exit.Click += (_, _) =>
        {
            _window?.AllowClose();
            desktop.Shutdown();
        };

        var menu = new NativeMenu();
        menu.Items.Add(open);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(start);
        menu.Items.Add(stop);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(exit);

        var tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://EjafCamScreen/Assets/EjafCamScreen.ico"))),
            ToolTipText = "EjafCamScreen",
            Menu = menu,
            IsVisible = true,
        };
        tray.Clicked += (_, _) => ShowMainWindow();
        TrayIcon.SetIcons(this, [tray]);
    }
}
