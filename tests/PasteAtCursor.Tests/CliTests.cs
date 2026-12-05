using System.Text.Json;
using PasteAtCursor.Core;
using Xunit;

namespace PasteAtCursor.Tests;

public class CliTests
{
    [Fact]
    public void NoArgs_IsTray()
    {
        Assert.Equal(CommandKind.Tray, Cli.Parse(Array.Empty<string>()).Kind);
        var m = Cli.Parse(new[] { "--minimized" });
        Assert.Equal(CommandKind.Tray, m.Kind);
        Assert.True(m.Minimized);
    }

    [Fact]
    public void Files_ShowMenu()
    {
        var c = Cli.Parse(new[] { @"C:\a.txt", @"C:\b" });
        Assert.Equal(CommandKind.ShowMenu, c.Kind);
        Assert.Equal(2, c.Files.Count);
    }

    [Fact]
    public void Paste_ParsesOptions()
    {
        var c = Cli.Parse(new[] { "paste", "a.txt", "--to", "D:\\x", "b.txt", "--move", "--json" });
        Assert.Equal(CommandKind.Paste, c.Kind);
        Assert.Equal(new[] { "a.txt", "b.txt" }, c.Files);
        Assert.Equal("D:\\x", c.Target);
        Assert.True(c.Move);
        Assert.True(c.Json);
    }

    [Theory]
    [InlineData("paste", "a.txt")]
    [InlineData("paste", "--to", "x")]
    [InlineData("paste", "a", "--to")]
    [InlineData("paste", "a", "--to", "x", "--bogus")]
    [InlineData("autostart", "maybe")]
    [InlineData("--bogus")]
    public void BadArgs_AreUsage(params string[] args)
    {
        var c = Cli.Parse(args);
        Assert.Equal(CommandKind.Usage, c.Kind);
        Assert.False(string.IsNullOrEmpty(c.Error));
    }

    [Theory]
    [InlineData("autostart", CommandKind.AutoStart, "status")]
    [InlineData("--autostart", CommandKind.AutoStart, "on")]
    [InlineData("--no-autostart", CommandKind.AutoStart, "off")]
    public void Switches(string arg, CommandKind kind, string sw)
    {
        var c = Cli.Parse(new[] { arg });
        Assert.Equal(kind, c.Kind);
        Assert.Equal(sw, c.Switch);
    }

    [Fact]
    public void SendTo_On()
    {
        var c = Cli.Parse(new[] { "sendto", "ON" });
        Assert.Equal(CommandKind.SendTo, c.Kind);
        Assert.Equal("on", c.Switch);
    }

    [Fact]
    public void RunPaste_Json()
    {
        using var t = new TempDir();
        var src = t.File("a.txt");
        var dest = Path.Combine(t.Path, "dest");
        var cmd = Cli.Parse(new[] { "paste", src, "--to", dest, "--json" });
        var outW = new StringWriter();

        var code = Cli.RunPaste(cmd, outW, new StringWriter());

        Assert.Equal(Cli.ExitOk, code);
        using var doc = JsonDocument.Parse(outW.ToString());
        Assert.True(doc.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal("done", doc.RootElement.GetProperty("items")[0].GetProperty("status").GetString());
        Assert.True(File.Exists(Path.Combine(dest, "a.txt")));
    }

    [Fact]
    public void RunPaste_NoSpace_Exit3()
    {
        using var t = new TempDir();
        var src = t.File("a.txt", "data");
        var cmd = Cli.Parse(new[] { "paste", src, "--to", Path.Combine(t.Path, "d") });

        var code = Cli.RunPaste(cmd, new StringWriter(), new StringWriter(), new PasteOptions { FreeSpace = _ => 0 });

        Assert.Equal(Cli.ExitNoSpace, code);
    }

    [Fact]
    public void RunPaste_MissingSource_Exit1()
    {
        using var t = new TempDir();
        var cmd = Cli.Parse(new[] { "paste", Path.Combine(t.Path, "nope"), "--to", t.Path });
        var err = new StringWriter();

        Assert.Equal(Cli.ExitFailed, Cli.RunPaste(cmd, new StringWriter(), err));
        Assert.Contains("Failed", err.ToString());
    }
}
