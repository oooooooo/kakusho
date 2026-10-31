using System;
using System.Drawing;

namespace Kakusho;

public sealed class CaptureController
{
    private readonly AppSettings _settings;

    // One capture at a time: a second hotkey press while the overlay or the
    // countdown is up would snapshot this capture's own dimmed overlay and stack
    // a second full-screen overlay on top of it.
    private bool _inProgress;

    public CaptureController(AppSettings settings)
    {
        _settings = settings;
    }

    public void StartCapture(TimeSpan delay)
    {
        if (_inProgress)
        {
            return;
        }

        // Must run before any Kakusho window shows, otherwise this would report
        // Kakusho's own window instead of the app the user was looking at.
        string sourceAppTitle = ActiveWindowInfo.GetForegroundWindowTitleForFileName();

        var snapshotBounds = ScreenCapture.GetVirtualScreenBounds();
        var snapshotBitmap = ScreenCapture.CaptureRegion(snapshotBounds);
        _inProgress = true;

        // Shown non-modally: for a delayed capture the overlay stays up for the
        // whole wait (dimming everything outside the picked region, showing a
        // countdown, and becoming click-through), and a modal ShowDialog() doesn't
        // survive the user clicking into another top-level window during that time.
        var overlay = new SelectionOverlayWindow(snapshotBitmap, snapshotBounds, delay);
        overlay.SelectionCompleted += region =>
        {
            try
            {
                snapshotBitmap.Dispose();
                if (region is { } selectedRegion)
                {
                    var bitmap = ScreenCapture.CaptureRegion(selectedRegion);
                    var editor = new EditorWindow(bitmap, sourceAppTitle, _settings.SaveFolder);
                    editor.Show();
                }
            }
            finally
            {
                // A failure here would otherwise leave every later hotkey press ignored.
                _inProgress = false;
            }
        };

        try
        {
            overlay.Show();
        }
        catch
        {
            _inProgress = false;
            snapshotBitmap.Dispose();
            throw;
        }
    }
}
