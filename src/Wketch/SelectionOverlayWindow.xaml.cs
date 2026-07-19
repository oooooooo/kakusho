using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;
using Rectangle = System.Drawing.Rectangle;
using Key = System.Windows.Input.Key;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;

namespace Wketch;

public partial class SelectionOverlayWindow : Window
{
    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_FRAMECHANGED = 0x0020;

    private readonly System.Drawing.Bitmap _snapshotBitmap;
    private readonly Rectangle _snapshotBounds;
    private readonly TimeSpan _delay;
    private Point _dragStart;
    private bool _isDragging;
    private DispatcherTimer? _countdownTimer;
    private bool _completed;

    public Rectangle? SelectedRegion { get; private set; }

    /// <summary>
    /// Fires once, with the picked region (or null if cancelled), right before the
    /// window closes itself. Shown non-modally (<see cref="Show"/>, not
    /// <see cref="ShowDialog"/>) specifically so click-through during the delayed
    /// countdown can't corrupt WPF's modal-dialog bookkeeping — setting
    /// DialogResult after the user had clicked into another top-level window (via
    /// click-through) threw InvalidOperationException and crashed the whole app.
    /// </summary>
    public event Action<Rectangle?>? SelectionCompleted;

    public SelectionOverlayWindow(System.Drawing.Bitmap snapshotBitmap, Rectangle snapshotBounds, TimeSpan delay = default)
    {
        InitializeComponent();
        _snapshotBitmap = snapshotBitmap;
        _snapshotBounds = snapshotBounds;
        _delay = delay;

        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;

        BackgroundImage.Source = ImageUtils.ToBitmapSource(snapshotBitmap);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _countdownTimer?.Stop();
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
            // Keep the dim/spotlight look frozen on the picked region (mouse events
            // stop updating it once _isDragging is false) and count down in place,
            // so the user can see exactly what's about to be captured and when.
            StartCountdown(rectDip, region, _delay);
        }
        else
        {
            Complete(region);
        }
    }

    private void StartCountdown(Rect selectionRect, Rectangle region, TimeSpan delay)
    {
        // Let clicks/hover pass through to whatever's underneath during the wait,
        // so the user can actually open the menu/tooltip/etc. they want captured
        // instead of being blocked by this full-screen overlay. Keyboard focus can
        // move away once the user clicks elsewhere, so Escape may stop reaching
        // this window after that point — there's no in-progress cancel once
        // click-through starts.
        EnableClickThrough();

        int secondsRemaining = Math.Max(1, (int)Math.Ceiling(delay.TotalSeconds));

        Canvas.SetLeft(CountdownBadge, selectionRect.X + (selectionRect.Width / 2) - (CountdownBadge.Width / 2));
        Canvas.SetTop(CountdownBadge, selectionRect.Y + (selectionRect.Height / 2) - (CountdownBadge.Height / 2));
        CountdownText.Text = secondsRemaining.ToString();
        CountdownBadge.Visibility = Visibility.Visible;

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
                CountdownText.Text = secondsRemaining.ToString();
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
        SelectedRegion = region;
        SelectionCompleted?.Invoke(region);
        Close();
    }

    private void EnableClickThrough()
    {
        // WS_EX_LAYERED isn't needed here (and can conflict with a window that
        // isn't otherwise using AllowsTransparency) — WS_EX_TRANSPARENT alone is
        // what makes Windows return HTTRANSPARENT for hit-tests, routing clicks to
        // whatever's underneath. SWP_FRAMECHANGED forces the changed extended
        // style to actually be picked up on a window that's already visible.
        var handle = new WindowInteropHelper(this).Handle;
        int style = GetWindowLong(handle, GWL_EXSTYLE);
        SetWindowLong(handle, GWL_EXSTYLE, style | WS_EX_TRANSPARENT);
        SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_FRAMECHANGED);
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
