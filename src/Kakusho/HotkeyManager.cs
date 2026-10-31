using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Kakusho;

public sealed class HotkeyManager : IDisposable
{
    [Flags]
    public enum Modifiers : uint
    {
        Alt = 0x1,
        Control = 0x2,
        Shift = 0x4,
        Win = 0x8,
    }

    private const int WM_HOTKEY = 0x0312;
    private const int HWND_MESSAGE = -3;

    // Without it, holding the combination down auto-repeats WM_HOTKEY and fires
    // the capture over and over.
    private const uint MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly HwndSource _source;
    private readonly Dictionary<int, Action> _handlers = new();
    private int _nextId = 1;

    public HotkeyManager()
    {
        // A message-only window (parented to HWND_MESSAGE) is enough to receive
        // WM_HOTKEY; it never needs to be visible.
        var parameters = new HwndSourceParameters("KakushoHotkeySink")
        {
            WindowStyle = 0,
            ExtendedWindowStyle = 0,
            ParentWindow = new IntPtr(HWND_MESSAGE),
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    /// <summary>
    /// Registers a global hotkey, returning its id, or null if the combination could
    /// not be registered (most commonly because another application already owns it).
    /// </summary>
    public int? Register(Modifiers modifiers, uint virtualKey, Action callback)
    {
        int id = _nextId++;
        if (!RegisterHotKey(_source.Handle, id, (uint)modifiers | MOD_NOREPEAT, virtualKey))
        {
            return null;
        }

        _handlers[id] = callback;
        return id;
    }

    public void Unregister(int id)
    {
        if (_handlers.Remove(id))
        {
            UnregisterHotKey(_source.Handle, id);
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && _handlers.TryGetValue(wParam.ToInt32(), out var callback))
        {
            callback();
            handled = true;
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        foreach (var id in _handlers.Keys)
        {
            UnregisterHotKey(_source.Handle, id);
        }

        _handlers.Clear();
        _source.Dispose();
    }
}
