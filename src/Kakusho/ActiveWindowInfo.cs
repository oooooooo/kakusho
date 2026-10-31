using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Kakusho;

public static class ActiveWindowInfo
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);

    /// <summary>
    /// The title of whichever window is currently in the foreground, sanitized to be
    /// safe as a file name. Must be called before Kakusho shows any of its own windows,
    /// otherwise it will pick up Kakusho's own window instead of the app the user was
    /// actually looking at.
    /// </summary>
    public static string GetForegroundWindowTitleForFileName()
    {
        var handle = GetForegroundWindow();
        if (handle == IntPtr.Zero)
        {
            return "kakusho";
        }

        var buffer = new StringBuilder(256);
        GetWindowText(handle, buffer, buffer.Capacity);
        return Sanitize(buffer.ToString());
    }

    private static string Sanitize(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return "kakusho";
        }

        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(title.Where(c => !invalid.Contains(c)).ToArray()).Trim();
        return string.IsNullOrEmpty(cleaned) ? "kakusho" : cleaned;
    }
}
