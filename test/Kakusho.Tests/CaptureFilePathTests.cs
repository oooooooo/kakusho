using System.IO;

namespace Kakusho.Tests;

public class CaptureFilePathTests
{
    private static readonly DateTime Timestamp = new(2026, 8, 1, 16, 3, 4);

    [Fact]
    public void KeepsAnOrdinaryTitleIntact()
    {
        var path = CaptureFilePath.Build(@"D:\Downloads", "Kakusho - Google Chrome", Timestamp);

        Assert.Equal(@"D:\Downloads\Kakusho - Google Chrome_20260801_160304.png", path);
    }

    [Fact]
    public void FallsBackToAFixedNameWhenThereIsNoTitle()
    {
        var path = CaptureFilePath.Build(@"D:\Downloads", "   ", Timestamp);

        Assert.Equal(@"D:\Downloads\kakusho_20260801_160304.png", path);
    }

    [Fact]
    public void TruncatesLongTitlesSoTheResultStaysWritable()
    {
        // A browser/terminal title can easily run past 200 characters, and the old
        // "just concatenate it" path then produced something File.WriteAllBytes
        // rejects outright — which used to take the clipboard down with it.
        var path = CaptureFilePath.Build(@"D:\Downloads", new string('x', 400), Timestamp);

        Assert.True(path.Length <= CaptureFilePath.MaxPathLength, $"path was {path.Length} chars");
        Assert.EndsWith("_20260801_160304.png", path);
        Assert.Equal(@"D:\Downloads", Path.GetDirectoryName(path));
    }

    [Fact]
    public void KeepsTheTimestampEvenWhenTheFolderItselfEatsTheWholeBudget()
    {
        var folder = @"D:\" + new string('y', CaptureFilePath.MaxPathLength);

        var path = CaptureFilePath.Build(folder, "some window title", Timestamp);

        Assert.Equal(folder, Path.GetDirectoryName(path));
        Assert.EndsWith("_20260801_160304.png", Path.GetFileName(path));
    }

    [Fact]
    public void NeverTrailsTheNameWithSpaceOrDotWhichWindowsSilentlyStrips()
    {
        var path = CaptureFilePath.Build(@"D:\Downloads", new string('z', 300) + "   ", Timestamp);

        var name = Path.GetFileNameWithoutExtension(path);
        Assert.DoesNotContain("  _2026", name);
    }

    [Fact]
    public void AddsACounterWhenThePathIsAlreadyTaken()
    {
        var taken = new HashSet<string>
        {
            @"D:\Downloads\app_20260801_160304.png",
            @"D:\Downloads\app_20260801_160304_2.png",
        };

        var path = CaptureFilePath.Build(@"D:\Downloads", "app", Timestamp, taken.Contains);

        Assert.Equal(@"D:\Downloads\app_20260801_160304_3.png", path);
    }
}
