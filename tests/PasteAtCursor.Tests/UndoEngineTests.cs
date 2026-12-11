using PasteAtCursor.Core;
using Xunit;

namespace PasteAtCursor.Tests;

public class UndoEngineTests
{
    static PasteResult PasteOne(string source, string dest, bool move) =>
        PasteEngine.Run(new[] { source }, dest, move);

    [Fact]
    public void UndoCopy_DeletesWhatWasPasted_KeepsSource()
    {
        using var t = new TempDir();
        var src = t.File("src/a.txt", "hello");
        var dest = t.Sub("dest");
        var paste = PasteOne(src, dest, move: false);
        Assert.True(paste.Ok);

        var undo = UndoEngine.Run(paste);

        Assert.True(undo.Ok);
        Assert.Equal(ItemStatus.Done, undo.Items[0].Status);
        Assert.False(File.Exists(Path.Combine(dest, "a.txt")));
        Assert.Equal("hello", File.ReadAllText(src));
    }

    [Fact]
    public void UndoCopy_DeletesPastedFolder_KeepsOriginal()
    {
        using var t = new TempDir();
        t.File("src/folder/sub/two.txt", "2");
        var dest = t.Sub("dest");
        var paste = PasteOne(Path.Combine(t.Path, "src", "folder"), dest, move: false);
        Assert.True(paste.Ok);

        var undo = UndoEngine.Run(paste);

        Assert.True(undo.Ok);
        Assert.False(Directory.Exists(Path.Combine(dest, "folder")));
        Assert.True(File.Exists(Path.Combine(t.Path, "src", "folder", "sub", "two.txt")));
    }

    [Fact]
    public void UndoCopy_AlreadyGone_IsSkipped()
    {
        using var t = new TempDir();
        var src = t.File("src/a.txt");
        var dest = t.Sub("dest");
        var paste = PasteOne(src, dest, move: false);
        File.Delete(Path.Combine(dest, "a.txt"));

        var undo = UndoEngine.Run(paste);

        Assert.True(undo.Ok);
        Assert.Equal(ItemStatus.Skipped, undo.Items[0].Status);
    }

    [Fact]
    public void UndoMove_PutsFileBack()
    {
        using var t = new TempDir();
        var src = t.File("src/a.txt", "hello");
        var dest = t.Sub("dest");
        var paste = PasteOne(src, dest, move: true);
        Assert.True(paste.Ok);
        Assert.False(File.Exists(src));

        var undo = UndoEngine.Run(paste);

        Assert.True(undo.Ok);
        Assert.Equal("hello", File.ReadAllText(src));
        Assert.False(File.Exists(Path.Combine(dest, "a.txt")));
    }

    [Fact]
    public void UndoMove_PutsFolderBack()
    {
        using var t = new TempDir();
        t.File("src/folder/sub/two.txt", "2");
        var folder = Path.Combine(t.Path, "src", "folder");
        var dest = t.Sub("dest");
        var paste = PasteOne(folder, dest, move: true);
        Assert.True(paste.Ok);

        var undo = UndoEngine.Run(paste);

        Assert.True(undo.Ok);
        Assert.Equal("2", File.ReadAllText(Path.Combine(folder, "sub", "two.txt")));
        Assert.False(Directory.Exists(Path.Combine(dest, "folder")));
    }

    [Fact]
    public void UndoMove_OldPlaceTaken_LeavesItemAndFails()
    {
        using var t = new TempDir();
        var src = t.File("src/a.txt", "moved");
        var dest = t.Sub("dest");
        var paste = PasteOne(src, dest, move: true);
        Assert.True(paste.Ok);
        t.File("src/a.txt", "something else");

        var undo = UndoEngine.Run(paste);

        Assert.False(undo.Ok);
        Assert.Equal(ItemStatus.Failed, undo.Items[0].Status);
        Assert.Equal("moved", File.ReadAllText(Path.Combine(dest, "a.txt")));
        Assert.Equal("something else", File.ReadAllText(src));
    }

    [Fact]
    public void UndoMove_RecreatesMissingParentFolder()
    {
        using var t = new TempDir();
        var src = t.File("src/a.txt", "hello");
        var dest = t.Sub("dest");
        var paste = PasteOne(src, dest, move: true);
        Directory.Delete(Path.Combine(t.Path, "src"));

        var undo = UndoEngine.Run(paste);

        Assert.True(undo.Ok);
        Assert.Equal("hello", File.ReadAllText(src));
    }

    [Fact]
    public void Undo_SkipsItemsThatDidNotLand()
    {
        using var t = new TempDir();
        var src = t.File("a.txt");
        var paste = PasteEngine.Run(new[] { src }, t.Path, move: false); // same folder: skipped
        Assert.Equal(ItemStatus.Skipped, paste.Items[0].Status);

        var undo = UndoEngine.Run(paste);

        Assert.Empty(undo.Items);
        Assert.True(undo.Ok);
        Assert.True(File.Exists(src));
    }
}
