using System.IO;
using System.Windows.Threading;

namespace Kakusho.Tests;

/// <summary>
/// Drives a real <see cref="EditorWindow"/> on an STA thread. Everything the user sees
/// after a capture hangs off its Loaded handler — the auto-saved PNG and the clipboard
/// contents both come from there — and nothing else in the suite covers that path.
/// </summary>
[Collection(SharedClipboard.Collection)]
public class EditorWindowAutoSaveTests
{
    [Fact]
    public void OpeningTheEditorAutoSavesThePngUnderTheConfiguredFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "kakusho-tests", Guid.NewGuid().ToString("N"));
        try
        {
            Sta.Run(() =>
            {
                var bitmap = new System.Drawing.Bitmap(40, 30);
                var window = new EditorWindow(bitmap, "sample", folder);
                window.ShowActivated = false;
                window.Show();
                // Loaded runs at DispatcherPriority.Loaded; queueing a no-op behind it
                // is what actually lets the auto-save handler run before we assert.
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                window.Close();
            });

            Assert.True(Directory.Exists(folder), $"expected the save folder to be created at {folder}");
            var saved = Directory.GetFiles(folder, "*.png");
            Assert.Single(saved);
            Assert.NotEmpty(File.ReadAllBytes(saved[0]));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public void AutoSavedPngHasTheCapturedImagesExactSize()
    {
        // The editor window is wider than a small capture (its toolbar alone is), and
        // the image sits in a ScrollViewer that stretches its content to the viewport;
        // the saved image must still be the capture's own size, not the window's.
        var folder = Path.Combine(Path.GetTempPath(), "kakusho-tests", Guid.NewGuid().ToString("N"));
        try
        {
            Sta.Run(() =>
            {
                var bitmap = new System.Drawing.Bitmap(40, 30);
                var window = new EditorWindow(bitmap, "sample", folder);
                window.ShowActivated = false;
                window.Show();
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                window.Close();
            });

            var saved = Directory.GetFiles(folder, "*.png");
            using var image = System.Drawing.Image.FromFile(Assert.Single(saved));
            Assert.Equal((40, 30), (image.Width, image.Height));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
