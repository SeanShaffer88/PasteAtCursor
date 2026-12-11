using PasteAtCursor.Core;
using Xunit;

namespace PasteAtCursor.Tests;

public class AppStateTests
{
    [Fact]
    public void Recent_IsMostRecentFirst_Deduped_Capped()
    {
        var s = new AppState();
        for (int i = 0; i < 8; i++) s.MarkUsed($"D{i}");
        s.MarkUsed("d5");

        Assert.Equal(AppState.MaxRecent, s.Recent.Count);
        Assert.Equal("d5", s.Recent[0]);
        Assert.Equal(1, s.Recent.Count(r => r.Equals("D5", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void PinAndHide_AreExclusive()
    {
        var s = new AppState();
        s.SetPinned("A", true);
        s.SetHidden("A", true);
        Assert.False(s.IsPinned("a"));
        Assert.True(s.IsHidden("a"));

        s.SetPinned("A", true);
        Assert.True(s.IsPinned("A"));
        Assert.False(s.IsHidden("A"));
    }

    [Fact]
    public void SaveAndLoad_RoundTrip()
    {
        using var t = new TempDir();
        var path = Path.Combine(t.Path, "data", "state.json");
        var s = AppState.Load(path);
        s.MarkUsed("X");
        s.SetPinned("P", true);
        s.SetHidden("H", true);
        s.Save();

        var again = AppState.Load(path);
        Assert.Equal(new[] { "X" }, again.Recent);
        Assert.True(again.IsPinned("P"));
        Assert.True(again.IsHidden("H"));
    }

    [Fact]
    public void RecordPaste_RoundTrips_AndClears()
    {
        using var t = new TempDir();
        var path = Path.Combine(t.Path, "data", "state.json");
        var s = AppState.Load(path);
        var result = new PasteResult { TargetDir = @"D:\dest", Move = true };
        result.Items.Add(new ItemResult { Source = @"C:\src\a.txt", Destination = @"D:\dest\a.txt", Status = ItemStatus.Done });
        result.Items.Add(new ItemResult { Source = @"C:\src\b.txt", Status = ItemStatus.Failed, Message = "no" });
        s.RecordPaste(result, "dest");
        s.Save();

        var again = AppState.Load(path);
        Assert.NotNull(again.LastPaste);
        Assert.True(again.LastPaste!.Move);
        Assert.Equal("dest", again.LastPaste.TargetLabel);
        Assert.Equal(@"D:\dest", again.LastPaste.TargetDir);
        var back = again.LastPaste.ToResult();
        var item = Assert.Single(back.Items);
        Assert.Equal(@"C:\src\a.txt", item.Source);
        Assert.Equal(@"D:\dest\a.txt", item.Destination);
        Assert.Equal(ItemStatus.Done, item.Status);
        Assert.True(back.Move);

        again.ClearLastPaste();
        again.Save();
        Assert.Null(AppState.Load(path).LastPaste);
    }

    [Fact]
    public void RecordPaste_NothingPlaced_KeepsOldRecord()
    {
        var s = new AppState();
        var good = new PasteResult { TargetDir = "D", Move = false };
        good.Items.Add(new ItemResult { Source = "S", Destination = @"D\f.txt", Status = ItemStatus.Done });
        s.RecordPaste(good, "D");

        var empty = new PasteResult { TargetDir = "E", Move = false };
        empty.Items.Add(new ItemResult { Source = "S2", Status = ItemStatus.Skipped });
        s.RecordPaste(empty, "E");

        Assert.NotNull(s.LastPaste);
        Assert.Equal("D", s.LastPaste!.TargetDir);
    }

    [Fact]
    public void Load_CorruptFile_StartsEmpty()
    {
        using var t = new TempDir();
        var path = t.File("state.json", "{ nope");
        var s = AppState.Load(path);
        Assert.Empty(s.Recent);
    }
}
