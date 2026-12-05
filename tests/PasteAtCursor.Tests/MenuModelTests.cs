using PasteAtCursor.Core;
using Xunit;

namespace PasteAtCursor.Tests;

public class MenuModelTests
{
    static readonly Destination[] Dests =
    {
        new() { Path = "/d/a", Name = "Alpha" },
        new() { Path = "/d/b" },
        new() { Path = "/d/c", Name = "Gamma" },
        new() { Path = "/d/d" },
    };

    static IReadOnlyList<MenuEntry> Build(AppState s, string? filter = null, string[]? sources = null, Func<string, bool>? exists = null) =>
        MenuModel.Build(Dests, s, sources ?? new[] { "/src/file.txt" }, filter, exists ?? (_ => true));

    [Fact]
    public void Order_PinnedThenRecentThenRest()
    {
        var s = new AppState();
        s.MarkUsed("/d/b");
        s.MarkUsed("/d/d"); // most recent
        s.SetPinned("/d/c", true);

        var e = Build(s);

        Assert.Equal(new[] { "/d/c", "/d/d", "/d/b", "/d/a" }, e.Select(x => x.Destination.Path));
        Assert.Equal(new[] { EntryTag.Pinned, EntryTag.Recent, EntryTag.Recent, EntryTag.None }, e.Select(x => x.Tag));
    }

    [Fact]
    public void Hidden_AndMissing_AreLeftOut()
    {
        var s = new AppState();
        s.SetHidden("/d/a", true);

        var e = Build(s, exists: p => p != "/d/b");

        Assert.Equal(new[] { "/d/c", "/d/d" }, e.Select(x => x.Destination.Path));
    }

    [Fact]
    public void FolderTheItemsAreIn_IsLeftOut()
    {
        var e = Build(new AppState(), sources: new[] { "/d/a/x.txt", "/d/a/y.txt" });
        Assert.DoesNotContain(e, x => x.Destination.Path == "/d/a");

        var mixed = Build(new AppState(), sources: new[] { "/d/a/x.txt", "/elsewhere/y.txt" });
        Assert.Contains(mixed, x => x.Destination.Path == "/d/a");
    }

    [Fact]
    public void Filter_MatchesNameOrPath_CaseInsensitive()
    {
        Assert.Equal(new[] { "/d/c" }, Build(new AppState(), filter: "gAm").Select(x => x.Destination.Path));
        Assert.Equal(new[] { "/d/b" }, Build(new AppState(), filter: "/D/B").Select(x => x.Destination.Path));
        Assert.Empty(Build(new AppState(), filter: "zzz"));
    }

    [Theory]
    [InlineData(1, false, "Copy 1 item to:")]
    [InlineData(3, true, "Move 3 items to:")]
    public void Header(int n, bool move, string expected) => Assert.Equal(expected, MenuModel.Header(n, move));
}

public class ReportTests
{
    static PasteResult Result(bool move, params (string Source, ItemStatus Status, string? Message)[] items)
    {
        var r = new PasteResult { TargetDir = "/t", Move = move };
        foreach (var (s, st, m) in items) r.Items.Add(new ItemResult { Source = s, Status = st, Message = m });
        return r;
    }

    [Fact]
    public void AllDone()
    {
        var rep = Report.Summarize(Result(false, ("/a", ItemStatus.Done, null), ("/b", ItemStatus.Skipped, "x")), "Work");
        Assert.False(rep.IsError);
        Assert.Equal("Copied 1 item to Work. 1 already there.", rep.Text);
    }

    [Fact]
    public void Failures_AreNamed_AndClipped()
    {
        var rep = Report.Summarize(Result(true, ("/a", ItemStatus.Done, null), ("/dir/big", ItemStatus.Failed, new string('e', 400))), "W");
        Assert.True(rep.IsError);
        Assert.StartsWith("Moved 1 item, 1 failed. big: ", rep.Text);
        Assert.True(rep.Text.Length <= 250);
        Assert.EndsWith("Click for the log.", rep.Text);
    }

    [Fact]
    public void NoSpace_IsError()
    {
        var r = Result(false, ("/a", ItemStatus.Failed, "space"));
        r.NotEnoughSpace = "Not enough space";
        Assert.True(Report.Summarize(r, "W").IsError);
    }
}
