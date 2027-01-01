using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows.Input;

namespace Kakusho;

public sealed class HotkeyBinding
{
    public HotkeyManager.Modifiers Modifiers { get; set; }
    public uint Key { get; set; }

    public HotkeyBinding()
    {
    }

    public HotkeyBinding(HotkeyManager.Modifiers modifiers, uint key)
    {
        Modifiers = modifiers;
        Key = key;
    }

    public bool Matches(HotkeyManager.Modifiers modifiers, uint key) => Modifiers == modifiers && Key == key;

    /// <summary>
    /// A global hotkey needs Ctrl, Alt, or Win. Shift alone isn't enough: Shift+A
    /// would swallow every capital A typed anywhere in Windows, and no modifier at
    /// all would swallow the plain key.
    /// </summary>
    public bool HasRequiredModifier =>
        (Modifiers & (HotkeyManager.Modifiers.Control | HotkeyManager.Modifiers.Alt | HotkeyManager.Modifiers.Win)) != 0;

    public string ToDisplayString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyManager.Modifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (Modifiers.HasFlag(HotkeyManager.Modifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (Modifiers.HasFlag(HotkeyManager.Modifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (Modifiers.HasFlag(HotkeyManager.Modifiers.Win))
        {
            parts.Add("Win");
        }

        parts.Add(KeyInterop.KeyFromVirtualKey((int)Key).ToString());
        return string.Join("+", parts);
    }
}

public sealed class AppSettings
{
    public HotkeyBinding CaptureNow { get; set; } =
        new(HotkeyManager.Modifiers.Control | HotkeyManager.Modifiers.Shift, VirtualKeys.S);

    public HotkeyBinding CaptureDelayed { get; set; } =
        new(HotkeyManager.Modifiers.Control | HotkeyManager.Modifiers.Shift, VirtualKeys.T);

    public string SaveFolder { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Kakusho", "settings.json");

    // The app was called Wketch before; existing users' hotkeys and save folder
    // live under the old folder name and would otherwise silently reset.
    private static string LegacySettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Wketch", "settings.json");

    public static AppSettings Load()
    {
        MigrateLegacySettings(LegacySettingsPath, SettingsPath);
        return LoadFrom(SettingsPath);
    }

    /// <summary>
    /// Copies the settings file from <paramref name="legacyPath"/> to
    /// <paramref name="path"/> when only the legacy one exists. Copies rather
    /// than moves so an older build that still reads the legacy path keeps working.
    /// </summary>
    public static void MigrateLegacySettings(string legacyPath, string path)
    {
        try
        {
            if (File.Exists(path) || !File.Exists(legacyPath))
            {
                return;
            }

            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.Copy(legacyPath, path);
        }
        catch
        {
            // A failed migration only costs the user their old settings; it must
            // not prevent the app from starting.
        }
    }

    public void Save() => SaveTo(SettingsPath);

    public static AppSettings LoadFrom(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                if (JsonSerializer.Deserialize<AppSettings>(json) is { } loaded)
                {
                    return loaded.WithDefaultsForMissingValues();
                }
            }
        }
        catch
        {
            // Corrupted or unreadable settings file: fall back to defaults rather
            // than prevent the app from starting.
        }

        return new AppSettings();
    }

    /// <summary>
    /// JSON happily deserializes an explicit <c>null</c> over a property's default.
    /// A null hotkey binding throws inside App.OnStartup before the tray icon exists,
    /// leaving a resident process with no UI at all; a hand-edited binding without
    /// Ctrl/Alt/Win would hijack ordinary typing; a null or relative save folder
    /// makes every capture fail (or land relative to the working directory).
    /// </summary>
    private AppSettings WithDefaultsForMissingValues()
    {
        var defaults = new AppSettings();
        if (CaptureNow is not { HasRequiredModifier: true })
        {
            CaptureNow = defaults.CaptureNow;
        }

        if (CaptureDelayed is not { HasRequiredModifier: true })
        {
            CaptureDelayed = defaults.CaptureDelayed;
        }
        if (string.IsNullOrWhiteSpace(SaveFolder) || !Path.IsPathFullyQualified(SaveFolder))
        {
            SaveFolder = defaults.SaveFolder;
        }

        return this;
    }

    public void SaveTo(string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
