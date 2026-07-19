using System;
using System.Drawing;
using System.Windows.Forms;

namespace Wketch;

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
            Text = "Wketch",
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
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            using var brush = new SolidBrush(Color.FromArgb(255, 220, 50, 50));
            g.FillEllipse(brush, 2, 2, 28, 28);
            using var pen = new Pen(Color.White, 2);
            g.DrawEllipse(pen, 8, 8, 16, 16);
        }

        return Icon.FromHandle(bitmap.GetHicon());
    }
}
