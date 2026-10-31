using System;
using Application = System.Windows.Application;
using StartupEventArgs = System.Windows.StartupEventArgs;
using ExitEventArgs = System.Windows.ExitEventArgs;
using DispatcherUnhandledExceptionEventArgs = System.Windows.Threading.DispatcherUnhandledExceptionEventArgs;
using NotifyIcon = System.Windows.Forms.NotifyIcon;
using ToolTipIcon = System.Windows.Forms.ToolTipIcon;
using MessageBox = System.Windows.MessageBox;
using MessageBoxButton = System.Windows.MessageBoxButton;
using MessageBoxImage = System.Windows.MessageBoxImage;
using Mutex = System.Threading.Mutex;

namespace Kakusho;

public partial class App : Application
{
    private HotkeyManager? _hotkeys;
    private NotifyIcon? _trayIcon;
    private CaptureController? _captureController;

    // Per-session (the "Local\" namespace), so each signed-in user gets their own
    // instance. Held in a field for the app's lifetime: a mutex that gets garbage
    // collected is released, and the next launch would no longer see it.
    private const string SingleInstanceMutexName = @"Local\Kakusho-SingleInstance-aa70d83a-e505-408d-961b-d6839cca425c";
    private Mutex? _singleInstanceMutex;

    public HotkeyCoordinator? HotkeyCoordinator { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // A second instance can't register the global hotkeys the first one already
        // owns, so it would only add a second, confusingly inert tray icon whose
        // settings changes never take effect.
        _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            MessageBox.Show(
                "Kakusho はすでに起動しています。タスクトレイのアイコンから操作してください。",
                "Kakusho",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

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
        if (_singleInstanceMutex is not null)
        {
            _singleInstanceMutex.ReleaseMutex();
            _singleInstanceMutex.Dispose();
        }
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
