using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Kakusho.Tests;

/// <summary>
/// Windows has a single clipboard, shared by these tests and every running program.
/// </summary>
internal static class SharedClipboard
{
    /// <summary>
    /// Test classes that write to the clipboard join this collection, because xunit
    /// runs separate classes in parallel and they would overwrite each other's data.
    /// </summary>
    public const string Collection = "Clipboard";

    /// <summary>
    /// Repeats <paramref name="attempt"/> until it returns true, for up to 10 seconds.
    /// Clipboard watchers (e.g. msrdc.exe, WSLg's clipboard bridge) open the clipboard
    /// after every change. Usually that takes milliseconds, and reading during it returns
    /// no data; now and then it outlasts .NET's own retries, and the call throws.
    /// </summary>
    public static void RetryWhileBusy(Func<bool> attempt)
    {
        var elapsed = Stopwatch.StartNew();
        bool HasTimeLeft() => elapsed.Elapsed < TimeSpan.FromSeconds(10);
        while (true)
        {
            try
            {
                if (attempt() || !HasTimeLeft())
                {
                    return;
                }
            }
            catch (ExternalException) when (HasTimeLeft())
            {
            }

            Thread.Sleep(10);
        }
    }

    public static T? ReadWhenFree<T>(Func<T?> read) where T : class
    {
        T? data = null;
        RetryWhileBusy(() => (data = read()) is not null);
        return data;
    }

    /// <summary>
    /// Runs <paramref name="body"/> while another thread has the clipboard open, which
    /// blocks everyone else the same way another program using it does.
    /// </summary>
    public static void WhileHeldByAnother(Action body)
    {
        using var attempted = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var isHeld = false;
        var holder = new Thread(() =>
        {
            var owner = CreateHiddenWindow();
            isHeld = SpinWait.SpinUntil(() => OpenClipboard(owner.Handle), TimeSpan.FromSeconds(5));
            attempted.Set();
            release.Wait();
            if (isHeld)
            {
                CloseClipboard();
            }

            owner.DestroyHandle();
        });
        holder.Start();
        try
        {
            attempted.Wait();
            Assert.True(isHeld, "could not open the clipboard to hold it");
            body();
        }
        finally
        {
            release.Set();
            holder.Join();
        }
    }

    /// <summary>
    /// Runs <paramref name="copy"/> while another thread waits for the clipboard to
    /// change and reads the image at once, like clipboard watchers do.
    /// </summary>
    public static void WhileAnotherReadsTheNextChange(Action copy)
    {
        using var watching = new ManualResetEventSlim();
        var opened = false;
        var reader = new Thread(() =>
        {
            const uint deviceIndependentBitmap = 8; // CF_DIB
            var owner = CreateHiddenWindow();
            var before = GetClipboardSequenceNumber();
            watching.Set();
            var elapsed = Stopwatch.StartNew();
            // A busy loop, because SpinWait's pauses are long enough to miss the moment.
            while (!opened && elapsed.Elapsed < TimeSpan.FromSeconds(5))
            {
                opened = GetClipboardSequenceNumber() != before && OpenClipboard(owner.Handle);
            }

            if (opened)
            {
                GetClipboardData(deviceIndependentBitmap);
                CloseClipboard();
            }

            owner.DestroyHandle();
        });
        reader.Start();
        watching.Wait();
        try
        {
            copy();
        }
        finally
        {
            reader.Join();
        }

        Assert.True(opened, "the other thread never got to read the clipboard");
    }

    /// <summary>
    /// The clipboard has to be opened with a window: Windows lets two callers without
    /// one open it at the same time, so that wouldn't reliably block anyone.
    /// </summary>
    private static NativeWindow CreateHiddenWindow()
    {
        var messageOnlyParent = new IntPtr(-3); // HWND_MESSAGE
        var window = new NativeWindow();
        window.CreateHandle(new CreateParams { Parent = messageOnlyParent });
        return window;
    }

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    [DllImport("user32.dll")]
    private static extern IntPtr GetClipboardData(uint format);

    [DllImport("user32.dll")]
    private static extern bool OpenClipboard(IntPtr newOwner);

    [DllImport("user32.dll")]
    private static extern bool CloseClipboard();
}
