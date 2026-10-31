using System;
using Application = System.Windows.Application;
using StartupEventArgs = System.Windows.StartupEventArgs;
using ExitEventArgs = System.Windows.ExitEventArgs;
using DispatcherUnhandledExceptionEventArgs = System.Windows.Threading.DispatcherUnhandledExceptionEventArgs;
using NotifyIcon = System.Windows.Forms.NotifyIcon;
using ToolTipIcon = System.Windows.Forms.ToolTipIcon;

namespace Kakusho;

public partial class App : Application
{
    private HotkeyManager? _hotkeys;
    private NotifyIcon? _trayIcon;
    private CaptureController? _captureController;

    public HotkeyCoordinator? HotkeyCoordinator { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Keep running in the tray even when no capture/editor window is open.
        ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown;

        // A bug in one capture/editor/settings window shouldn't take down the
        // whole tray-resident app. Report it instead of leaving the exception
        // unhandled, which would otherwise crash the entire process.
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        var settings = AppSettings.Load();
        _captureController = new CaptureController(settings);

        _hotkeys = new HotkeyManager();
        HotkeyCoordinator = new HotkeyCoordinator(
            _hotkeys,
            settings,
            onCaptureNow: () => _captureController.StartCapture(TimeSpan.Zero),
            onCaptureDelayed: () => _captureController.StartCapture(TimeSpan.FromSeconds(5)));

        Action refreshTrayLabels = () => { };
        var trayResult = TrayIconFactory.Create(
            HotkeyCoordinator,
            onCaptureNow: () => _captureController.StartCapture(TimeSpan.Zero),
            onCaptureDelayed: () => _captureController.StartCapture(TimeSpan.FromSeconds(5)),
            onSettings: () =>
            {
                var window = new SettingsWindow(HotkeyCoordinator);
                window.Closed += (_, _) => refreshTrayLabels();
                window.Show();
            },
            onExit: Shutdown);
        _trayIcon = trayResult.Icon;
        refreshTrayLabels = trayResult.RefreshLabels;

        if (!HotkeyCoordinator.CaptureNowRegistered || !HotkeyCoordinator.CaptureDelayedRegistered)
        {
            _trayIcon.ShowBalloonTip(
                3000,
                "Kakusho",
                "一部のショートカットキーが他のアプリと競合したため登録できませんでした。トレイメニューの「設定」から変更できます。",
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

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        _trayIcon?.ShowBalloonTip(
            3000,
            "Kakusho",
            $"エラーが発生しましたが、アプリは動作を続けます: {e.Exception.Message}",
            ToolTipIcon.Error);
    }
}
