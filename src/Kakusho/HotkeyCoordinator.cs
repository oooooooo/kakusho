using System;

namespace Kakusho;

/// <summary>
/// Owns the two configurable global hotkeys (capture now / capture delayed),
/// backed by <see cref="AppSettings"/>. Changing a binding unregisters the old
/// one first, tries the new one, and restores the old one if the new one can't
/// be registered (e.g. another application already owns it) — the app is never
/// left with a hotkey silently missing after a failed change attempt.
/// </summary>
public sealed class HotkeyCoordinator
{
    private readonly HotkeyManager _hotkeys;
    private readonly Action _onCaptureNow;
    private readonly Action _onCaptureDelayed;
    private int? _captureNowId;
    private int? _captureDelayedId;

    public AppSettings Settings { get; }

    public bool CaptureNowRegistered => _captureNowId is not null;
    public bool CaptureDelayedRegistered => _captureDelayedId is not null;

    public HotkeyCoordinator(HotkeyManager hotkeys, AppSettings settings, Action onCaptureNow, Action onCaptureDelayed)
    {
        _hotkeys = hotkeys;
        _onCaptureNow = onCaptureNow;
        _onCaptureDelayed = onCaptureDelayed;
        Settings = settings;

        _captureNowId = _hotkeys.Register(Settings.CaptureNow.Modifiers, Settings.CaptureNow.Key, _onCaptureNow);
        _captureDelayedId = _hotkeys.Register(Settings.CaptureDelayed.Modifiers, Settings.CaptureDelayed.Key, _onCaptureDelayed);
    }

    public bool TryChangeCaptureNow(HotkeyManager.Modifiers modifiers, uint key, out string? error)
    {
        if (Settings.CaptureDelayed.Matches(modifiers, key))
        {
            error = "そのキーは「5秒後にキャプチャ」で使用中です";
            return false;
        }

        if (_captureNowId is { } oldId)
        {
            _hotkeys.Unregister(oldId);
        }

        var newId = _hotkeys.Register(modifiers, key, _onCaptureNow);
        if (newId is null)
        {
            _captureNowId = _hotkeys.Register(Settings.CaptureNow.Modifiers, Settings.CaptureNow.Key, _onCaptureNow);
            error = "他のアプリで使用されているため登録できませんでした";
            return false;
        }

        _captureNowId = newId;
        Settings.CaptureNow = new HotkeyBinding(modifiers, key);
        Settings.Save();
        error = null;
        return true;
    }

    public bool TryChangeCaptureDelayed(HotkeyManager.Modifiers modifiers, uint key, out string? error)
    {
        if (Settings.CaptureNow.Matches(modifiers, key))
        {
            error = "そのキーは「今すぐキャプチャ」で使用中です";
            return false;
        }

        if (_captureDelayedId is { } oldId)
        {
            _hotkeys.Unregister(oldId);
        }

        var newId = _hotkeys.Register(modifiers, key, _onCaptureDelayed);
        if (newId is null)
        {
            _captureDelayedId = _hotkeys.Register(Settings.CaptureDelayed.Modifiers, Settings.CaptureDelayed.Key, _onCaptureDelayed);
            error = "他のアプリで使用されているため登録できませんでした";
            return false;
        }

        _captureDelayedId = newId;
        Settings.CaptureDelayed = new HotkeyBinding(modifiers, key);
        Settings.Save();
        error = null;
        return true;
    }
}
