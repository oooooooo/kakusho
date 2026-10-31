using System.Runtime.ExceptionServices;

namespace Kakusho.Tests;

/// <summary>
/// Runs a body on a dedicated STA thread. OLE clipboard APIs (which
/// <see cref="Kakusho.ImageUtils.SetClipboard"/> ultimately calls) only work from an
/// STA apartment, and this project has no xunit STA harness, so tests that genuinely
/// need one spin their own thread through here instead.
/// </summary>
internal static class Sta
{
    public static void Run(Action body)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                body();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }
}
