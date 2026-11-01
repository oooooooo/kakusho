using System;
using System.Drawing;
using System.Windows.Forms;

namespace Kakusho;

internal static class TrayIconFactory
{
    public static NotifyIcon Create(
        HotkeyCoordinator coordinator, Action onCaptureNow, Action onCaptureDelayed, Action onSettings, Action onExit)
    {
        var captureNowItem = new ToolStripMenuItem(CaptureNowLabel(coordinator), null, (_, _) => onCaptureNow());
        var captureDelayedItem = new ToolStripMenuItem(CaptureDelayedLabel(coordinator), null, (_, _) => onCaptureDelayed());

        var menu = new ContextMenuStrip();
        menu.Items.Add(captureNowItem);
        menu.Items.Add(captureDelayedItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Strings.SettingsMenuItem, null, (_, _) => onSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Strings.Exit, null, (_, _) => onExit());

        var icon = new NotifyIcon
        {
            Icon = CreateIcon(),
            Text = "Kakusho",
            Visible = true,
            ContextMenuStrip = menu,
        };
        icon.DoubleClick += (_, _) => onCaptureNow();

        // Refreshed on every open rather than when a settings window closes: the
        // settings window can also be opened from an editor, which knows nothing
        // about the tray, and its changes would otherwise leave stale labels here.
        menu.Opening += (_, _) =>
        {
            captureNowItem.Text = CaptureNowLabel(coordinator);
            captureDelayedItem.Text = CaptureDelayedLabel(coordinator);
        };

        return icon;
    }

    private static string CaptureNowLabel(HotkeyCoordinator c) => $"{Strings.CaptureNow} ({c.Settings.CaptureNow.ToDisplayString()})";

    private static string CaptureDelayedLabel(HotkeyCoordinator c) => $"{Strings.CaptureDelayed} ({c.Settings.CaptureDelayed.ToDisplayString()})";

    private static Icon CreateIcon()
    {
        // Reuse the icon already embedded in the exe via <ApplicationIcon> (see
        // Kakusho.csproj / icon.ico) instead of maintaining a second copy of it.
        string? exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
        Icon? icon = exePath is not null ? Icon.ExtractAssociatedIcon(exePath) : null;
        return icon ?? SystemIcons.Application;
    }
}
