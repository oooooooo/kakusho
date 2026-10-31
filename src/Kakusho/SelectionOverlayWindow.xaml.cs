using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;
using Rectangle = System.Drawing.Rectangle;
using Key = System.Windows.Input.Key;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;

namespace Kakusho;

public partial class SelectionOverlayWindow : Window
{
    private readonly System.Drawing.Bitmap _snapshotBitmap;
    private readonly Rectangle _snapshotBounds;
    private readonly TimeSpan _delay;
    private Point _dragStart;
    private bool _isDragging;
    private DispatcherTimer? _countdownTimer;
    private CountdownWindow? _countdownWindow;
    private bool _completed;
    private readonly CaptureCompletionSequencer _completionSequencer;

    public Rectangle? SelectedRegion { get; private set; }

    /// <summary>
    /// Fires once, with the picked region (or null if cancelled), right before the
    /// window closes itself. Shown non-modally (<see cref="Show"/>, not
    /// <see cref="ShowDialog"/>) — setting DialogResult after focus had moved to
    /// another top-level window during the countdown threw InvalidOperationException
    /// and crashed the whole app.
    /// </summary>
    public event Action<Rectangle?>? SelectionCompleted;

    public SelectionOverlayWindow(System.Drawing.Bitmap snapshotBitmap, Rectangle snapshotBounds, TimeSpan delay = default)
    {
        InitializeComponent();
        _snapshotBitmap = snapshotBitmap;
        _snapshotBounds = snapshotBounds;
        _delay = delay;
        _completionSequencer = new CaptureCompletionSequencer(ScheduleAfterDelay);

        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;

        BackgroundImage.Source = ImageUtils.ToBitmapSource(snapshotBitmap);
    }

    /// <summary>
    /// Closing by any route other than <see cref="Complete"/> (e.g. Alt+F4) still has
    /// to report a cancellation, or the caller never releases the full-screen
    /// snapshot and never accepts another capture.
    /// </summary>
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        if (_completed)
        {
            return;
        }

        _completed = true;
        _countdownTimer?.Stop();
        _countdownWindow?.Close();
        SelectionCompleted?.Invoke(null);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Complete(null);
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(RootGrid);
        _isDragging = true;
        SelectionBorder.Visibility = Visibility.Visible;
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!_isDragging)
        {
            return;
        }

        UpdateSelectionVisual(NormalizedRect(_dragStart, e.GetPosition(RootGrid)));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!_isDragging)
        {
            return;
        }

        _isDragging = false;
        ReleaseMouseCapture();

        var rectDip = NormalizedRect(_dragStart, e.GetPosition(RootGrid));
        if (rectDip.Width < 4 || rectDip.Height < 4)
        {
            Complete(null);
            return;
        }

        double scaleX = _snapshotBitmap.Width / ActualWidth;
        double scaleY = _snapshotBitmap.Height / ActualHeight;

        int px = (int)Math.Round(rectDip.X * scaleX);
        int py = (int)Math.Round(rectDip.Y * scaleY);
        int pw = (int)Math.Round(rectDip.Width * scaleX);
        int ph = (int)Math.Round(rectDip.Height * scaleY);

        var region = new Rectangle(_snapshotBounds.X + px, _snapshotBounds.Y + py, pw, ph);

        if (_delay > TimeSpan.Zero)
        {
            StartCountdown(rectDip, region, _delay);
        }
        else
        {
            Complete(region);
        }
    }

    /// <summary>
    /// Hides this full-screen dim/spotlight overlay entirely and replaces it with a
    /// small, click-through countdown badge over the picked region's center.
    /// Making this window merely click-through (WS_EX_TRANSPARENT) wasn't enough:
    /// it stayed topmost, so a popup the target app opened (e.g. a Chrome dropdown)
    /// could still end up rendered behind it — Z-order and hit-testing are separate
    /// concerns. Hiding it outright means the app being captured behaves exactly as
    /// if Kakusho weren't there, at the cost of no longer dimming the surroundings
    /// during this phase.
    /// </summary>
    private void StartCountdown(Rect selectionRect, Rectangle region, TimeSpan delay)
    {
        Hide();

        var center = new Point(
            Left + selectionRect.X + (selectionRect.Width / 2),
            Top + selectionRect.Y + (selectionRect.Height / 2));

        int secondsRemaining = Math.Max(1, (int)Math.Ceiling(delay.TotalSeconds));
        _countdownWindow = new CountdownWindow(center);
        _countdownWindow.UpdateCount(secondsRemaining);
        _countdownWindow.Show();

        _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _countdownTimer.Tick += (_, _) =>
        {
            secondsRemaining--;
            if (secondsRemaining <= 0)
            {
                _countdownTimer!.Stop();
                Complete(region);
            }
            else
            {
                _countdownWindow?.UpdateCount(secondsRemaining);
            }
        };
        _countdownTimer.Start();
    }

    private void Complete(Rectangle? region)
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        _countdownTimer?.Stop();
        _countdownWindow?.Close();
        SelectedRegion = region;

        // Hide (removing the selection border/dim from the screen) and wait for a
        // real repaint before notifying — otherwise CaptureController's capture,
        // which runs synchronously from the SelectionCompleted handler, can grab
        // the screen before the compositor has actually redrawn without this
        // window, baking the dashed selection border into the captured image.
        _completionSequencer.Run(Hide, r => SelectionCompleted?.Invoke(r), region, Close);
    }

    private void ScheduleAfterDelay(Action action, TimeSpan delay)
    {
        var timer = new DispatcherTimer(DispatcherPriority.Render, Dispatcher) { Interval = delay };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            action();
        };
        timer.Start();
    }

    private void UpdateSelectionVisual(Rect rect)
    {
        Canvas.SetLeft(SelectionBorder, rect.X);
        Canvas.SetTop(SelectionBorder, rect.Y);
        SelectionBorder.Width = rect.Width;
        SelectionBorder.Height = rect.Height;

        var full = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
        var hole = new RectangleGeometry(rect);
        DimOverlay.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, full, hole);
    }

    private static Rect NormalizedRect(Point a, Point b)
    {
        double x = Math.Min(a.X, b.X);
        double y = Math.Min(a.Y, b.Y);
        double w = Math.Abs(a.X - b.X);
        double h = Math.Abs(a.Y - b.Y);
        return new Rect(x, y, w, h);
    }
}
