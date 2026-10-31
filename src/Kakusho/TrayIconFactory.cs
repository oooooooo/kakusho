using System;
using System.Drawing;
using System.Windows.Forms;

namespace Kakusho;

internal static class TrayIconFactory
{
    public static (NotifyIcon Icon, Action RefreshLabels) Create(
        HotkeyCoordinator coordinator, Action onCaptureNow, Action onCaptureDelayed, Action onSettings, Action onExit)
    {
        var captureNowItem = new ToolStripMenuItem(CaptureNowLabel(coordinator), null, (_, _) => onCaptureNow());
        var captureDelayedItem = new ToolStripMenuItem(CaptureDelayedLabel(coordinator), null, (_, _) => onCaptureDelayed());

        var menu = new ContextMenuStrip();
        menu.Items.Add(captureNowItem);
        menu.Items.Add(captureDelayedItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("設定...", null, (_, _) => onSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("終了", null, (_, _) => onExit());

        var icon = new NotifyIcon
        {
            Icon = CreateIcon(),
            Text = "Kakusho",
            Visible = true,
            ContextMenuStrip = menu,
        };
        icon.DoubleClick += (_, _) => onCaptureNow();

        void RefreshLabels()
        {
            captureNowItem.Text = CaptureNowLabel(coordinator);
            captureDelayedItem.Text = CaptureDelayedLabel(coordinator);
        }

        return (icon, RefreshLabels);
    }

    private static string CaptureNowLabel(HotkeyCoordinator c) => $"今すぐキャプチャ ({c.Settings.CaptureNow.ToDisplayString()})";

    private static string CaptureDelayedLabel(HotkeyCoordinator c) => $"5秒後にキャプチャ ({c.Settings.CaptureDelayed.ToDisplayString()})";

    private static Icon CreateIcon()
    {
        // Reuse the icon already embedded in the exe via <ApplicationIcon> (see
        // Kakusho.csproj / icon.ico) instead of maintaining a second copy of it.
        string? exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
        Icon? icon = exePath is not null ? Icon.ExtractAssociatedIcon(exePath) : null;
        return icon ?? SystemIcons.Application;
    }
}
