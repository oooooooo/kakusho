using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Drawing.Imaging;
using PixelFormat = System.Drawing.Imaging.PixelFormat;
using Clipboard = System.Windows.Clipboard;

namespace Kakusho;

/// <summary>
/// <paramref name="Copied"/> is false when another program kept the clipboard open.
/// <paramref name="SaveError"/> is null when the file was written or none was requested.
/// </summary>
public readonly record struct ClipboardResult(bool Copied, string? SaveError);

public static class ImageUtils
{
    private const int ClipboardCantOpen = unchecked((int)0x800401D0); // CLIPBRD_E_CANT_OPEN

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
    /// missing looks exactly like the app doing nothing at all. The save error is
    /// returned instead, so the caller can tell the user the file on disk is now stale.
    ///
    /// Another program can have the clipboard open. If it's still open after about a
    /// second of retries, the result says so, so the caller can offer to copy again.
    /// </summary>
    public static ClipboardResult SetClipboard(BitmapSource image, string? filePath = null)
    {
        var pngBytes = EncodeAsPng(image);

        var dataObject = new System.Windows.DataObject();
        dataObject.SetData("PNG", new MemoryStream(pngBytes), false);
        dataObject.SetData(System.Windows.DataFormats.Bitmap, image);

        string? saveError = null;
        if (filePath is not null)
        {
            if (TryWritePng(pngBytes, filePath, out saveError))
            {
                var files = new System.Collections.Specialized.StringCollection();
                files.Add(filePath);
                dataObject.SetFileDropList(files);
            }
        }

        return new ClipboardResult(TryCopy(dataObject), saveError);
    }

    /// <summary>
    /// Not <c>SetDataObject(dataObject, copy: true)</c>: that first offers the data, then
    /// stores it on the clipboard, retrying with Thread.Sleep. A program that reads the
    /// image in between, as clipboard watchers do, keeps the clipboard open until
    /// this thread hands over the data, which a sleeping thread never does, so both wait
    /// until the retries run out. Join waits too, but lets such requests through.
    /// </summary>
    private static bool TryCopy(System.Windows.DataObject dataObject)
    {
        try
        {
            Clipboard.SetDataObject(dataObject, copy: false);
        }
        catch (COMException ex) when (ex.HResult == ClipboardCantOpen)
        {
            return false;
        }

        var elapsed = Stopwatch.StartNew();
        while (true)
        {
            var result = OleFlushClipboard();
            if (result != ClipboardCantOpen)
            {
                Marshal.ThrowExceptionForHR(result);
                return true;
            }

            if (elapsed.Elapsed > TimeSpan.FromSeconds(1))
            {
                return false;
            }

            Thread.CurrentThread.Join(millisecondsTimeout: 10);
        }
    }

    [DllImport("ole32.dll")]
    private static extern int OleFlushClipboard();

    /// <summary>
    /// Writes <paramref name="pngBytes"/> to <paramref name="filePath"/>, creating the
    /// containing directory. Reports failure instead of throwing so callers can degrade
    /// rather than abort — the save folder is user-configured and can point at a
    /// detached drive, a deleted folder, a full disk, or somewhere the process
    /// can't write (e.g. Documents under Controlled Folder Access).
    ///
    /// Writes to a temporary file next to the target and then moves it into place,
    /// so a write that fails halfway leaves the previous version intact instead of
    /// a truncated PNG.
    /// </summary>
    public static bool TryWritePng(byte[] pngBytes, string filePath, out string? error)
    {
        var tempPath = filePath + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            File.WriteAllBytes(tempPath, pngBytes);
            File.Move(tempPath, filePath, overwrite: true);
            error = null;
            return true;
        }
        catch (Exception ex) when (
            ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            try
            {
                File.Delete(tempPath);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                // Best effort: the original failure is what the user needs to hear about.
            }

            error = ex.Message;
            return false;
        }
    }
}
