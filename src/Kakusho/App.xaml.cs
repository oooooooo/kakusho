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
using EventWaitHandle = System.Threading.EventWaitHandle;
using EventResetMode = System.Threading.EventResetMode;
using RegisteredWaitHandle = System.Threading.RegisteredWaitHandle;
using ThreadPool = System.Threading.ThreadPool;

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

    // Signalled by the installer and uninstaller (packaging/Kakusho.iss) to ask
    // the running instance to exit cleanly before they replace or delete its
    // files. A tray app has no visible window, so Restart Manager can't be
    // relied on to close it; the installer falls back to killing the process
    // only if this doesn't work within a few seconds. Keep the name in sync with
    // ExitEventName in Kakusho.iss.
    private const string ExitEventName = @"Local\Kakusho-Exit-aa70d83a-e505-408d-961b-d6839cca425c";
    private EventWaitHandle? _exitEvent;
    private RegisteredWaitHandle? _exitWait;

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
                Strings.AlreadyRunning,
                "Kakusho",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        // Keep running in the tray even when no capture/editor window is open.
        ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown;

        _exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName);
        _exitWait = ThreadPool.RegisterWaitForSingleObject(
            _exitEvent,
            (_, _) => Dispatcher.BeginInvoke(() => Shutdown()),
            state: null,
            millisecondsTimeOutInterval: -1,
            executeOnlyOnce: true);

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

        _trayIcon = TrayIconFactory.Create(
            HotkeyCoordinator,
            onCaptureNow: () => _captureController.StartCapture(TimeSpan.Zero),
            onCaptureDelayed: () => _captureController.StartCapture(TimeSpan.FromSeconds(5)),
            onSettings: () => new SettingsWindow(HotkeyCoordinator).Show(),
            onExit: Shutdown);

        if (!HotkeyCoordinator.CaptureNowRegistered || !HotkeyCoordinator.CaptureDelayedRegistered)
        {
            _trayIcon.ShowBalloonTip(
                3000,
                "Kakusho",
                Strings.HotkeyConflictAtStartup,
                ToolTipIcon.Warning);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _exitWait?.Unregister(null);
        _exitEvent?.Dispose();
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
            Strings.UnhandledError(e.Exception.Message),
            ToolTipIcon.Error);
    }
}
