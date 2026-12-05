using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Blanker.Services;
using Application = System.Windows.Application;

namespace Blanker.Tray;

public sealed class TrayService : IDisposable
{
    private readonly BlankerController _controller;
    private readonly Action _openSettings;
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon? _iconOn;
    private readonly Icon? _iconOff;

    public TrayService(BlankerController controller, Action openSettings)
    {
        _controller = controller;
        _openSettings = openSettings;

        _iconOn = LoadEmbeddedIcon("Assets/icon.ico");
        _iconOff = LoadEmbeddedIcon("Assets/icon-off.ico") ?? _iconOn;

        _notifyIcon = new NotifyIcon
        {
            Visible = true,
            Icon = PickIcon(),
            Text = TrayText()
        };

        _notifyIcon.DoubleClick += (_, _) => _openSettings();
        _notifyIcon.ContextMenuStrip = BuildMenu();

        _controller.MonitorsChanged += OnStateChanged;
        _controller.SettingsChanged += OnStateChanged;
    }

    private Icon PickIcon() =>
        (_controller.IsEnabled ? _iconOn : _iconOff) ?? SystemIcons.Application;

    private string TrayText() =>
        _controller.IsEnabled ? "Blanker — active" : "Blanker — inactive";

    private static Icon? LoadEmbeddedIcon(string resourcePath)
    {
        try
        {
            var uri = new Uri($"pack://application:,,,/{resourcePath}", UriKind.Absolute);
            var info = Application.GetResourceStream(uri);
            if (info?.Stream is null)
                return null;

            // Icon keeps the stream; copy so the pack stream can close.
            using var source = info.Stream;
            var copy = new MemoryStream();
            source.CopyTo(copy);
            copy.Position = 0;
            return new Icon(copy);
        }
        catch
        {
            return null;
        }
    }

    private void OnStateChanged()
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            _notifyIcon.Icon = PickIcon();
            _notifyIcon.Text = TrayText();
            _notifyIcon.ContextMenuStrip = BuildMenu();
        });
    }

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();
        var menuFont = SystemFonts.MenuFont ?? SystemFonts.DefaultFont;

        var settings = new ToolStripMenuItem("Open settings…");
        settings.Click += (_, _) => _openSettings();
        menu.Items.Add(settings);

        var enabled = new ToolStripMenuItem(_controller.IsEnabled ? "Disable blanking" : "Enable blanking")
        {
            Font = new Font(menuFont, FontStyle.Bold)
        };
        enabled.Click += (_, _) => _controller.SetEnabled(!_controller.IsEnabled);
        menu.Items.Add(enabled);

        menu.Items.Add(new ToolStripSeparator());

        var header = new ToolStripLabel("Blank these monitors")
        {
            Font = new Font(menuFont, FontStyle.Bold)
        };
        menu.Items.Add(header);

        foreach (var monitor in _controller.Monitors)
        {
            var item = new ToolStripMenuItem(monitor.DisplayName)
            {
                Checked = _controller.IsMonitorEnabled(monitor.DeviceName),
                CheckOnClick = true,
                Tag = monitor.DeviceName
            };

            item.CheckedChanged += (_, _) =>
            {
                if (item.Tag is string device)
                    _controller.SetMonitorEnabled(device, item.Checked);
            };

            menu.Items.Add(item);
        }

        menu.Items.Add(new ToolStripSeparator());

        var refresh = new ToolStripMenuItem("Refresh monitors");
        refresh.Click += (_, _) => _controller.RefreshMonitors();
        menu.Items.Add(refresh);

        var exit = new ToolStripMenuItem("Exit");
        exit.Click += (_, _) => Application.Current.Shutdown();
        menu.Items.Add(exit);

        return menu;
    }

    public void Dispose()
    {
        _controller.MonitorsChanged -= OnStateChanged;
        _controller.SettingsChanged -= OnStateChanged;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _iconOn?.Dispose();
        if (!ReferenceEquals(_iconOn, _iconOff))
            _iconOff?.Dispose();
    }
}
