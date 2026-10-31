using System;
using System.IO;

namespace Kakusho;

/// <summary>
/// Builds the auto-save path for one capture. Kept WPF-free so the length/fallback
/// rules can be unit tested without a window — the file name is derived from a
/// foreground-window title, which is arbitrary user-facing text and routinely long
/// enough to push the whole path past what the filesystem accepts.
/// </summary>
public static class CaptureFilePath
{
    /// <summary>
    /// Windows' classic MAX_PATH is 260 including the terminating null, and long-path
    /// support is opt-in per machine; staying comfortably under it is cheaper than
    /// depending on that being enabled.
    /// </summary>
    public const int MaxPathLength = 250;

    private const string FallbackName = "kakusho";

    /// <param name="isTaken">
    /// Reports whether a candidate path is already used. Two captures of the same
    /// window within one second would otherwise share a path, and since each editor
    /// keeps re-writing its auto-save file, they'd keep overwriting each other.
    /// </param>
    public static string Build(string folder, string namePrefix, DateTime timestamp, Func<string, bool>? isTaken = null)
    {
        for (int attempt = 1; ; attempt++)
        {
            var counter = attempt == 1 ? string.Empty : $"_{attempt}";
            var path = Build(folder, namePrefix, $"_{timestamp:yyyyMMdd_HHmmss}{counter}.png");
            if (isTaken is null || !isTaken(path))
            {
                return path;
            }
        }
    }

    private static string Build(string folder, string namePrefix, string suffix)
    {
        var name = string.IsNullOrWhiteSpace(namePrefix) ? FallbackName : namePrefix.Trim();

        // +1 for the separator Path.Combine is about to insert.
        var budget = MaxPathLength - folder.Length - 1 - suffix.Length;
        if (name.Length > budget)
        {
            // Trailing spaces and dots are silently stripped by Windows, which would
            // leave the on-disk name subtly different from the one handed to the
            // clipboard's file-drop entry.
            name = budget > 0 ? name.Substring(0, budget).TrimEnd(' ', '.') : string.Empty;
        }

        return Path.Combine(folder, name + suffix);
    }
}
