using PasteAtCursor.Core;
using Xunit;

namespace PasteAtCursor.Tests;

public class HotkeyGestureTests
{
    [Fact]
    public void Parse_ModifiersAndKey()
    {
        var g = HotkeyGesture.Parse("ctrl+alt+v");
        Assert.NotNull(g);
        Assert.Equal(HotkeyModifiers.Control | HotkeyModifiers.Alt, g!.Modifiers);
        Assert.Equal("V", g.Key);
        Assert.Equal(0x56, g.VirtualKey);
        Assert.Equal("Ctrl+Alt+V", g.Display);
    }

    [Fact]
    public void Parse_IsCaseAndSpaceTolerant()
    {
        var g = HotkeyGesture.Parse(" Shift + Control + F9 ");
        Assert.NotNull(g);
        Assert.Equal(HotkeyModifiers.Shift | HotkeyModifiers.Control, g!.Modifiers);
        Assert.Equal("F9", g.Key);
        Assert.Equal(0x78, g.VirtualKey);
        Assert.Equal("Ctrl+Shift+F9", g.Display);
    }

    [Fact]
    public void Parse_DigitKey()
    {
        var g = HotkeyGesture.Parse("win+shift+3");
        Assert.NotNull(g);
        Assert.Equal(HotkeyModifiers.Win | HotkeyModifiers.Shift, g!.Modifiers);
        Assert.Equal(0x33, g.VirtualKey);
        Assert.Equal("Shift+Win+3", g.Display);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("none")]
    [InlineData("v")]            // no modifier: a bare key would be eaten in every program
    [InlineData("ctrl+")]
    [InlineData("ctrl+ctrl+v")] // repeated modifier
    [InlineData("meta+v")]      // unknown modifier
    [InlineData("ctrl+enter")]  // only letters, digits and F-keys
    [InlineData("ctrl+f25")]
    public void Parse_InvalidOrDisabled_ReturnsNull(string? text)
    {
        Assert.Null(HotkeyGesture.Parse(text));
        Assert.False(HotkeyGesture.TryParse(text, out _));
    }

    [Fact]
    public void IsDisabled_OnlyForEmptyOrNone()
    {
        Assert.True(HotkeyGesture.IsDisabled(null));
        Assert.True(HotkeyGesture.IsDisabled("  "));
        Assert.True(HotkeyGesture.IsDisabled(" none "));
        Assert.False(HotkeyGesture.IsDisabled("ctrl+v"));
        Assert.False(HotkeyGesture.IsDisabled("bogus"));
    }
}
