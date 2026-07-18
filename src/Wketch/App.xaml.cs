using System;
using Application = System.Windows.Application;
using StartupEventArgs = System.Windows.StartupEventArgs;
using ExitEventArgs = System.Windows.ExitEventArgs;
using NotifyIcon = System.Windows.Forms.NotifyIcon;
using ToolTipIcon = System.Windows.Forms.ToolTipIcon;

namespace Wketch;

public partial class App : Application
{
    private HotkeyManager? _hotkeys;
    private NotifyIcon? _trayIcon;
    private CaptureController? _captureController;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Keep running in the tray even when no capture/editor window is open.
        ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown;

        _captureController = new CaptureController();

        _hotkeys = new HotkeyManager();
        bool captureNowRegistered = _hotkeys.Register(
            HotkeyManager.Modifiers.Control | HotkeyManager.Modifiers.Shift,
            VirtualKeys.S,
            () => _captureController.StartCapture(TimeSpan.Zero));
        bool captureDelayedRegistered = _hotkeys.Register(
            HotkeyManager.Modifiers.Control | HotkeyManager.Modifiers.Shift,
            VirtualKeys.D,
            () => _captureController.StartCapture(TimeSpan.FromSeconds(5)));

        _trayIcon = TrayIconFactory.Create(
            onCaptureNow: () => _captureController.StartCapture(TimeSpan.Zero),
            onCaptureDelayed: () => _captureController.StartCapture(TimeSpan.FromSeconds(5)),
            onExit: Shutdown);

        if (!captureNowRegistered || !captureDelayedRegistered)
        {
            _trayIcon.ShowBalloonTip(
                3000,
                "Wketch",
                "一部のショートカットキーが他のアプリと競合したため登録できませんでした。トレイメニューから操作してください。",
                ToolTipIcon.Warning);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkeys?.Dispose();
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }

        base.OnExit(e);
    }
}
