using Avalonia.Controls;
using EjafCamScreen.App.ViewModels;

namespace EjafCamScreen.App.Views;

public partial class MainWindow : Window
{
    private bool _allowClose;

    public MainWindow()
    {
        InitializeComponent();
    }

    public MainWindow(MainWindowViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
    }

    /// <summary>Called by an explicit Exit so the window may really close.</summary>
    internal void AllowClose() => _allowClose = true;

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        // Closing the window must never stop streaming: hide to the tray instead.
        // The configurable Ask / Minimize / Exit behavior and the "NVRs will lose the feed" warning are Phase 6.
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
        }

        base.OnClosing(e);
    }
}
