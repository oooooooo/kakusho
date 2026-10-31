using System;

namespace Kakusho;

/// <summary>
/// Orchestrates "hide the overlay, wait for a real repaint, then notify" so a
/// screen capture taken right after selection completes never picks up the
/// overlay's own last-rendered frame (e.g. the dashed selection border).
/// Closing a WPF window removes it from the screen eventually, but the actual
/// desktop-compositor repaint happens asynchronously — a capture taken
/// immediately after <c>Close()</c> can still see the old, composited frame.
/// Extracted as WPF-free logic (no dependency on Window/Dispatcher types) so
/// the hide-before-notify ordering is unit-testable without a live window.
/// </summary>
public sealed class CaptureCompletionSequencer
{
    private readonly Action<Action, TimeSpan> _scheduleAfterDelay;
    private readonly TimeSpan _repaintDelay;

    public CaptureCompletionSequencer(Action<Action, TimeSpan> scheduleAfterDelay, TimeSpan? repaintDelay = null)
    {
        _scheduleAfterDelay = scheduleAfterDelay;
        _repaintDelay = repaintDelay ?? TimeSpan.FromMilliseconds(150);
    }

    public void Run<T>(Action hide, Action<T> notify, T value, Action close)
    {
        hide();
        _scheduleAfterDelay(() =>
        {
            try
            {
                notify(value);
            }
            finally
            {
                // A throwing handler must not leave the hidden overlay alive forever.
                close();
            }
        }, _repaintDelay);
    }
}
