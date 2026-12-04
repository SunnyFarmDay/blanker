using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Blanker.Native;
using Blanker.Services;
using Brush = System.Windows.Media.Brush;
using CheckBox = System.Windows.Controls.CheckBox;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MessageBox = System.Windows.MessageBox;
using Orientation = System.Windows.Controls.Orientation;
using Slider = System.Windows.Controls.Slider;

namespace Blanker;

public partial class SettingsWindow : Window
{
    private readonly BlankerController _controller;
    private bool _capturingHotkey;
    private bool _suppressEvents;
    private string? _opacityDraggingDevice;

    public SettingsWindow(BlankerController controller)
    {
        _controller = controller;
        InitializeComponent();
        WindowChrome.ApplyDarkTitleBar(this);
        Loaded += (_, _) => RefreshFromController();
        _controller.SettingsChanged += OnControllerChanged;
        _controller.MonitorsChanged += OnControllerChanged;
        Closed += (_, _) =>
        {
            _controller.SettingsChanged -= OnControllerChanged;
            _controller.MonitorsChanged -= OnControllerChanged;
        };
    }

    private void OnControllerChanged()
    {
        // Don't rebuild mid-drag — it would rip the slider out from under the pointer.
        if (_opacityDraggingDevice is not null)
            return;

        Dispatcher.Invoke(RefreshFromController);
    }

    private void RefreshFromController()
    {
        _suppressEvents = true;
        EnabledCheck.IsChecked = _controller.IsEnabled;
        WakeOnWindowCheck.IsChecked = _controller.Settings.WakeOnWindowActivity;
        LaunchOnStartupCheck.IsChecked = _controller.Settings.LaunchOnStartup;
        HotkeyBox.Text = _controller.Settings.HotkeyDisplay;
        BlankDelayBox.Text = _controller.Settings.BlankDelaySeconds.ToString("0.##", CultureInfo.InvariantCulture);
        FadeMsBox.Text = _controller.Settings.FadeDurationMs.ToString(CultureInfo.InvariantCulture);
        RebuildMonitorList();
        _suppressEvents = false;
    }

    private void RebuildMonitorList()
    {
        MonitorList.Children.Clear();
        foreach (var monitor in _controller.Monitors)
        {
            var device = monitor.DeviceName;
            var enabled = _controller.IsMonitorEnabled(device);
            var opacityPct = Math.Clamp(_controller.GetMonitorBlankOpacity(device) * 100.0, 5, 100);

            var row = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };

            var box = new CheckBox
            {
                Content = monitor.DisplayName,
                IsChecked = enabled,
                Tag = device
            };
            box.Checked += MonitorCheck_Changed;
            box.Unchecked += MonitorCheck_Changed;
            row.Children.Add(box);

            var strengthHeader = new DockPanel { Margin = new Thickness(28, 8, 0, 0) };
            var pctLabel = new TextBlock
            {
                Text = $"{opacityPct:0}%",
                Width = 40,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)FindResource("TextMuted")
            };
            DockPanel.SetDock(pctLabel, Dock.Right);
            strengthHeader.Children.Add(pctLabel);
            strengthHeader.Children.Add(new TextBlock
            {
                Text = "Blank strength",
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 12,
                Foreground = (Brush)FindResource("TextMuted")
            });
            row.Children.Add(strengthHeader);

            var slider = new Slider
            {
                Minimum = 5,
                Maximum = 100,
                Value = opacityPct,
                IsMoveToPointEnabled = true,
                Margin = new Thickness(28, 6, 0, 0),
                Tag = device,
                IsEnabled = true
            };
            slider.ValueChanged += (_, e) =>
            {
                if (_suppressEvents)
                    return;

                var pct = Math.Clamp(e.NewValue, 5, 100);
                pctLabel.Text = $"{pct:0}%";
                _controller.PreviewMonitorOpacity(device, pct / 100.0);

                if (_opacityDraggingDevice is null)
                    _controller.CommitMonitorOpacity(device);
            };
            slider.PreviewMouseLeftButtonDown += (_, _) => _opacityDraggingDevice = device;
            slider.PreviewMouseLeftButtonUp += (_, _) => EndMonitorOpacityDrag(device);
            slider.LostMouseCapture += (_, _) => EndMonitorOpacityDrag(device);

