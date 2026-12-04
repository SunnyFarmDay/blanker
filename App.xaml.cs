using Blanker.Services;
using Blanker.Tray;
using Application = System.Windows.Application;

namespace Blanker;

public partial class App : Application
{
    private BlankerController? _controller;
    private TrayService? _tray;
    private SettingsWindow? _settingsWindow;

    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);

        _controller = new BlankerController();
        _tray = new TrayService(_controller, ShowSettings);
        _controller.Start();
        ShowSettings();
    }

    private void ShowSettings()
    {
        if (_controller is null)
            return;

        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(_controller);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        }

        if (_settingsWindow.IsVisible)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    protected override void OnExit(System.Windows.ExitEventArgs e)
    {
        _settingsWindow?.Close();
        _tray?.Dispose();
        _controller?.Dispose();
        base.OnExit(e);
    }
}
