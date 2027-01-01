using System.Diagnostics;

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
    /// Clipboard watchers (e.g. msrdc.exe, WSLg's clipboard bridge) open the clipboard
    /// for a few milliseconds after every change. Reading during that time returns no
    /// data instead of throwing, so a single read can't tell "busy" from "missing".
    /// </summary>
    public static T? ReadWhenFree<T>(Func<T?> read) where T : class
    {
        var elapsed = Stopwatch.StartNew();
        while (true)
        {
            var data = read();
            if (data is not null || elapsed.Elapsed > TimeSpan.FromSeconds(2))
            {
                return data;
            }

            Thread.Sleep(10);
        }
    }
}
