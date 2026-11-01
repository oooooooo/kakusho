using System.IO;
using System.Windows;
using System.Windows.Controls;
using FolderBrowserDialog = System.Windows.Forms.FolderBrowserDialog;
using Key = System.Windows.Input.Key;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using KeyInterop = System.Windows.Input.KeyInterop;
using ModifierKeys = System.Windows.Input.ModifierKeys;

namespace Kakusho;

/// <summary>
/// A standard OK/Cancel settings dialog: edits are only staged here, and nothing
/// is registered or saved until OK. Shown with Show() rather than ShowDialog()
/// (see CLAUDE.md's DialogResult gotcha), so OK/Cancel just close the window
/// instead of setting DialogResult.
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly HotkeyCoordinator _coordinator;
    private HotkeyBinding _captureNow;
    private HotkeyBinding _captureDelayed;
    private string _saveFolder;

    public SettingsWindow(HotkeyCoordinator coordinator)
    {
        InitializeComponent();
        _coordinator = coordinator;
        _captureNow = coordinator.Settings.CaptureNow;
        _captureDelayed = coordinator.Settings.CaptureDelayed;
        _saveFolder = coordinator.Settings.SaveFolder;
        RefreshBoxes();
    }

    private void RefreshBoxes()
    {
        CaptureNowBox.Text = _captureNow.ToDisplayString();
        CaptureDelayedBox.Text = _captureDelayed.ToDisplayString();
        SaveFolderBox.Text = _saveFolder;
    }

    private void OnBrowseSaveFolderClick(object sender, RoutedEventArgs e)
    {
        using var dialog = new FolderBrowserDialog
        {
            SelectedPath = _saveFolder,
        };

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            _saveFolder = dialog.SelectedPath;
            RefreshBoxes();
        }
    }

    private void OnCaptureNowGotFocus(object sender, RoutedEventArgs e)
    {
        StatusText.Text = string.Empty;
        CaptureNowBox.Text = Strings.PressKeys;
    }

    private void OnCaptureNowLostFocus(object sender, RoutedEventArgs e) => RefreshBoxes();

    private void OnCaptureNowKeyDown(object sender, KeyEventArgs e)
    {
        if (TryReadHotkey(e, otherBinding: _captureDelayed, otherName: Strings.CaptureDelayed) is { } binding)
        {
            _captureNow = binding;
            RefreshBoxes();
        }
    }

    private void OnCaptureDelayedGotFocus(object sender, RoutedEventArgs e)
    {
        StatusText.Text = string.Empty;
        CaptureDelayedBox.Text = Strings.PressKeys;
    }

    private void OnCaptureDelayedLostFocus(object sender, RoutedEventArgs e) => RefreshBoxes();

    private void OnCaptureDelayedKeyDown(object sender, KeyEventArgs e)
    {
        if (TryReadHotkey(e, otherBinding: _captureNow, otherName: Strings.CaptureNow) is { } binding)
        {
            _captureDelayed = binding;
            RefreshBoxes();
        }
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        if (!_coordinator.TryApply(_captureNow, _captureDelayed, out var error))
        {
            // Keep the dialog open with the user's edits so they can pick another key.
            StatusText.Text = error;
            return;
        }

        _coordinator.Settings.SaveFolder = _saveFolder;
        try
        {
            _coordinator.Settings.Save();
        }
        catch (System.Exception ex) when (ex is IOException or System.UnauthorizedAccessException)
        {
            // The new settings are already in effect for this session; only
            // persisting them failed, so say that rather than pretending OK failed.
            StatusText.Text = Strings.SettingsSaveFailed(ex.Message);
            return;
        }

        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => Close();

    /// <summary>
    /// Turns a key press in a shortcut box into a binding, or returns null while
    /// the combination isn't complete or valid yet (with the reason, if any, shown
    /// in the status line). Tab, Shift+Tab, Enter and Esc are let through
    /// unhandled so focus navigation and the OK/Cancel keys keep working inside
    /// the boxes, as in any other Windows dialog.
    /// </summary>
    private HotkeyBinding? TryReadHotkey(KeyEventArgs e, HotkeyBinding otherBinding, string otherName)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var current = System.Windows.Input.Keyboard.Modifiers;
        if (IsDialogNavigationKey(key, current))
        {
            return null;
        }

        e.Handled = true;
        if (IsModifierKey(key))
        {
            return null;
        }

        var modifiers = ToHotkeyModifiers(current);
        if (modifiers == default)
        {
            // A global hotkey with no modifier would fire on every ordinary
            // keystroke system-wide.
            StatusText.Text = Strings.ModifierRequired;
            return null;
        }

        var binding = new HotkeyBinding(modifiers, (uint)KeyInterop.VirtualKeyFromKey(key));
        if (binding.Matches(otherBinding.Modifiers, otherBinding.Key))
        {
            StatusText.Text = Strings.KeyUsedBy(otherName);
            return null;
        }

        if (!_coordinator.IsAvailable(binding))
        {
            StatusText.Text = Strings.KeyUsedByOtherApp;
            return null;
        }

        StatusText.Text = string.Empty;
        return binding;
    }

    private static bool IsDialogNavigationKey(Key key, ModifierKeys modifiers) =>
        (key == Key.Tab && modifiers is ModifierKeys.None or ModifierKeys.Shift)
        || (key is Key.Enter or Key.Escape && modifiers == ModifierKeys.None);

    private static HotkeyManager.Modifiers ToHotkeyModifiers(ModifierKeys current)
    {
        HotkeyManager.Modifiers modifiers = default;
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

        return modifiers;
    }

    private static bool IsModifierKey(Key key) => key
        is Key.LeftCtrl or Key.RightCtrl
        or Key.LeftAlt or Key.RightAlt
        or Key.LeftShift or Key.RightShift
        or Key.LWin or Key.RWin
        or Key.System;
}
