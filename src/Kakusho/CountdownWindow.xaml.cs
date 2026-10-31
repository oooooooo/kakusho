using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Point = System.Windows.Point;

namespace Kakusho;

/// <summary>
/// A small, click-through, always-on-top badge showing the delayed-capture
/// countdown. Deliberately NOT the full-screen dim/spotlight overlay: keeping
/// that one topmost during the countdown left it sitting in front of whatever
/// the user needed to interact with (e.g. a Chrome dropdown could still render
/// behind it even with click-through enabled, since Z-order and hit-testing
/// are separate concerns). This badge is small enough that it doesn't get in
/// the way of the app being captured.
/// </summary>
public partial class CountdownWindow : Window
{
    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;

    public CountdownWindow(Point centerScreenPosition)
    {
        InitializeComponent();
        Left = centerScreenPosition.X - (Width / 2);
        Top = centerScreenPosition.Y - (Height / 2);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        var handle = new WindowInteropHelper(this).Handle;
        int style = GetWindowLong(handle, GWL_EXSTYLE);
        SetWindowLong(handle, GWL_EXSTYLE, style | WS_EX_TRANSPARENT);
    }

    public void UpdateCount(int secondsRemaining) => CountdownText.Text = secondsRemaining.ToString();
}
