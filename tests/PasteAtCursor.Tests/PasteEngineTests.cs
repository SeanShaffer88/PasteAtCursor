using ClipboardPasteTool;
using Xunit;

namespace PasteAtCursor.Tests;

public class PasteEngineTests
{
    [Fact]
    public void CopyFile_CopiesAndKeepsSource()
    {
        using var t = new TempDir();
        var src = t.File("src/a.txt", "hello");
        var dest = t.Sub("dest");

        PasteEngine.PasteItem(src, dest, move: false);

        Assert.True(File.Exists(src));
        Assert.Equal("hello", File.ReadAllText(Path.Combine(dest, "a.txt")));
    }

    [Fact]
    public void MoveFile_RemovesSource()
    {
        using var t = new TempDir();
        var src = t.File("src/a.txt", "hello");
        var dest = t.Sub("dest");

        PasteEngine.PasteItem(src, dest, move: true);

        Assert.False(File.Exists(src));
        Assert.True(File.Exists(Path.Combine(dest, "a.txt")));
    }

    [Fact]
    public void FileCollision_GetsNumberedSuffix()
    {
        using var t = new TempDir();
        var src = t.File("src/a.txt", "new");
        t.File("dest/a.txt", "old");
        t.File("dest/a (1).txt", "old1");
        var dest = Path.Combine(t.Path, "dest");

        PasteEngine.PasteItem(src, dest, move: false);

        Assert.Equal("old", File.ReadAllText(Path.Combine(dest, "a.txt")));
        Assert.Equal("new", File.ReadAllText(Path.Combine(dest, "a (2).txt")));
    }

    [Fact]
    public void CopyDirectory_IsRecursive()
    {
        using var t = new TempDir();
        t.File("src/folder/one.txt", "1");
        t.File("src/folder/sub/two.txt", "2");
        t.Sub("src", "folder", "empty");
        var dest = t.Sub("dest");

        PasteEngine.PasteItem(Path.Combine(t.Path, "src", "folder"), dest, move: false);

        Assert.Equal("1", File.ReadAllText(Path.Combine(dest, "folder", "one.txt")));
        Assert.Equal("2", File.ReadAllText(Path.Combine(dest, "folder", "sub", "two.txt")));
        Assert.True(Directory.Exists(Path.Combine(dest, "folder", "empty")));
        Assert.True(Directory.Exists(Path.Combine(t.Path, "src", "folder")));
    }

    [Fact]
    public void MoveDirectory_DeletesSource()
    {
        using var t = new TempDir();
        t.File("src/folder/sub/two.txt", "2");
        var dest = t.Sub("dest");
        var srcFolder = Path.Combine(t.Path, "src", "folder");

        PasteEngine.PasteItem(srcFolder, dest, move: true);

        Assert.False(Directory.Exists(srcFolder));
        Assert.True(File.Exists(Path.Combine(dest, "folder", "sub", "two.txt")));
    }

    [Fact]
    public void DirectoryCollision_GetsNumberedSuffix()
    {
        using var t = new TempDir();
        t.File("src/folder/one.txt");
        t.Sub("dest", "folder");
        var dest = Path.Combine(t.Path, "dest");

        PasteEngine.PasteItem(Path.Combine(t.Path, "src", "folder"), dest, move: false);

        Assert.True(File.Exists(Path.Combine(dest, "folder (1)", "one.txt")));
    }

    [Fact]
    public void PasteFolderIntoItself_Throws()
    {
        using var t = new TempDir();
        var folder = t.Sub("folder");
        var inner = t.Sub("folder", "inner");

        Assert.Throws<IOException>(() => PasteEngine.PasteItem(folder, inner, move: false));
        Assert.Throws<IOException>(() => PasteEngine.PasteItem(folder, folder, move: false));
    }

    [Fact]
    public void MissingSource_Throws()
    {
        using var t = new TempDir();
        Assert.Throws<FileNotFoundException>(() =>
            PasteEngine.PasteItem(Path.Combine(t.Path, "nope.txt"), t.Sub("dest"), move: false));
    }

    [Fact]
    public void MissingTarget_IsCreated()
    {
        using var t = new TempDir();
        var src = t.File("a.txt");
        var dest = Path.Combine(t.Path, "new", "dest");

        PasteEngine.PasteItem(src, dest, move: false);

        Assert.True(File.Exists(Path.Combine(dest, "a.txt")));
    }

    [Theory]
    [InlineData("noext", "noext (1)")]
    [InlineData("archive.tar.gz", "archive.tar (1).gz")]
    public void UniqueName_HandlesExtensions(string name, string expected)
    {
        using var t = new TempDir();
        t.File(name);
        Assert.Equal(Path.Combine(t.Path, expected), PasteEngine.GetUniqueDestinationPath(t.Path, name));
    }

    [Fact]
    public void IsSameOrInside_DoesNotMatchSiblingPrefix()
    {
        using var t = new TempDir();
        var a = t.Sub("abc");
        var b = t.Sub("abcdef");
        Assert.False(PasteEngine.IsSameOrInside(b, a));
        Assert.True(PasteEngine.IsSameOrInside(Path.Combine(a, "x"), a));
    }
}
