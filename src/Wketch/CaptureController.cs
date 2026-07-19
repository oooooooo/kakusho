using System;
using System.Drawing;

namespace Wketch;

public sealed class CaptureController
{
    public void StartCapture(TimeSpan delay)
    {
        // Must run before any Wketch window shows, otherwise this would report
        // Wketch's own window instead of the app the user was looking at.
        string sourceAppTitle = ActiveWindowInfo.GetForegroundWindowTitleForFileName();

        var snapshotBounds = ScreenCapture.GetVirtualScreenBounds();
        using var snapshotBitmap = ScreenCapture.CaptureRegion(snapshotBounds);

        // For a delayed capture, the overlay itself stays up for the whole wait —
        // dimming everything outside the picked region and showing a countdown —
        // so by the time ShowDialog() returns, the delay has already elapsed.
        var overlay = new SelectionOverlayWindow(snapshotBitmap, snapshotBounds, delay);
        bool? result = overlay.ShowDialog();
        if (result != true || overlay.SelectedRegion is not { } selectedRegion)
        {
            return;
        }

        var bitmap = ScreenCapture.CaptureRegion(selectedRegion);
        var editor = new EditorWindow(bitmap, sourceAppTitle);
        editor.Show();
    }
}
