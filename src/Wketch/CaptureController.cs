using System;
using System.Drawing;
using System.Windows.Threading;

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

        var overlay = new SelectionOverlayWindow(snapshotBitmap, snapshotBounds);
        bool? result = overlay.ShowDialog();
        if (result != true || overlay.SelectedRegion is not { } selectedRegion)
        {
            return;
        }

        if (delay > TimeSpan.Zero)
        {
            var timer = new DispatcherTimer { Interval = delay };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                OpenEditorWithFreshCapture(selectedRegion, sourceAppTitle);
            };
            timer.Start();
        }
        else
        {
            OpenEditorWithFreshCapture(selectedRegion, sourceAppTitle);
        }
    }

    private static void OpenEditorWithFreshCapture(Rectangle region, string sourceAppTitle)
    {
        var bitmap = ScreenCapture.CaptureRegion(region);
        var editor = new EditorWindow(bitmap, sourceAppTitle);
        editor.Show();
    }
}
