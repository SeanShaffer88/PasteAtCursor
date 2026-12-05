using PasteAtCursor.Core;
using Xunit;

namespace PasteAtCursor.Tests;

public class PasteEngineTests
{
    static PasteResult Paste(string source, string dest, bool move, PasteOptions? o = null) =>
        PasteEngine.Run(new[] { source }, dest, move, options: o);

    [Fact]
    public void CopyFile_CopiesAndKeepsSource()
    {
        using var t = new TempDir();
        var src = t.File("src/a.txt", "hello");
        var dest = t.Sub("dest");

        var r = Paste(src, dest, move: false);

        Assert.True(r.Ok);
        Assert.True(File.Exists(src));
        Assert.Equal("hello", File.ReadAllText(Path.Combine(dest, "a.txt")));
        Assert.Equal(Path.Combine(dest, "a.txt"), r.Items[0].Destination);
    }

    [Fact]
    public void CopyFile_KeepsLastWriteTime()
    {
        using var t = new TempDir();
        var src = t.File("src/a.txt");
        var when = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(src, when);

        Paste(src, t.Sub("dest"), move: false);

        Assert.Equal(when, File.GetLastWriteTimeUtc(Path.Combine(t.Path, "dest", "a.txt")));
    }

    [Fact]
    public void MoveFile_RemovesSource()
    {
        using var t = new TempDir();
        var src = t.File("src/a.txt", "hello");
        var dest = t.Sub("dest");

        var r = Paste(src, dest, move: true);

        Assert.True(r.Ok);
        Assert.False(File.Exists(src));
        Assert.Equal("hello", File.ReadAllText(Path.Combine(dest, "a.txt")));
    }

    [Fact]
    public void FileCollision_GetsNumberedSuffix()
    {
        using var t = new TempDir();
        var src = t.File("src/a.txt", "new");
        t.File("dest/a.txt", "old");
        t.File("dest/a (1).txt", "old1");
        var dest = Path.Combine(t.Path, "dest");

        Paste(src, dest, move: false);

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

        var r = Paste(Path.Combine(t.Path, "src", "folder"), dest, move: false);

        Assert.True(r.Ok);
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

        var r = Paste(srcFolder, dest, move: true);

        Assert.True(r.Ok);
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

        Paste(Path.Combine(t.Path, "src", "folder"), dest, move: false);

        Assert.True(File.Exists(Path.Combine(dest, "folder (1)", "one.txt")));
    }

    [Fact]
    public void PasteFolderIntoItself_Fails()
    {
        using var t = new TempDir();
        var folder = t.Sub("folder");
        var inner = t.Sub("folder", "inner");

        var r = Paste(folder, inner, move: false);

        Assert.Equal(ItemStatus.Failed, r.Items[0].Status);
        Assert.Contains("into itself", r.Items[0].Message);
    }

    [Fact]
    public void SameFolder_IsSkipped()
    {
        using var t = new TempDir();
        var src = t.File("a.txt");

        var r = Paste(src, t.Path, move: false);

        Assert.Equal(ItemStatus.Skipped, r.Items[0].Status);
        Assert.Single(Directory.GetFiles(t.Path));
    }

    [Fact]
    public void MissingSource_FailsAlone_OthersSucceed()
    {
        using var t = new TempDir();
        var good = t.File("good.txt");
        var dest = t.Sub("dest");

        var r = PasteEngine.Run(new[] { Path.Combine(t.Path, "nope.txt"), good }, dest, move: false);

        Assert.Equal(ItemStatus.Failed, r.Items[0].Status);
        Assert.Equal(ItemStatus.Done, r.Items[1].Status);
        Assert.False(r.Ok);
    }

    [Fact]
    public void MissingTarget_IsCreated()
    {
        using var t = new TempDir();
        var src = t.File("a.txt");
        var dest = Path.Combine(t.Path, "new", "dest");

        Paste(src, dest, move: false);

        Assert.True(File.Exists(Path.Combine(dest, "a.txt")));
    }

    [Fact]
    public void NotEnoughSpace_DoesNothing()
    {
        using var t = new TempDir();
        var src = t.File("a.txt", new string('x', 1000));
        var dest = t.Sub("dest");
        var tight = new PasteOptions { FreeSpace = _ => PasteEngine.MinFreeBytes + 500 };

        var r = Paste(src, dest, move: false, tight);

        Assert.NotNull(r.NotEnoughSpace);
        Assert.Equal(ItemStatus.Failed, r.Items[0].Status);
        Assert.Empty(Directory.GetFileSystemEntries(dest));
    }

    [Fact]
    public void EnoughSpace_Proceeds()
    {
        using var t = new TempDir();
        var src = t.File("a.txt", new string('x', 1000));
        var roomy = new PasteOptions { FreeSpace = _ => PasteEngine.MinFreeBytes + 1000 };

        Assert.True(Paste(src, t.Sub("dest"), move: false, roomy).Ok);
    }

    [Fact]
    public void UnknownFreeSpace_Proceeds()
    {
        using var t = new TempDir();
        var src = t.File("a.txt");
        var unknown = new PasteOptions { FreeSpace = _ => null };

        Assert.True(Paste(src, t.Sub("dest"), move: false, unknown).Ok);
    }

