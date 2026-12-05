using PasteAtCursor.Core;
using Xunit;

namespace PasteAtCursor.Tests;

public class PathsTests
{
    [Fact]
    public void IsSameOrInside_DoesNotMatchSiblingPrefix()
    {
        using var t = new TempDir();
        var a = t.Sub("abc");
        var b = t.Sub("abcdef");
        Assert.False(Paths.IsSameOrInside(b, a));
        Assert.True(Paths.IsSameOrInside(Path.Combine(a, "x"), a));
        Assert.True(Paths.IsSameOrInside(a, a + Path.DirectorySeparatorChar));
    }

    [Fact]
    public void IsParentDir_IgnoresTrailingSlashAndCase()
    {
        using var t = new TempDir();
        var f = t.File("Sub/file.txt");
        Assert.True(Paths.IsParentDir(f, Path.Combine(t.Path, "Sub") + Path.DirectorySeparatorChar));
        if (OperatingSystem.IsWindows())
        {
            Assert.True(Paths.IsParentDir(f, Path.Combine(t.Path, "SUB")));
        }
        Assert.False(Paths.IsParentDir(f, t.Path));
    }

    [Theory]
    [InlineData(0, "0 bytes")]
    [InlineData(1023, "1023 bytes")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(5L * 1024 * 1024 * 1024, "5 GB")]
    public void FormatBytes(long bytes, string expected) => Assert.Equal(expected, Paths.FormatBytes(bytes));
}
