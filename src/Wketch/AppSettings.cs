using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows.Input;

namespace Wketch;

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
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Wketch", "settings.json");

    public static AppSettings Load() => LoadFrom(SettingsPath);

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
                    return loaded;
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
