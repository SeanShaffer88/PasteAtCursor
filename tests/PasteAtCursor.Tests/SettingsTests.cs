using ClipboardPasteTool;
using Xunit;

namespace PasteAtCursor.Tests;

public class SettingsTests
{
    [Fact]
    public void Parse_LowercaseKey()
    {
        var s = Settings.Parse("""{ "destinations": ["C:\\a", "D:\\b"] }""");
        Assert.Equal(new[] { @"C:\a", @"D:\b" }, s.Destinations);
    }

    [Fact]
    public void Parse_IsCaseInsensitive()
    {
        var s = Settings.Parse("""{ "Destinations": ["C:\\a"] }""");
        Assert.Single(s.Destinations);
    }

    [Fact]
    public void Parse_DropsBlanks_TrimsSlashes_Dedupes()
    {
        var s = Settings.Parse("""{ "destinations": ["", "  ", "C:\\a\\", "c:\\A", " D:\\b/ "] }""");
        Assert.Equal(new[] { @"C:\a", @"D:\b" }, s.Destinations);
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
    public void Parse_MissingOrNullList_IsEmpty()
    {
        Assert.Empty(Settings.Parse("{}").Destinations);
        Assert.Empty(Settings.Parse("""{ "destinations": null }""").Destinations);
    }
}
