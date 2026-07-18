using System;
using System.Drawing;
using System.Windows.Forms;

namespace Wketch;

internal static class TrayIconFactory
{
    public static NotifyIcon Create(Action onCaptureNow, Action onCaptureDelayed, Action onExit)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("今すぐキャプチャ (Ctrl+Shift+S)", null, (_, _) => onCaptureNow());
        menu.Items.Add("5秒後にキャプチャ (Ctrl+Shift+D)", null, (_, _) => onCaptureDelayed());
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
        return icon;
    }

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