            row.Children.Add(slider);
            MonitorList.Children.Add(row);
        }
    }

    private void EndMonitorOpacityDrag(string device)
    {
        if (_opacityDraggingDevice != device)
            return;

        _opacityDraggingDevice = null;
        _controller.CommitMonitorOpacity(device);
    }

    private void EnabledCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressEvents)
            return;
        _controller.SetEnabled(EnabledCheck.IsChecked == true);
    }

    private void WakeOnWindowCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressEvents)
            return;
        _controller.SetWakeOnWindowActivity(WakeOnWindowCheck.IsChecked == true);
    }

    private void LaunchOnStartupCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressEvents)
            return;

        var enabled = LaunchOnStartupCheck.IsChecked == true;
        if (_controller.SetLaunchOnStartup(enabled, out var error))
            return;

        _suppressEvents = true;
        LaunchOnStartupCheck.IsChecked = !enabled;
        _suppressEvents = false;
        MessageBox.Show(
            this,
            error ?? "Could not update Windows startup.",
            "Blanker",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    private void MonitorCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressEvents || sender is not CheckBox box || box.Tag is not string device)
            return;
        _controller.SetMonitorEnabled(device, box.IsChecked == true);
    }

    private void HotkeyBox_GotFocus(object sender, RoutedEventArgs e)
    {
        _capturingHotkey = true;
        HotkeyBox.ToolTip = "Press the new shortcut now…";
    }

    private void HotkeyBox_LostFocus(object sender, RoutedEventArgs e)
    {
        _capturingHotkey = false;
        HotkeyBox.ToolTip = "Click, then press a new shortcut";
        HotkeyBox.Text = _controller.Settings.HotkeyDisplay;
    }

    private void HotkeyBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_capturingHotkey)
            return;

        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.None)
            return;

        var mods = Keyboard.Modifiers;
        if (!_controller.TrySetHotkey(mods, key, out var error))
        {
            HotkeyBox.ToolTip = error ?? "Could not register hotkey.";
            return;
        }

        HotkeyBox.Text = _controller.Settings.HotkeyDisplay;
        HotkeyBox.ToolTip = "Click, then press a new shortcut";
    }

    private void BlankDelayBox_LostFocus(object sender, RoutedEventArgs e) => CommitBlankDelay();

    private void BlankDelayBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            CommitBlankDelay();
    }

    private void CommitBlankDelay()
    {
        if (double.TryParse(BlankDelayBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
            || double.TryParse(BlankDelayBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out seconds))
        {
            _controller.SetBlankDelaySeconds(seconds);
            BlankDelayBox.Text = _controller.Settings.BlankDelaySeconds.ToString("0.##", CultureInfo.InvariantCulture);
        }
        else
        {
            BlankDelayBox.Text = _controller.Settings.BlankDelaySeconds.ToString("0.##", CultureInfo.InvariantCulture);
        }
    }

    private void FadeMsBox_LostFocus(object sender, RoutedEventArgs e) => CommitFadeMs();

    private void FadeMsBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            CommitFadeMs();
    }

    private void CommitFadeMs()
    {
        if (int.TryParse(FadeMsBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms)
            || int.TryParse(FadeMsBox.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out ms))
        {
            _controller.SetFadeDurationMs(ms);
            FadeMsBox.Text = _controller.Settings.FadeDurationMs.ToString(CultureInfo.InvariantCulture);
        }
        else
        {
            FadeMsBox.Text = _controller.Settings.FadeDurationMs.ToString(CultureInfo.InvariantCulture);
        }
    }

    private void RefreshMonitors_Click(object sender, RoutedEventArgs e)
    {
        _controller.RefreshMonitors();
    }

    private void RestoreDefaults_Click(object sender, RoutedEventArgs e)
    {
        _controller.RestoreDefaults();
        RefreshFromController();
        MessageBox.Show(
            this,
            "Defaults restored.\nEnabled on, wake on window focus, per-monitor blank 100%, after 3s, fade 280ms, hotkey Ctrl+Alt+B.",
            "Blanker",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