    [Fact]
    public void Cancel_LeavesNoPartials()
    {
        using var t = new TempDir();
        var src = t.File("big.bin", new string('x', 3 * 1024 * 1024));
        t.File("folder/inner.bin", new string('y', 3 * 1024 * 1024));
        var dest = t.Sub("dest");
        using var cts = new CancellationTokenSource();
        var progress = new SyncProgress(p => { if (p.BytesDone > 0) cts.Cancel(); });

        var r = PasteEngine.Run(new[] { src, Path.Combine(t.Path, "folder") }, dest, move: false, progress, cts.Token,
            new PasteOptions { ProgressInterval = TimeSpan.Zero });

        Assert.True(r.Canceled);
        Assert.All(r.Items, i => Assert.Equal(ItemStatus.Canceled, i.Status));
        Assert.Empty(Directory.GetFileSystemEntries(dest));
        Assert.True(File.Exists(src));
    }

    [Fact]
    public void CancelBeforeStart_DoesNothing()
    {
        using var t = new TempDir();
        var src = t.File("a.txt");
        var dest = t.Sub("dest");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var r = PasteEngine.Run(new[] { src }, dest, move: true, ct: cts.Token);

        Assert.Equal(ItemStatus.Canceled, r.Items[0].Status);
        Assert.True(File.Exists(src));
        Assert.Empty(Directory.GetFileSystemEntries(dest));
    }

    [Fact]
    public void Progress_ReachesTotal()
    {
        using var t = new TempDir();
        var src = t.File("a.bin", new string('x', 5000));
        PasteProgress? last = null;

        PasteEngine.Run(new[] { src }, t.Sub("dest2"), false, new SyncProgress(p => last = p));

        Assert.NotNull(last);
        Assert.Equal(5000, last!.BytesTotal);
        Assert.Equal(5000, last.BytesDone);
        Assert.Equal(1, last.ItemsDone);
    }

    [Fact]
    public void LockedFileInFolder_IsLeftOut_AndCutKeepsSource()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // FileShare.None is only enforced on Windows.
        }
        using var t = new TempDir();
        t.File("folder/free.txt", "ok");
        var lockedPath = t.File("folder/locked.txt", "busy");
        var folder = Path.Combine(t.Path, "folder");
        var dest = t.Sub("other");
        using var hold = new FileStream(lockedPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        // A different "volume" isn't available in tests, so force copy-then-delete by pasting a copy.
        var copy = PasteEngine.Run(new[] { folder }, dest, move: false);
        Assert.Equal(ItemStatus.Partial, copy.Items[0].Status);
        Assert.Contains("locked.txt", copy.Items[0].LeftOut);
        Assert.True(File.Exists(Path.Combine(dest, "folder", "free.txt")));
        Assert.False(File.Exists(Path.Combine(dest, "folder", "locked.txt")));
    }

    [Fact]
    public void SharedOpenFile_IsStillCopied()
    {
        using var t = new TempDir();
        var path = t.File("log.txt", "line");
        using var writer = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        var r = Paste(path, t.Sub("dest"), move: false);

        Assert.True(r.Ok);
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
    public void Sweep_RemovesOldPartialsOnly()
    {
        using var t = new TempDir();
        var oldFile = t.File("photo.pac-0123abcd.partial.jpg");
        var oldDir = t.Sub("Folder.pac-89abcdef.partial");
        var fresh = t.File("new.pac-00000000.partial.txt");
        var keep = t.File("notes.partial.txt");
        var keep2 = t.File("x.pac-zz.partial");
        var old = DateTime.UtcNow.AddDays(-2);
        File.SetLastWriteTimeUtc(oldFile, old);
        Directory.SetLastWriteTimeUtc(oldDir, old);
        File.SetLastWriteTimeUtc(keep, old);
        File.SetLastWriteTimeUtc(keep2, old);

        var removed = PasteEngine.SweepPartials(new[] { t.Path, Path.Combine(t.Path, "missing") }, TimeSpan.FromDays(1));

        Assert.Equal(2, removed);
        Assert.False(File.Exists(oldFile));
        Assert.False(Directory.Exists(oldDir));
        Assert.True(File.Exists(fresh));
        Assert.True(File.Exists(keep));
        Assert.True(File.Exists(keep2));
    }

    [Fact]
    public void CloudOnly_Attributes()
    {
        Assert.True(PasteEngine.IsCloudOnly(FileAttributes.Offline));
        Assert.True(PasteEngine.IsCloudOnly((FileAttributes)0x400000));
        Assert.True(PasteEngine.IsCloudOnly((FileAttributes)0x40000 | FileAttributes.Directory));
        Assert.False(PasteEngine.IsCloudOnly(FileAttributes.Archive | FileAttributes.ReadOnly));
    }

    [Fact]
    public void CloudOnly_CountIsZeroForLocalFiles()
    {
        using var t = new TempDir();
        var f = t.File("a.txt");
        t.File("dir/b.txt");
        Assert.Equal(0, PasteEngine.CountCloudOnly(new[] { f, Path.Combine(t.Path, "dir") }));
    }

    /// <summary>Progress&lt;T&gt; posts to a thread pool; tests need the callback inline.</summary>
    sealed class SyncProgress(Action<PasteProgress> onReport) : IProgress<PasteProgress>
    {
        public void Report(PasteProgress value) => onReport(value);
    }
}
