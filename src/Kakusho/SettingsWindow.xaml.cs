using System.Windows;
using System.Windows.Controls;
using FolderBrowserDialog = System.Windows.Forms.FolderBrowserDialog;
using Key = System.Windows.Input.Key;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using KeyInterop = System.Windows.Input.KeyInterop;
using ModifierKeys = System.Windows.Input.ModifierKeys;

namespace Kakusho;

public partial class SettingsWindow : Window
{
    private readonly HotkeyCoordinator _coordinator;

    public SettingsWindow(HotkeyCoordinator coordinator)
    {
        InitializeComponent();
        _coordinator = coordinator;
        RefreshBoxes();
    }

    private void RefreshBoxes()
    {
        CaptureNowBox.Text = _coordinator.Settings.CaptureNow.ToDisplayString();
        CaptureDelayedBox.Text = _coordinator.Settings.CaptureDelayed.ToDisplayString();
        SaveFolderBox.Text = _coordinator.Settings.SaveFolder;
    }

    private void OnBrowseSaveFolderClick(object sender, RoutedEventArgs e)
    {
        using var dialog = new FolderBrowserDialog
        {
            SelectedPath = _coordinator.Settings.SaveFolder,
        };

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            _coordinator.Settings.SaveFolder = dialog.SelectedPath;
            _coordinator.Settings.Save();
            RefreshBoxes();
        }
    }

    private void OnCaptureNowGotFocus(object sender, RoutedEventArgs e)
    {
        StatusText.Text = string.Empty;
        CaptureNowBox.Text = "キーを押してください...";
    }

    private void OnCaptureNowLostFocus(object sender, RoutedEventArgs e) => RefreshBoxes();

    private void OnCaptureNowKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (!TryExtractHotkey(e, out var modifiers, out var vk, out var validationError))
        {
            if (validationError is not null)
            {
                StatusText.Text = validationError;
            }

            return;
        }

        if (_coordinator.TryChangeCaptureNow(modifiers, vk, out var error))
        {
            StatusText.Text = string.Empty;
        }
        else
        {
            StatusText.Text = error;
        }

        RefreshBoxes();
    }

    private void OnCaptureDelayedGotFocus(object sender, RoutedEventArgs e)
    {
        StatusText.Text = string.Empty;
        CaptureDelayedBox.Text = "キーを押してください...";
    }

    private void OnCaptureDelayedLostFocus(object sender, RoutedEventArgs e) => RefreshBoxes();

    private void OnCaptureDelayedKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (!TryExtractHotkey(e, out var modifiers, out var vk, out var validationError))
        {
            if (validationError is not null)
            {
                StatusText.Text = validationError;
            }

            return;
        }

        if (_coordinator.TryChangeCaptureDelayed(modifiers, vk, out var error))
        {
            StatusText.Text = string.Empty;
        }
        else
        {
            StatusText.Text = error;
        }

        RefreshBoxes();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    /// <summary>
    /// Waits for a non-modifier key while at least one modifier is held. Returns
    /// false (with no error) while only modifier keys have been pressed so far, or
    /// (with a validation error) if a bare key was pressed with no modifier at all —
    /// a global hotkey with no modifier would fire on every ordinary keystroke
    /// system-wide.
    /// </summary>
    private static bool TryExtractHotkey(KeyEventArgs e, out HotkeyManager.Modifiers modifiers, out uint virtualKey, out string? validationError)
    {
        modifiers = default;
        virtualKey = 0;
        validationError = null;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (IsModifierKey(key))
        {
            return false;
        }

        var current = System.Windows.Input.Keyboard.Modifiers;
        if (current.HasFlag(ModifierKeys.Control))
        {
            modifiers |= HotkeyManager.Modifiers.Control;
        }

        if (current.HasFlag(ModifierKeys.Alt))
        {
            modifiers |= HotkeyManager.Modifiers.Alt;
        }

        if (current.HasFlag(ModifierKeys.Shift))
        {
            modifiers |= HotkeyManager.Modifiers.Shift;
        }

        if (current.HasFlag(ModifierKeys.Windows))
        {
            modifiers |= HotkeyManager.Modifiers.Win;
        }

        if (modifiers == default)
        {
            validationError = "Ctrl・Alt・Shift・Win のいずれかを含めてください";
            return false;
        }

        virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        return true;
    }

    private static bool IsModifierKey(Key key) => key
        is Key.LeftCtrl or Key.RightCtrl
        or Key.LeftAlt or Key.RightAlt
        or Key.LeftShift or Key.RightShift
        or Key.LWin or Key.RWin
        or Key.System;
}
