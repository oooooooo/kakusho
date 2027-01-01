using System.IO;
using System.Windows;
using System.Windows.Threading;
using Button = System.Windows.Controls.Button;
using FormsClipboard = System.Windows.Forms.Clipboard;

namespace Kakusho.Tests;

[Collection(SharedClipboard.Collection)]
public class EditorWindowCopyErrorTests
{
    [Fact]
    public void CopyButtonCopiesTheImageAfterAnotherAppBlockedTheAutomaticCopy()
    {
        var folder = Path.Combine(Path.GetTempPath(), "kakusho-tests", Guid.NewGuid().ToString("N"));
        try
        {
            Sta.Run(() =>
            {
                var earlierCopy = ImageUtils.ToBitmapSource(new System.Drawing.Bitmap(1, 1));
                SharedClipboard.RetryWhileBusy(() => ImageUtils.SetClipboard(earlierCopy).Copied);
                var window = new EditorWindow(new System.Drawing.Bitmap(40, 30), "sample", folder);
                window.ShowActivated = false;
                try
                {
                    SharedClipboard.WhileHeldByAnother(() =>
                    {
                        window.Show();
                        // Let the Loaded handler, which makes the automatic copy, run first.
                        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    });

                    var bar = (UIElement)window.FindName("CopyErrorBar");
                    Assert.Equal(Visibility.Visible, bar.Visibility);
                    Assert.Single(Directory.GetFiles(folder, "*.png"));

                    var copyAgain = (Button)window.FindName("CopyAgainButton");
                    SharedClipboard.RetryWhileBusy(() =>
                    {
                        copyAgain.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        return bar.Visibility == Visibility.Collapsed;
                    });

                    Assert.Equal(Visibility.Collapsed, bar.Visibility);
                    using var image = SharedClipboard.ReadWhenFree(() => FormsClipboard.GetImage());
                    Assert.Equal((40, 30), (image?.Width, image?.Height));
                }
                finally
                {
                    window.Close();
                }
            });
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
