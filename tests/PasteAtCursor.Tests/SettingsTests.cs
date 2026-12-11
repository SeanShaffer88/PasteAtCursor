using System.Text.Json;
using PasteAtCursor.Core;
using Xunit;

namespace PasteAtCursor.Tests;

public class SettingsTests
{
    [Fact]
    public void Parse_LowercaseKey()
    {
        var s = Settings.Parse("""{ "destinations": ["C:\\a", "D:\\b"] }""");
        Assert.Equal(new[] { @"C:\a", @"D:\b" }, s.Destinations.Select(d => d.Path));
    }

    [Fact]
    public void Parse_IsCaseInsensitive()
    {
        Assert.Single(Settings.Parse("""{ "Destinations": ["C:\\a"] }""").Destinations);
    }

    [Fact]
    public void Parse_NamedDestinations()
    {
        var s = Settings.Parse("""{ "destinations": [ { "name": " Work ", "path": "D:\\Work" }, { "path": "E:\\x" } ] }""");
        Assert.Equal("Work", s.Destinations[0].Label);
        Assert.Equal(@"D:\Work", s.Destinations[0].Path);
        Assert.Equal(@"E:\x", s.Destinations[1].Label);
    }

    [Fact]
    public void Parse_DropsBlanks_TrimsSlashes_Dedupes()
    {
        var s = Settings.Parse("""{ "destinations": ["", "  ", "C:\\a\\", "c:\\A", " D:\\b/ ", { "name": "x", "path": "" }] }""");
        Assert.Equal(new[] { @"C:\a", @"D:\b" }, s.Destinations.Select(d => d.Path));
    }

    [Fact]
    public void Parse_DriveRootKeepsBackslash()
    {
        var s = Settings.Parse("""{ "destinations": ["D:\\", "E:"] }""");
        Assert.Equal(new[] { @"D:\", @"E:\" }, s.Destinations.Select(d => d.Path));
    }

    [Fact]
    public void Parse_ExpandsEnvironmentVariables()
    {
        Environment.SetEnvironmentVariable("PAC_TEST_DIR", "/tmp/pac");
        var s = Settings.Parse("""{ "destinations": ["%PAC_TEST_DIR%"] }""");
        Assert.Equal("/tmp/pac", s.Destinations[0].Path);
    }

    [Fact]
    public void Parse_AllowsCommentsAndTrailingCommas()
    {
        var s = Settings.Parse("""
            {
              // where things go
              "destinations": ["C:\\a",],
            }
            """);
        Assert.Single(s.Destinations);
    }

    [Fact]
    public void Parse_DestinationMode()
    {
        var s = Settings.Parse("""{ "destinations": [ { "path": "C:\\a", "mode": "Move" }, { "path": "C:\\b", "mode": " copy " }, "C:\\c" ] }""");
        Assert.Equal("move", s.Destinations[0].Mode);
        Assert.Equal("copy", s.Destinations[1].Mode);
        Assert.Null(s.Destinations[2].Mode);
    }

    [Fact]
    public void Parse_BadMode_FollowsClipboard()
    {
        var s = Settings.Parse("""{ "destinations": [ { "path": "C:\\a", "mode": "sometimes" } ] }""");
        Assert.Null(s.Destinations[0].Mode);
        Assert.Null(s.Destinations[0].ModeLabel);
    }

    [Fact]
    public void Destination_ForcedModeWinsOverClipboard()
    {
        var copy = new Destination { Path = "x", Mode = "copy" };
        var move = new Destination { Path = "x", Mode = "move" };
        var free = new Destination { Path = "x" };
        Assert.False(copy.EffectiveMove(clipboardMove: true));
        Assert.True(move.EffectiveMove(clipboardMove: false));
        Assert.True(free.EffectiveMove(clipboardMove: true));
        Assert.False(free.EffectiveMove(clipboardMove: false));
        Assert.Equal("always copy", copy.ModeLabel);
        Assert.Equal("always move", move.ModeLabel);
    }

    [Fact]
    public void Parse_MenuShortcut_DefaultsAndNormalizes()
    {
        Assert.Equal("ctrl+alt+v", Settings.Parse("{}").MenuShortcut);
        Assert.Equal("ctrl+shift+p", Settings.Parse("""{ "menuShortcut": " Ctrl+Shift+P " }""").MenuShortcut);
        Assert.Equal("", Settings.Parse("""{ "menuShortcut": "" }""").MenuShortcut);
    }

    [Fact]
    public void Parse_Theme_DefaultsAndNormalizes()
    {
        Assert.Equal("system", Settings.Parse("{}").Theme);
        Assert.Equal("dark", Settings.Parse("""{ "theme": " Dark " }""").Theme);
    }

    [Fact]
    public void Parse_MissingOrNullList_IsEmpty()
    {
        Assert.Empty(Settings.Parse("{}").Destinations);
        Assert.Empty(Settings.Parse("""{ "destinations": null }""").Destinations);
    }

    [Fact]
    public void Parse_BadDestination_Throws()
    {
        Assert.Throws<JsonException>(() => Settings.Parse("""{ "destinations": [42] }"""));
    }

    [Fact]
    public void DefaultFile_ParsesToNoUsableDestinationsButAnExample()
    {
        var s = Settings.Parse(Settings.DefaultFileText);
        var d = Assert.Single(s.Destinations);
        Assert.Equal("Example", d.Name);
        Assert.Equal(@"C:\Example\Paste\Here", d.Path);
    }

    [Fact]
    public void Store_CreatesDefaultFileOnFirstRun()
    {
        using var t = new TempDir();
        var path = Path.Combine(t.Path, "cfg", "settings.json");

        var (s, warning) = SettingsStore.Load(path);

        Assert.Null(warning);
        Assert.Equal(Settings.DefaultFileText, File.ReadAllText(path));
        Assert.Single(s.Destinations);
    }

    [Fact]
    public void Store_BrokenFile_WarnsAndIsNeverOverwritten()
    {
        using var t = new TempDir();
        var path = t.File("settings.json", "{\n  \"destinations\": [\"C:\\\\a\"\n");

        var (s, warning) = SettingsStore.Load(path);

        Assert.Empty(s.Destinations);
        Assert.NotNull(warning);
        Assert.Contains("error", warning);
        Assert.Contains("line", warning);
        Assert.Equal("{\n  \"destinations\": [\"C:\\\\a\"\n", File.ReadAllText(path));
    }
}
