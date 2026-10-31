using System;
using System.Drawing;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Drawing.Imaging;
using PixelFormat = System.Drawing.Imaging.PixelFormat;
using Clipboard = System.Windows.Clipboard;

namespace Kakusho;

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
    /// Puts the "PNG" clipboard format (real PNG bytes, alpha preserved — used by apps
    /// that specifically look for it, e.g. browsers/Slack), a standard CF_DIB/CF_BITMAP
    /// image (used by anything that only knows the classic bitmap formats), and — when
    /// <paramref name="filePath"/> is given and writable — a CF_HDROP file-drop entry
    /// onto the clipboard, after writing the image to disk at that path (creating the
    /// containing directory if needed). The file-drop entry is what lets apps that only
    /// accept a real file on paste (e.g. a terminal pasting an image as its file path,
    /// like Claude Code's CLI does) work the same way pasting a Win+Shift+S snip does.
    ///
    /// A failed save never blocks the clipboard: the image formats are what the user
    /// actually asked for by taking a capture, and losing them because a folder went
    /// missing looks exactly like the app doing nothing at all.
    /// </summary>
    public static void SetClipboard(BitmapSource image, string? filePath = null)
    {
        var pngBytes = EncodeAsPng(image);

        var dataObject = new System.Windows.DataObject();
        dataObject.SetData("PNG", new MemoryStream(pngBytes), false);
        dataObject.SetData(System.Windows.DataFormats.Bitmap, image);

        if (filePath is not null && TryWritePng(pngBytes, filePath))
        {
            var files = new System.Collections.Specialized.StringCollection();
            files.Add(filePath);
            dataObject.SetFileDropList(files);
        }

        Clipboard.SetDataObject(dataObject, true);
    }

    /// <summary>
    /// Writes <paramref name="pngBytes"/> to <paramref name="filePath"/>, creating the
    /// containing directory. Reports failure instead of throwing so callers can degrade
    /// rather than abort — the save folder is user-configured and can point at a
    /// detached drive, a deleted folder, or somewhere the process can't write.
    /// </summary>
    public static bool TryWritePng(byte[] pngBytes, string filePath)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            File.WriteAllBytes(filePath, pngBytes);
            return true;
        }
        catch (Exception ex) when (
            ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return false;
        }
    }
}
