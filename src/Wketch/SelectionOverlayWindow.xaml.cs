using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
    private readonly System.Drawing.Bitmap _snapshotBitmap;
    private readonly Rectangle _snapshotBounds;
    private Point _dragStart;
    private bool _isDragging;

    public Rectangle? SelectedRegion { get; private set; }

    public SelectionOverlayWindow(System.Drawing.Bitmap snapshotBitmap, Rectangle snapshotBounds)
    {
        InitializeComponent();
        _snapshotBitmap = snapshotBitmap;
        _snapshotBounds = snapshotBounds;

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
            SelectedRegion = null;
            DialogResult = false;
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
            SelectedRegion = null;
            DialogResult = false;
            return;
        }

        double scaleX = _snapshotBitmap.Width / ActualWidth;
        double scaleY = _snapshotBitmap.Height / ActualHeight;

        int px = (int)Math.Round(rectDip.X * scaleX);
        int py = (int)Math.Round(rectDip.Y * scaleY);
        int pw = (int)Math.Round(rectDip.Width * scaleX);
        int ph = (int)Math.Round(rectDip.Height * scaleY);

        SelectedRegion = new Rectangle(_snapshotBounds.X + px, _snapshotBounds.Y + py, pw, ph);
        DialogResult = true;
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
