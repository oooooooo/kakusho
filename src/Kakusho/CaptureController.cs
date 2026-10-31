using System;
using System.Drawing;

namespace Kakusho;

public sealed class CaptureController
{
    private readonly AppSettings _settings;

    public CaptureController(AppSettings settings)
    {
        _settings = settings;
    }

    public void StartCapture(TimeSpan delay)
    {
        // Must run before any Kakusho window shows, otherwise this would report
        // Kakusho's own window instead of the app the user was looking at.
        string sourceAppTitle = ActiveWindowInfo.GetForegroundWindowTitleForFileName();

        var snapshotBounds = ScreenCapture.GetVirtualScreenBounds();
        var snapshotBitmap = ScreenCapture.CaptureRegion(snapshotBounds);

        // Shown non-modally: for a delayed capture the overlay stays up for the
        // whole wait (dimming everything outside the picked region, showing a
        // countdown, and becoming click-through), and a modal ShowDialog() doesn't
        // survive the user clicking into another top-level window during that time.
        var overlay = new SelectionOverlayWindow(snapshotBitmap, snapshotBounds, delay);
        overlay.SelectionCompleted += region =>
        {
            snapshotBitmap.Dispose();
            if (region is { } selectedRegion)
            {
                var bitmap = ScreenCapture.CaptureRegion(selectedRegion);
                var editor = new EditorWindow(bitmap, sourceAppTitle, _settings.SaveFolder);
                editor.Show();
            }
        };
        overlay.Show();
    }
}
