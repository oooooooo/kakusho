using System;

namespace Kakusho;

/// <summary>
/// Owns the two configurable global hotkeys (capture now / capture delayed),
/// backed by <see cref="AppSettings"/>. Applying new bindings unregisters the
/// old ones first, tries the new ones, and restores the old ones if any new one
/// can't be registered (e.g. another application already owns it) — the app is
/// never left with a hotkey silently missing after a failed change attempt.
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

    /// <summary>
    /// Whether <paramref name="binding"/> could be registered right now, checked by
    /// briefly registering and releasing it. Lets the settings window warn about a
    /// combination another application owns as soon as it's pressed, while the
    /// change itself still waits for OK. Kakusho's own current bindings count as
    /// available, since applying them again only moves them between the two slots.
    /// </summary>
    public bool IsAvailable(HotkeyBinding binding)
    {
        if (IsOwnBinding(binding))
        {
            return true;
        }

        if (_hotkeys.Register(binding.Modifiers, binding.Key, () => { }) is not { } probeId)
        {
            return false;
        }

        _hotkeys.Unregister(probeId);
        return true;
    }

    /// <summary>
    /// Applies both bindings together. Done as one step rather than one hotkey at a
    /// time so swapping the two combinations works: applied one by one, the first
    /// change would collide with the other slot's still-registered old binding.
    /// On failure, the previous bindings stay registered and nothing is changed.
    /// </summary>
    public bool TryApply(HotkeyBinding captureNow, HotkeyBinding captureDelayed, out string? error)
    {
        if (captureNow.Matches(captureDelayed.Modifiers, captureDelayed.Key))
        {
            error = "「今すぐキャプチャ」と「5秒後にキャプチャ」に同じキーは割り当てられません";
            return false;
        }

        // A slot whose binding failed to register at startup is retried even when
        // its binding is unchanged, so pressing OK also surfaces that failure.
        bool nowChanged = !Settings.CaptureNow.Matches(captureNow.Modifiers, captureNow.Key) || _captureNowId is null;
        bool delayedChanged = !Settings.CaptureDelayed.Matches(captureDelayed.Modifiers, captureDelayed.Key) || _captureDelayedId is null;

        if (nowChanged && _captureNowId is { } oldNowId)
        {
            _hotkeys.Unregister(oldNowId);
        }

        if (delayedChanged && _captureDelayedId is { } oldDelayedId)
        {
            _hotkeys.Unregister(oldDelayedId);
        }

        int? newNowId = nowChanged ? _hotkeys.Register(captureNow.Modifiers, captureNow.Key, _onCaptureNow) : _captureNowId;
        int? newDelayedId = delayedChanged ? _hotkeys.Register(captureDelayed.Modifiers, captureDelayed.Key, _onCaptureDelayed) : _captureDelayedId;

        bool nowFailed = nowChanged && newNowId is null;
        bool delayedFailed = delayedChanged && newDelayedId is null;
        if (nowFailed || delayedFailed)
        {
            if (nowChanged && newNowId is { } registeredNowId)
            {
                _hotkeys.Unregister(registeredNowId);
            }

            if (delayedChanged && newDelayedId is { } registeredDelayedId)
            {
                _hotkeys.Unregister(registeredDelayedId);
            }

            if (nowChanged)
            {
                _captureNowId = _hotkeys.Register(Settings.CaptureNow.Modifiers, Settings.CaptureNow.Key, _onCaptureNow);
            }

            if (delayedChanged)
            {
                _captureDelayedId = _hotkeys.Register(Settings.CaptureDelayed.Modifiers, Settings.CaptureDelayed.Key, _onCaptureDelayed);
            }

            error = nowFailed
                ? "「今すぐキャプチャ」のキーは他のアプリで使用されているため登録できませんでした"
                : "「5秒後にキャプチャ」のキーは他のアプリで使用されているため登録できませんでした";
            return false;
        }

        _captureNowId = newNowId;
        _captureDelayedId = newDelayedId;
        Settings.CaptureNow = captureNow;
        Settings.CaptureDelayed = captureDelayed;
        error = null;
        return true;
    }

    private bool IsOwnBinding(HotkeyBinding binding) =>
        Settings.CaptureNow.Matches(binding.Modifiers, binding.Key)
        || Settings.CaptureDelayed.Matches(binding.Modifiers, binding.Key);
}
