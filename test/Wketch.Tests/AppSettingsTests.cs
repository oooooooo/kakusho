using System;
using System.IO;
using Wketch;

namespace Wketch.Tests;

public class AppSettingsTests
{
    [Fact]
    public void SaveThenLoadRoundTripsHotkeyBindings()
    {
        var path = Path.Combine(Path.GetTempPath(), $"wketch-settings-test-{Guid.NewGuid()}.json");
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
        var path = Path.Combine(Path.GetTempPath(), $"wketch-settings-missing-{Guid.NewGuid()}.json");

        var loaded = AppSettings.LoadFrom(path);

        Assert.True(loaded.CaptureNow.Matches(HotkeyManager.Modifiers.Control | HotkeyManager.Modifiers.Shift, VirtualKeys.S));
        Assert.True(loaded.CaptureDelayed.Matches(HotkeyManager.Modifiers.Control | HotkeyManager.Modifiers.Shift, VirtualKeys.D));
    }

    [Fact]
    public void LoadFromCorruptFileReturnsDefaultsInsteadOfThrowing()
    {
        var path = Path.Combine(Path.GetTempPath(), $"wketch-settings-corrupt-{Guid.NewGuid()}.json");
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
}
