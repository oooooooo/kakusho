using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Drawing.Imaging;
using PixelFormat = System.Drawing.Imaging.PixelFormat;
using Pen = System.Drawing.Pen;
using Clipboard = System.Windows.Clipboard;
using DataObject = System.Windows.DataObject;
using DataFormats = System.Windows.DataFormats;

namespace Wketch;

public static class ImageUtils
{
    /// <summary>
    /// Converts to a BitmapSource stamped at 96 DPI regardless of the source bitmap's
    /// own resolution, so 1 WPF device-independent pixel always equals 1 bitmap pixel
    /// when displayed with Stretch="None".
    /// </summary>
    public static BitmapSource ToBitmapSource(Bitmap bitmap)
    {
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var source = BitmapSource.Create(
                bitmap.Width, bitmap.Height,
                96, 96,
                PixelFormats.Bgra32, null,
                data.Scan0, data.Stride * bitmap.Height, data.Stride);
            source.Freeze();
            return source;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    /// <summary>
    /// GDI+'s DrawRectangle straddles the passed rect's edges (extends thickness/2
    /// both outward and inward), while WPF's Rectangle shape insets its own stroke to
    /// stay entirely within its declared Width/Height. Insetting here by thickness/2
    /// makes the two conventions produce the same total footprint as the live
    /// selection/preview.
    /// </summary>
    public static void DrawRectangle(Bitmap bitmap, Rectangle area, System.Drawing.Color color, int thickness)
    {
        var bounds = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var clipped = Rectangle.Intersect(area, bounds);
        if (clipped.Width <= 0 || clipped.Height <= 0)
        {
            return;
        }

        int inset = thickness / 2;
        var strokeRect = new Rectangle(
            clipped.X + inset,
            clipped.Y + inset,
            Math.Max(0, clipped.Width - thickness),
            Math.Max(0, clipped.Height - thickness));

        using var g = Graphics.FromImage(bitmap);
        using var pen = new Pen(color, thickness);
        g.DrawRectangle(pen, strokeRect);
    }

    public static void DrawArrow(Bitmap bitmap, PointF start, PointF end, System.Drawing.Color color, int thickness, float headSize)
    {
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        using var pen = new Pen(color, thickness)
        {
            StartCap = System.Drawing.Drawing2D.LineCap.Round,
            EndCap = System.Drawing.Drawing2D.LineCap.Custom,
            CustomEndCap = new System.Drawing.Drawing2D.AdjustableArrowCap(headSize, headSize, true),
        };
        g.DrawLine(pen, start, end);
    }

    public static void ApplyMosaic(Bitmap bitmap, Rectangle area, int blockSize)
    {
        var bounds = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var clipped = Rectangle.Intersect(area, bounds);
        if (clipped.Width <= 0 || clipped.Height <= 0)
        {
            return;
        }

        var data = bitmap.LockBits(bounds, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            int stride = data.Stride;
            int byteCount = stride * bitmap.Height;
            var buffer = new byte[byteCount];
            Marshal.Copy(data.Scan0, buffer, 0, byteCount);

            for (int by = clipped.Top; by < clipped.Bottom; by += blockSize)
            {
                int blockHeight = Math.Min(blockSize, clipped.Bottom - by);
                for (int bx = clipped.Left; bx < clipped.Right; bx += blockSize)
                {
                    int blockWidth = Math.Min(blockSize, clipped.Right - bx);
                    AverageAndFillBlock(buffer, stride, bx, by, blockWidth, blockHeight);
                }
            }

            Marshal.Copy(buffer, 0, data.Scan0, byteCount);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    private static void AverageAndFillBlock(byte[] buffer, int stride, int x, int y, int width, int height)
    {
        long a = 0, r = 0, g = 0, b = 0;
        int count = width * height;

        for (int j = 0; j < height; j++)
        {
            int rowOffset = (y + j) * stride + x * 4;
            for (int i = 0; i < width; i++)
            {
                int o = rowOffset + i * 4;
                b += buffer[o];
                g += buffer[o + 1];
                r += buffer[o + 2];
                a += buffer[o + 3];
            }
        }

        byte avgB = (byte)(b / count);
        byte avgG = (byte)(g / count);
        byte avgR = (byte)(r / count);
        byte avgA = (byte)(a / count);

        for (int j = 0; j < height; j++)
        {
            int rowOffset = (y + j) * stride + x * 4;
            for (int i = 0; i < width; i++)
            {
                int o = rowOffset + i * 4;
                buffer[o] = avgB;
                buffer[o + 1] = avgG;
                buffer[o + 2] = avgR;
                buffer[o + 3] = avgA;
            }
        }
    }

    /// <summary>
    /// Encodes a rendered composite (the captured image plus any live annotation
    /// overlays) as PNG, via WPF's own encoder so it matches exactly what's on screen.
    /// </summary>
    public static byte[] EncodeAsPng(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    /// <summary>
    /// Puts both the "PNG" clipboard format (real PNG bytes, alpha preserved — used by
    /// apps that specifically look for it, e.g. browsers/Slack) and a standard
    /// CF_DIB/CF_BITMAP image (used by anything that only knows the classic bitmap
    /// formats, e.g. terminal apps like Claude Code) onto the clipboard.
    /// </summary>
    public static void SetClipboard(BitmapSource image)
    {
        var pngBytes = EncodeAsPng(image);

        var dataObject = new System.Windows.DataObject();
        dataObject.SetData("PNG", new MemoryStream(pngBytes), false);
        dataObject.SetData(System.Windows.DataFormats.Bitmap, image);
        Clipboard.SetDataObject(dataObject, true);
    }
}
