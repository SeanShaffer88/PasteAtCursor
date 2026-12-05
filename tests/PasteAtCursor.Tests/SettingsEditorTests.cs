using PasteAtCursor.Core;
using Xunit;

namespace PasteAtCursor.Tests;

public class SettingsEditorTests
{
    [Fact]
    public void AddFolder_AppendsToDefaultFile_KeepingCommentsAndExample()
    {
        using var t = new TempDir();
        var path = t.File("settings.json", Settings.DefaultFileText);

        var (result, detail) = SettingsEditor.AddFolder(@"D:\Photos\Inbox", settingsPath: path);

        Assert.Equal(AddFolderResult.Added, result);
        var text = File.ReadAllText(path);
        Assert.Contains("// PasteAtCursor settings", text);
        Assert.Contains("\"Example\"", text);
        var s = Settings.Parse(text);
        Assert.Equal(2, s.Destinations.Count);
        Assert.Equal(@"D:\Photos\Inbox", s.Destinations[1].Path);
        Assert.Null(detail);
    }

    [Fact]
    public void AddFolder_SingleLineArray_StaysSingleLine()
    {
        using var t = new TempDir();
        var path = t.File("settings.json", """{ "destinations": ["C:\\a"] }""");

        var (result, _) = SettingsEditor.AddFolder(@"D:\b", settingsPath: path);

        Assert.Equal(AddFolderResult.Added, result);
        Assert.Contains("""["C:\\a", "D:\\b"]""", File.ReadAllText(path));
    }

    [Fact]
    public void AddFolder_TrailingComma_IsNotDoubled()
    {
        using var t = new TempDir();
        var path = t.File("settings.json", "{\n  \"destinations\": [\n    \"C:\\\\a\",\n  ],\n}");

        var (result, _) = SettingsEditor.AddFolder(@"D:\b", settingsPath: path);

        Assert.Equal(AddFolderResult.Added, result);
        var s = Settings.Parse(File.ReadAllText(path));
        Assert.Equal(new[] { @"C:\a", @"D:\b" }, s.Destinations.Select(d => d.Path));
    }

    [Fact]
    public void AddFolder_WithName_WritesObjectEntry()
    {
        using var t = new TempDir();
        var path = t.File("settings.json", """{ "destinations": [] }""");

        var (result, _) = SettingsEditor.AddFolder(@"D:\Work", "Work", path);

        Assert.Equal(AddFolderResult.Added, result);
        var s = Settings.Parse(File.ReadAllText(path));
        var d = Assert.Single(s.Destinations);
        Assert.Equal("Work", d.Label);
        Assert.Equal(@"D:\Work", d.Path);
    }

    [Fact]
    public void AddFolder_MissingDestinations_AddsPropertyAndKeepsTheme()
    {
        using var t = new TempDir();
        var path = t.File("settings.json", """{ "theme": "dark" }""");

        var (result, _) = SettingsEditor.AddFolder(@"D:\b", settingsPath: path);

        Assert.Equal(AddFolderResult.Added, result);
        var text = File.ReadAllText(path);
        Assert.Contains("\"theme\": \"dark\"", text);
        var s = Settings.Parse(text);
        Assert.Equal(@"D:\b", Assert.Single(s.Destinations).Path);
        Assert.Equal("dark", s.Theme);
    }

    [Fact]
    public void AddFolder_NullDestinations_BecomesArray()
    {
        using var t = new TempDir();
        var path = t.File("settings.json", """{ "destinations": null }""");

        var (result, _) = SettingsEditor.AddFolder(@"D:\b", settingsPath: path);

        Assert.Equal(AddFolderResult.Added, result);
        Assert.Equal(@"D:\b", Assert.Single(Settings.Parse(File.ReadAllText(path)).Destinations).Path);
    }

    [Fact]
    public void AddFolder_EmptyObject_GetsProperty()
    {
        using var t = new TempDir();
        var path = t.File("settings.json", "{}");

        var (result, _) = SettingsEditor.AddFolder(@"D:\b", settingsPath: path);

        Assert.Equal(AddFolderResult.Added, result);
        Assert.Equal(@"D:\b", Assert.Single(Settings.Parse(File.ReadAllText(path)).Destinations).Path);
    }

    [Fact]
    public void AddFolder_Duplicate_IsReportedAndFileUntouched()
    {
        using var t = new TempDir();
        var original = """{ "destinations": ["C:\\a"] }""";
        var path = t.File("settings.json", original);

        var (result, _) = SettingsEditor.AddFolder(@"c:\A\", settingsPath: path);

        Assert.Equal(AddFolderResult.AlreadyListed, result);
        Assert.Equal(original, File.ReadAllText(path));
    }

    [Fact]
    public void AddFolder_BrokenFile_WarnsAndIsNeverOverwritten()
    {
        using var t = new TempDir();
        var original = "{\n  \"destinations\": [\"C:\\\\a\"\n";
        var path = t.File("settings.json", original);

        var (result, detail) = SettingsEditor.AddFolder(@"D:\b", settingsPath: path);

        Assert.Equal(AddFolderResult.InvalidFile, result);
        Assert.Contains("error", detail);
        Assert.Contains("line", detail);
        Assert.Equal(original, File.ReadAllText(path));
    }
}
