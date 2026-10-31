using Kakusho;

namespace Kakusho.Tests;

public class CaptureCompletionSequencerTests
{
    [Fact]
    public void HidesBeforeNotifyingAndNotifiesBeforeClosing()
    {
        var calls = new List<string>();
        var sequencer = new CaptureCompletionSequencer((action, _) =>
        {
            calls.Add("scheduled");
            action();
        });

        sequencer.Run(
            hide: () => calls.Add("hide"),
            notify: (int region) => calls.Add($"notify:{region}"),
            value: 42,
            close: () => calls.Add("close"));

        Assert.Equal(new[] { "hide", "scheduled", "notify:42", "close" }, calls);
    }

    [Fact]
    public void RequestsANonZeroRepaintDelayByDefault()
    {
        TimeSpan? capturedDelay = null;
        var sequencer = new CaptureCompletionSequencer((_, delay) => capturedDelay = delay);

        sequencer.Run(hide: () => { }, notify: (int _) => { }, value: 0, close: () => { });

        Assert.True(capturedDelay > TimeSpan.Zero);
    }

    [Fact]
    public void DoesNotNotifyOrCloseUntilTheScheduledActionRuns()
    {
        var notified = false;
        var closed = false;
        var sequencer = new CaptureCompletionSequencer((_, _) => { });

        sequencer.Run(
            hide: () => { },
            notify: (int _) => notified = true,
            value: 0,
            close: () => closed = true);

        Assert.False(notified);
        Assert.False(closed);
    }

    [Fact]
    public void StillClosesWhenTheNotifyHandlerThrows()
    {
        var closed = false;
        var sequencer = new CaptureCompletionSequencer((action, _) => action());

        Assert.Throws<InvalidOperationException>(() => sequencer.Run(
            hide: () => { },
            notify: (int _) => throw new InvalidOperationException(),
            value: 0,
            close: () => closed = true));

        Assert.True(closed);
    }
}
