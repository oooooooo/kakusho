using System;
using System.IO;
using Kakusho;

namespace Kakusho.Tests;

public class AppSettingsTests
{
    [Fact]
    public void SaveThenLoadRoundTripsHotkeyBindings()
    {
        var path = Path.Combine(Path.GetTempPath(), $"kakusho-settings-test-{Guid.NewGuid()}.json");
        try
        {
            var settings = new AppSettings
            {
                CaptureNow = new HotkeyBinding(HotkeyManager.Modifiers.Alt, VirtualKeys.S),
                CaptureDelayed = new HotkeyBinding(HotkeyManager.Modifiers.Control | HotkeyManager.Modifiers.Win, VirtualKeys.D),
            };

            settings.SaveTo(path);
            var loaded = AppSettings.LoadFrom(path);

            Assert.True(loaded.CaptureNow.Matches(HotkeyManager.Modifiers.Alt, VirtualKeys.S));
            Assert.True(loaded.CaptureDelayed.Matches(HotkeyManager.Modifiers.Control | HotkeyManager.Modifiers.Win, VirtualKeys.D));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void LoadFromMissingFileReturnsDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), $"kakusho-settings-missing-{Guid.NewGuid()}.json");

        var loaded = AppSettings.LoadFrom(path);

        Assert.True(loaded.CaptureNow.Matches(HotkeyManager.Modifiers.Control | HotkeyManager.Modifiers.Shift, VirtualKeys.S));
        Assert.True(loaded.CaptureDelayed.Matches(HotkeyManager.Modifiers.Control | HotkeyManager.Modifiers.Shift, VirtualKeys.T));
    }

    [Fact]
    public void LoadFromCorruptFileReturnsDefaultsInsteadOfThrowing()
    {
        var path = Path.Combine(Path.GetTempPath(), $"kakusho-settings-corrupt-{Guid.NewGuid()}.json");
        try
        {
            File.WriteAllText(path, "{ not valid json");

            var loaded = AppSettings.LoadFrom(path);

            Assert.True(loaded.CaptureNow.Matches(HotkeyManager.Modifiers.Control | HotkeyManager.Modifiers.Shift, VirtualKeys.S));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void MigrateLegacySettingsCopiesLegacyFileWhenNewOneIsMissing()
    {
        var root = Path.Combine(Path.GetTempPath(), $"kakusho-migrate-{Guid.NewGuid():N}");
        var legacy = Path.Combine(root, "Wketch", "settings.json");
        var current = Path.Combine(root, "Kakusho", "settings.json");
        try
        {
            new AppSettings { CaptureNow = new HotkeyBinding(HotkeyManager.Modifiers.Alt, VirtualKeys.S) }.SaveTo(legacy);

            AppSettings.MigrateLegacySettings(legacy, current);

            Assert.True(AppSettings.LoadFrom(current).CaptureNow.Matches(HotkeyManager.Modifiers.Alt, VirtualKeys.S));
            Assert.True(File.Exists(legacy));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void MigrateLegacySettingsNeverOverwritesExistingSettings()
    {
        var root = Path.Combine(Path.GetTempPath(), $"kakusho-migrate-{Guid.NewGuid():N}");
        var legacy = Path.Combine(root, "Wketch", "settings.json");
        var current = Path.Combine(root, "Kakusho", "settings.json");
        try
        {
            new AppSettings { CaptureNow = new HotkeyBinding(HotkeyManager.Modifiers.Alt, VirtualKeys.S) }.SaveTo(legacy);
            new AppSettings { CaptureNow = new HotkeyBinding(HotkeyManager.Modifiers.Win, VirtualKeys.D) }.SaveTo(current);

            AppSettings.MigrateLegacySettings(legacy, current);

            Assert.True(AppSettings.LoadFrom(current).CaptureNow.Matches(HotkeyManager.Modifiers.Win, VirtualKeys.D));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void LoadFromReplacesExplicitNullsAndRelativeFolderWithDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), $"kakusho-settings-null-{Guid.NewGuid()}.json");
        try
        {
            File.WriteAllText(path, """{ "CaptureNow": null, "CaptureDelayed": null, "SaveFolder": "relative\\dir" }""");

            var loaded = AppSettings.LoadFrom(path);
            var defaults = new AppSettings();

            Assert.True(loaded.CaptureNow.Matches(defaults.CaptureNow.Modifiers, defaults.CaptureNow.Key));
            Assert.True(loaded.CaptureDelayed.Matches(defaults.CaptureDelayed.Modifiers, defaults.CaptureDelayed.Key));
            Assert.Equal(defaults.SaveFolder, loaded.SaveFolder);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(HotkeyManager.Modifiers.Shift, false)]
    [InlineData((HotkeyManager.Modifiers)0, false)]
    [InlineData(HotkeyManager.Modifiers.Control, true)]
    [InlineData(HotkeyManager.Modifiers.Alt | HotkeyManager.Modifiers.Shift, true)]
    [InlineData(HotkeyManager.Modifiers.Win | HotkeyManager.Modifiers.Shift, true)]
    public void OnlyCtrlAltOrWinMakeAUsableGlobalHotkey(HotkeyManager.Modifiers modifiers, bool expected)
    {
        Assert.Equal(expected, new HotkeyBinding(modifiers, VirtualKeys.S).HasRequiredModifier);
    }

    [Fact]
    public void LoadFromReplacesAShiftOnlyBindingWithTheDefault()
    {
        var path = Path.Combine(Path.GetTempPath(), $"kakusho-settings-shift-{Guid.NewGuid()}.json");
        try
        {
            new AppSettings { CaptureNow = new HotkeyBinding(HotkeyManager.Modifiers.Shift, VirtualKeys.S) }.SaveTo(path);

            var loaded = AppSettings.LoadFrom(path);
            var defaults = new AppSettings();

            Assert.True(loaded.CaptureNow.Matches(defaults.CaptureNow.Modifiers, defaults.CaptureNow.Key));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
