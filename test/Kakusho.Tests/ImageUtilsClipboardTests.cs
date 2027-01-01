using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WpfClipboard = System.Windows.Clipboard;
using FormsClipboard = System.Windows.Forms.Clipboard;

namespace Kakusho.Tests;

/// <summary>
/// Exercises the real OLE clipboard, so these tests replace whatever the user currently
/// has copied. That's the price of covering the one thing that actually matters here:
/// whether an outside app can read back the image Kakusho just put on the clipboard.
/// </summary>
[Collection(SharedClipboard.Collection)]
public class ImageUtilsClipboardTests
{
    /// <summary>
    /// Mirrors what <c>EditorWindow.RenderComposite</c> hands to SetClipboard: a
    /// <see cref="RenderTargetBitmap"/>-shaped Pbgra32 image, not a plain opaque bitmap.
    /// </summary>
    private static BitmapSource MakeComposite(int width = 16, int height = 16)
    {
        var stride = width * 4;
        var pixels = new byte[stride * height];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = 0x20;     // B
            pixels[i + 1] = 0x40; // G
            pixels[i + 2] = 0x80; // R
            pixels[i + 3] = 0xFF; // A
        }

        var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
        source.Freeze();
        return source;
    }

    private static void Copy(string? filePath) =>
        SharedClipboard.RetryWhileBusy(() => ImageUtils.SetClipboard(MakeComposite(), filePath).Copied);

    private static string TempPngPath() =>
        Path.Combine(Path.GetTempPath(), "kakusho-tests", $"{Guid.NewGuid():N}.png");

    [Fact]
    public void SetClipboard_WritesThePngToTheGivenPath()
    {
        var path = TempPngPath();
        try
        {
            Sta.Run(() => Copy(path));

            Assert.True(File.Exists(path), $"expected the auto-save file at {path}");
            Assert.NotEmpty(File.ReadAllBytes(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SetClipboard_LeavesAnImageAWinFormsClientCanRead()
    {
        // This is exactly the read path a terminal-side helper uses to pull a pasted
        // screenshot off the Windows clipboard (PowerShell's `Get-Clipboard -Format
        // Image` is [System.Windows.Forms.Clipboard]::GetImage()). If this comes back
        // null, pasting a Kakusho capture into such an app silently does nothing.
        object? image = null;
        Sta.Run(() =>
        {
            Copy(filePath: null);
            image = SharedClipboard.ReadWhenFree(() => FormsClipboard.GetImage());
        });

        Assert.NotNull(image);
    }

    [Fact]
    public void SetClipboard_SucceedsWhenAnotherAppReadsTheImageRightAway()
    {
        var result = default(ClipboardResult);
        Sta.Run(() => SharedClipboard.WhileAnotherReadsTheNextChange(
            () => result = ImageUtils.SetClipboard(MakeComposite())));

        Assert.True(result.Copied);
    }

    [Fact]
    public void SetClipboard_LeavesTheRawPngFormatForAppsThatWantAlpha()
    {
        var present = false;
        Sta.Run(() =>
        {
            Copy(filePath: null);
            SharedClipboard.RetryWhileBusy(() => present = WpfClipboard.GetDataObject()?.GetDataPresent("PNG") == true);
        });

        Assert.True(present);
    }

    /// <summary>
    /// A path whose parent is an existing *file*, so creating the directory under it
    /// fails the same way a full disk, a detached drive or an over-long name would.
    /// </summary>
    private static string UnwritablePath()
    {
        var blocker = Path.Combine(Path.GetTempPath(), $"kakusho-blocker-{Guid.NewGuid():N}");
        File.WriteAllText(blocker, "not a directory");
        return Path.Combine(blocker, "capture.png");
    }

    [Fact]
    public void SetClipboard_StillPutsTheImageOnTheClipboardWhenTheFileCannotBeSaved()
    {
        // The clipboard is the whole point of a capture; the auto-saved file is a
        // convenience. Letting a failed save throw before Clipboard.SetDataObject left
        // the user with an empty clipboard and no idea why nothing pasted.
        var path = UnwritablePath();
        object? image = null;
        try
        {
            Sta.Run(() =>
            {
                Copy(path);
                image = SharedClipboard.ReadWhenFree(() => FormsClipboard.GetImage());
            });

            Assert.NotNull(image);
        }
        finally
        {
            File.Delete(Path.GetDirectoryName(path)!);
        }
    }

    [Fact]
    public void SetClipboard_OffersNoFileDropWhenTheFileCouldNotBeSaved()
    {
        // A drop entry pointing at a file that was never written is worse than none:
        // the receiving app would paste a broken path.
        var path = UnwritablePath();
        var hasDrop = true;
        try
        {
            Sta.Run(() =>
            {
                Copy(path);
                SharedClipboard.RetryWhileBusy(() =>
                {
                    hasDrop = WpfClipboard.ContainsFileDropList();
                    return true;
                });
            });

            Assert.False(hasDrop);
        }
        finally
        {
            File.Delete(Path.GetDirectoryName(path)!);
        }
    }

    [Fact]
    public void SetClipboard_LeavesAFileDropPointingAtTheSavedFile()
    {
        var path = TempPngPath();
        string[]? dropped = null;
        try
        {
            Sta.Run(() =>
            {
                Copy(path);
                dropped = SharedClipboard.ReadWhenFree(() =>
                    WpfClipboard.GetFileDropList() is { Count: > 0 } files ? files.Cast<string>().ToArray() : null);
            });

            Assert.NotNull(dropped);
            Assert.Contains(path, dropped!);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
