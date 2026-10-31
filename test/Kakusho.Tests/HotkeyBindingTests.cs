using Kakusho;

namespace Kakusho.Tests;

public class HotkeyBindingTests
{
    [Fact]
    public void ToDisplayStringOrdersModifiersConsistently()
    {
        var binding = new HotkeyBinding(HotkeyManager.Modifiers.Shift | HotkeyManager.Modifiers.Control, VirtualKeys.S);
        Assert.Equal("Ctrl+Shift+S", binding.ToDisplayString());
    }

    [Fact]
    public void ToDisplayStringIncludesAllHeldModifiers()
    {
        var binding = new HotkeyBinding(
            HotkeyManager.Modifiers.Control | HotkeyManager.Modifiers.Alt | HotkeyManager.Modifiers.Shift | HotkeyManager.Modifiers.Win,
            VirtualKeys.D);

        Assert.Equal("Ctrl+Alt+Shift+Win+D", binding.ToDisplayString());
    }

    [Fact]
    public void MatchesComparesBothModifiersAndKey()
    {
        var binding = new HotkeyBinding(HotkeyManager.Modifiers.Control | HotkeyManager.Modifiers.Shift, VirtualKeys.S);

        Assert.True(binding.Matches(HotkeyManager.Modifiers.Control | HotkeyManager.Modifiers.Shift, VirtualKeys.S));
        Assert.False(binding.Matches(HotkeyManager.Modifiers.Control, VirtualKeys.S));
        Assert.False(binding.Matches(HotkeyManager.Modifiers.Control | HotkeyManager.Modifiers.Shift, VirtualKeys.D));
    }
}
